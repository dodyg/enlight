using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;

namespace Enlight.Publishing;

/// <param name="ProjectFolder">The folder that holds the course's assets.</param>
/// <param name="PlayerFolder">The built player, as it is shipped.</param>
/// <param name="ModuleChecks">
/// What the course's modules say of it, see <c>PublishCheck.RunAsync</c>. A course that locks an enabled module
/// cannot be published without it.
/// </param>
public sealed record PublishSource(
    CourseContent Course, CourseTheme Theme, ModulePin[] Pins, string ProjectFolder, string PlayerFolder,
    Func<CourseContent, Task<IReadOnlyList<Finding>>>? ModuleChecks = null)
{
    /// <summary>The player code of other modules that this device may deliver, see <c>PlayerModules.Of</c>.</summary>
    public IReadOnlyList<LearnerModule> Modules { get; init; } = [];
}

/// <summary>No snapshot when a finding is an error.</summary>
public sealed record Preparation(PublicationSnapshot? Snapshot, Finding[] Findings);

/// <summary>Freezes one revision, checks it and keeps only what a learner is given.</summary>
public static class Snapshot
{
    public static async Task<Preparation> TakeAsync(PublishSource source, CancellationToken cancellation = default)
    {
        // Everything from here on reads this copy, whatever the author changes meanwhile.
        var frozen = JsonSerializer.SerializeToUtf8Bytes(source.Course, ProjectJson.Default.CourseContent);
        CourseContent Copy() => JsonSerializer.Deserialize(frozen, ProjectJson.Default.CourseContent)!;
        var course = Copy();
        var theme = source.Theme;
        var findings = new List<Finding>();

        findings.AddRange(CourseRules.Check(course).Select(f => Error("course-rule", f.Node, f.Message,
            "Correct it in the inspector or under Course settings.")));
        findings.AddRange(CourseRules.Contrast(theme).Select(message => new Finding(
            FindingSeverity.Warning, "contrast", null, message, "Choose other colours.")));

        if (source.ModuleChecks is { } check)
            findings.AddRange(await check(Copy()).ConfigureAwait(false));
        else if (source.Pins.Any(p => p.Enabled))
            findings.Add(Error("module-check-unavailable", null, "The modules of this course were not checked.",
                "Publish with its modules trusted and running."));
        cancellation.ThrowIfCancellationRequested();

        // Said at the node, before anything is read: an activity is never left out of a package quietly.
        foreach (var node in course.Nodes)
            if (LearnerProjection.Problem(node, source.Modules) is { } problem)
                findings.Add(Error("module-unavailable", node.Id, problem,
                    "Turn the module on and trust it, correct the activity, or replace it."));
        if (findings.Any(f => f.Severity == FindingSeverity.Error)) return new(null, [.. findings]);

        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        try
        {
            var learner = JsonSerializer.SerializeToUtf8Bytes(
                LearnerProjection.Create(course, source.Modules), LearnerJson.Default.LearnerCourse);
            // The player refuses what the contract does, so publishing does too.
            var delivered = LearnerJson.Read(learner, LearnerJson.Default.LearnerCourse);
            files[PublicationSnapshot.CoursePath] = learner;
            files[PublicationSnapshot.ThemePath] = Encoding.UTF8.GetBytes(PlayerTheme.Json(course, theme));
            var shown = delivered.Nodes.Select(n => n.Activity?.ModuleId).ToHashSet();
            foreach (var (path, content) in PlayerDelivery.ModuleFiles(
                source.Modules.Where(m => shown.Contains(m.ModuleId))))
                files[path] = content;

            var used = delivered.Assets.Select(a => a.Id).ToHashSet();
            if (theme.Logo is { } logo) used.Add(logo);
            if (theme.Cover is { } cover) used.Add(cover);
            foreach (var asset in course.Assets.Where(a => used.Contains(a.Id)))
            {
                var (path, content) = Read(source.ProjectFolder, asset);
                files[path] = content;
            }
        }
        catch (Exception error) when (error is InvalidDataException or JsonException or IOException
            or UnauthorizedAccessException)
        {
            // A message of the file system would name a folder of this device.
            findings.Add(Error("course-content", null,
                error is InvalidDataException ? error.Message : "A file or an activity of the course cannot be read.",
                "Replace the file, or remove the activity that cannot be delivered."));
        }

        try
        {
            foreach (var (path, content) in Player(source.PlayerFolder))
                files[path] = theme.Language.Length > 0 && path.EndsWith(".html", StringComparison.Ordinal)
                    ? Marked(content, theme.Language) : content;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            findings.Add(Error("player", null, "The player is incomplete.", "Repair the installation."));
        }

        if (findings.Any(f => f.Severity == FindingSeverity.Error)) return new(null, [.. findings]);
        var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(frozen);
        hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(theme, ProjectJson.Default.CourseTheme));
        return new(new(course.Header.Id, course.Header.Revision, Convert.ToHexStringLower(hash.GetHashAndReset()),
            [.. files.Select(f => new SnapshotFile(f.Key, f.Value))]), [.. findings]);
    }

    private static Finding Error(string code, Guid? node, string message, string repair) =>
        new(FindingSeverity.Error, code, node, message, repair);

    // An original stands under its digest and nowhere else, so a course cannot name another file of the device.
    private static (string Path, byte[] Content) Read(string folder, Asset asset)
    {
        var name = Path.GetFileName(asset.RelativePath);
        if (asset.RelativePath != $"assets/originals/{name}" || Path.GetFileNameWithoutExtension(name) != asset.Sha256)
            throw new InvalidDataException("An asset is not stored under its digest.");
        var file = Path.Combine(folder, "assets", "originals", name);
        if (File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("Linked asset paths are not supported.");
        var content = File.ReadAllBytes(file);
        if (Convert.ToHexStringLower(SHA256.HashData(content)) != asset.Sha256)
            throw new InvalidDataException("A file of the course has changed since it was added.");
        return ($"assets/{name}", content);
    }

    // A page says its language before any script runs, as screen readers and crawlers need.
    private static byte[] Marked(byte[] page, string language)
    {
        const string tag = "<html lang=\"en\">";
        var text = Encoding.UTF8.GetString(page);
        if (!CourseLanguage.IsCode(language) || !text.Contains(tag, StringComparison.Ordinal))
            throw new InvalidDataException("A page cannot be marked with its language.");
        return Encoding.UTF8.GetBytes(text.Replace(tag,
            $"<html lang=\"{language}\"{(CourseLanguage.RightToLeft(language) ? " dir=\"rtl\"" : "")}>", StringComparison.Ordinal));
    }

    // The delivery pages and all they load, followed from their markup through every import. The editor's preview
    // is reached from neither.
    private static IEnumerable<(string Path, byte[] Content)> Player(string folder)
    {
        var root = Path.GetFullPath(folder);
        var found = new HashSet<string>(["player.html", "component.html", "scorm12.html", "scorm2004.html", "scorm2004-3.html", "html5.html",
            "xapi.html", "cmi5.html"], StringComparer.Ordinal);
        var next = new Queue<string>(found);
        while (next.TryDequeue(out var name))
        {
            var file = Path.Combine(root, name);
            var content = File.ReadAllBytes(file);
            yield return (name, content);
            if (!(name.EndsWith(".html", StringComparison.Ordinal) || name.EndsWith(".js", StringComparison.Ordinal)))
                continue;
            foreach (var target in Links.Of(Encoding.UTF8.GetString(content)))
            {
                var relative = Path.GetRelativePath(root,
                    Path.GetFullPath(target, Path.GetDirectoryName(file)!)).Replace('\\', '/');
                if (relative.StartsWith("..", StringComparison.Ordinal)
                    || relative.StartsWith("dist/preview/", StringComparison.Ordinal))
                    throw new InvalidDataException("The player refers to a file that is not its own.");
                if (found.Add(relative)) next.Enqueue(relative);
            }
        }
    }
}
