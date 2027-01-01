using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Schema;
using Enlight.Plugin.Abstractions;

namespace Enlight.Publishing;

/// <summary>What any package has to be, whatever its target, before it is written (S01).</summary>
public static partial class PackageRules
{
    public static Finding[] Check(Package package, PublicationSnapshot snapshot)
    {
        var findings = new List<Finding>();
        void Wrong(string code, string message) => findings.Add(new(
            FindingSeverity.Error, code, null, message, "Report it to the maker of the publisher."));

        // One spelling for each file, so that it means the same on every system that unpacks it.
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in package.Files)
        {
            if (!Relative().IsMatch(file.Path) || file.Path.Split('/').Any(part => part.EndsWith('.')))
                Wrong("path", $"“{file.Path}” is not a relative path a package can hold.");
            else if (!names.Add(file.Path)) Wrong("path", $"“{file.Path}” is in the package twice.");
        }
        if (findings.Count > 0) return [.. findings];

        var files = package.Files.ToDictionary(f => f.Path, StringComparer.Ordinal);
        if (!files.ContainsKey(package.LaunchPath))
            Wrong("launch", $"The launch page “{package.LaunchPath}” is not in the package.");
        var folder = package.LaunchPath[..(package.LaunchPath.LastIndexOf('/') + 1)];
        foreach (var asset in snapshot.Course().Assets)
            if (!files.TryGetValue(folder + asset.Path, out var held) || held.Sha256 != asset.Sha256)
                Wrong("missing-file", $"The course file “{asset.Path}” is missing or differs.");

        foreach (var file in package.Files.Where(f => f.Path.EndsWith(".html", StringComparison.Ordinal)
            || f.Path.EndsWith(".js", StringComparison.Ordinal)))
        {
            using var reader = new StreamReader(file.Open(), Encoding.UTF8);
            foreach (var target in Links.Of(reader.ReadToEnd()))
                if (Resolve(file.Path, target) is not { } path || !files.ContainsKey(path))
                    Wrong("missing-file", $"“{file.Path}” loads “{target}”, which is not in the package.");
        }

        if (package.ManifestPath is { } manifest)
        {
            if (manifest.Contains('/') || !files.TryGetValue(manifest, out var content))
                Wrong("manifest", "The manifest is not at the root of the package.");
            else
                foreach (var problem in Validate(content, package.Schemas)) findings.Add(problem);
        }
        return [.. findings];
    }

    // Where a reference leads within the package, or null when it leaves it.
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

    private static IEnumerable<Finding> Validate(SnapshotFile manifest, IReadOnlyList<byte[]> schemas)
    {
        var found = new List<Finding>();
        void Add(FindingSeverity severity, string message) => found.Add(new(
            severity, "schema", null, $"{manifest.Path}: {message}", "Report it to the maker of the publisher."));
        void Heard(object? sender, ValidationEventArgs e) => Add(e.Severity == XmlSeverityType.Error
            ? FindingSeverity.Error : FindingSeverity.Warning, e.Message);
        try
        {
            var set = new XmlSchemaSet { XmlResolver = null };
            set.ValidationEventHandler += Heard;
            foreach (var schema in schemas)
            {
                using var source = XmlReader.Create(new MemoryStream(schema),
                    new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
                set.Add(null, source);
            }
            set.Compile();

            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                ValidationType = ValidationType.Schema, Schemas = set,
            };
            settings.ValidationFlags |= XmlSchemaValidationFlags.ReportValidationWarnings;
            settings.ValidationEventHandler += Heard;
            using var reader = XmlReader.Create(manifest.Open(), settings);
            reader.MoveToContent();
            // An unknown namespace is otherwise only a warning, and nothing of the manifest is checked.
            if (!set.GlobalElements.Contains(new XmlQualifiedName(reader.LocalName, reader.NamespaceURI)))
                Add(FindingSeverity.Error, "No schema declares its root element.");
            while (reader.Read()) { }
        }
        catch (Exception error) when (error is XmlException or XmlSchemaException)
        {
            Add(FindingSeverity.Error, error.Message);
        }
        return found;
    }

    [GeneratedRegex(@"\A[A-Za-z0-9_][A-Za-z0-9._-]*(?:/[A-Za-z0-9_][A-Za-z0-9._-]*)*\z")]
    private static partial Regex Relative();
}
