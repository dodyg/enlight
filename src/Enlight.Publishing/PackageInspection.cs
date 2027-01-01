using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;

namespace Enlight.Publishing;

public sealed record InspectionItem(FindingSeverity Severity, string Message);

/// <summary>
/// Reads a built ZIP back as an LMS would find it and says what it holds (QA04). It runs nothing, and it is no
/// evidence about any LMS.
/// </summary>
public static partial class PackageInspection
{
    private const long MostExpanded = 2_000_000_000;

    public static InspectionItem[] Inspect(string path, long? maxBytes = null)
    {
        var found = new List<InspectionItem>();
        void Fact(string message) => found.Add(new(FindingSeverity.Information, message));
        void Warn(string message) => found.Add(new(FindingSeverity.Warning, message));
        void Wrong(string message) => found.Add(new(FindingSeverity.Error, message));
        try
        {
            using var zip = ZipFile.OpenRead(path);
            var size = new FileInfo(path).Length;
            Fact($"{zip.Entries.Count} files, {size:N0} bytes packed, {zip.Entries.Sum(e => e.Length):N0} unpacked.");
            if (maxBytes is { } most && size > most) Wrong($"The package is larger than the {most:N0} bytes the target takes.");
            else if (maxBytes is null) Fact("No size limit is known for the target, so none is checked.");
            if (zip.Entries.Sum(e => e.Length) > MostExpanded) { Wrong("The package unpacks to more than 2 GB."); return [.. found]; }

            var files = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
            foreach (var entry in zip.Entries)
            {
                if (entry.FullName.Contains('\\') || entry.FullName.StartsWith('/') || entry.FullName.Split('/').Contains(".."))
                    Wrong($"“{entry.FullName}” is not a safe relative path.");
                else if (!entry.FullName.EndsWith('/') && !files.TryAdd(entry.FullName, entry))
                    Wrong($"“{entry.FullName}” is in the package twice.");
            }

            string Text(ZipArchiveEntry entry)
            {
                if (entry.Length > 8_000_000) return "";
                using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
                return reader.ReadToEnd();
            }

            string? launch = null;
            var edition = "";
            if (files.TryGetValue("imsmanifest.xml", out var manifest))
            {
                using var stream = manifest.Open();
                using var reader = XmlReader.Create(stream, new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
                var xml = XDocument.Load(reader);
                edition = xml.Descendants().FirstOrDefault(e => e.Name.LocalName == "schemaversion")?.Value ?? "";
                var resource = xml.Descendants().FirstOrDefault(e => e.Name.LocalName == "resource"
                    && e.Attribute("href") is not null);
                launch = resource?.Attribute("href")?.Value;
                Fact($"SCORM manifest, edition “{edition}”, launching {launch ?? "nothing"}.");
                var listed = xml.Descendants().Where(e => e.Name.LocalName == "file")
                    .Select(e => e.Attribute("href")?.Value).OfType<string>().ToHashSet(StringComparer.Ordinal);
                foreach (var name in listed.Where(n => !files.ContainsKey(n)))
                    Wrong($"The manifest lists “{name}”, which is not in the package.");
                var extra = files.Keys.Count(n => n != "imsmanifest.xml" && !listed.Contains(n)
                    && !n.EndsWith(".xsd", StringComparison.Ordinal));
                if (extra > 0) Warn($"{extra} files are in the package and not listed by the manifest.");
            }
            else if (files.ContainsKey("index.html"))
            {
                launch = "index.html";
                Fact("No manifest: a website that starts at index.html, not a package for an LMS.");
            }
            else Wrong("There is neither a manifest nor an index.html.");
            if (launch is not null && !files.ContainsKey(launch)) Wrong($"The launch page “{launch}” is not in the package.");

            var scripts = new StringBuilder();
            foreach (var (name, entry) in files)
            {
                if (!name.EndsWith(".html", StringComparison.Ordinal) && !name.EndsWith(".js", StringComparison.Ordinal))
                    continue;
                var text = Text(entry);
                if (name.EndsWith(".js", StringComparison.Ordinal)) scripts.Append(text);
                foreach (var target in Links.Of(text))
                    if (Resolve(name, target) is not { } resolved || !files.ContainsKey(resolved))
                        Wrong($"“{name}” loads “{target}”, which is not in the package.");
                foreach (Match remote in Remote().Matches(text))
                    Warn($"“{name}” loads {remote.Groups[1].Value} from the network.");
            }

            var calls = scripts.ToString();
            var first = calls.Contains("LMSInitialize", StringComparison.Ordinal) ? "SCORM 1.2 (LMSInitialize, LMSCommit, LMSFinish)"
                : Initialize().IsMatch(calls) ? "SCORM 2004 (Initialize, Commit, Terminate)" : null;
            if (first is not null) Fact($"Runtime calls found: {first}.");
            else if (edition.Length > 0) Wrong("No runtime calls to an LMS were found in the scripts.");
            else Fact("No runtime calls to an LMS. Nothing is reported.");

            var limit = edition == "1.2" ? 4096 : edition.Length > 0 ? 64000 : (int?)null;
            if (files.TryGetValue("course.json", out var held)
                && JsonSerializer.Deserialize(Text(held), LearnerJson.Default.LearnerCourse) is { } course)
            {
                var required = course.Nodes.Count(n => n.Activity is { Required: true });
                var graded = course.Assessment?.Questions.Length ?? 0;
                Fact($"Course revision {course.Revision}: {required} required activities, {graded} graded questions"
                    + (course.Assessment is { } a ? $", pass at {a.PassPercent}%." : ", no score."));
                if (limit is { } most2)
                {
                    var bound = SavedProgress.Bound(course);
                    if (bound > most2) Wrong($"Progress can need {bound:N0} characters and the edition keeps {most2:N0}.");
                    else if (bound > most2 * 8 / 10) Warn($"Progress can need {bound:N0} of the {most2:N0} characters kept.");
                    else Fact($"Progress needs at most {bound:N0} of the {most2:N0} characters kept.");
                }
                if (required == 0 && graded == 0) Warn("Nothing is required, so opening the course completes it.");
            }
            else Wrong("The course data is missing or cannot be read.");
        }
        catch (Exception error) when (error is IOException or InvalidDataException or XmlException or JsonException
            or UnauthorizedAccessException)
        {
            Wrong($"The file cannot be read: {error.Message}");
        }
        return [.. found];
    }

    private static string? Resolve(string from, string target)
    {
        var parts = new List<string>(from.Split('/')[..^1]);
        foreach (var part in target.Split('?', '#')[0].Split('/'))
        {
            if (part == "..")
            {
                if (parts.Count == 0) return null;
                parts.RemoveAt(parts.Count - 1);
            }
            else if (part is not ("" or ".")) parts.Add(part);
        }
        return string.Join('/', parts);
    }

    [GeneratedRegex("""<(?:script|link|img|iframe|video|audio|source)\b[^>]*?\b(?:src|href)=["'](https?://[^"']+)["']""")]
    private static partial Regex Remote();

    [GeneratedRegex("""initialize:\s*['"]Initialize['"]""")]
    private static partial Regex Initialize();
}
