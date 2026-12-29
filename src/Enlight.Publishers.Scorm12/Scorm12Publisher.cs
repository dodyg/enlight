using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;

namespace Enlight.Publishers.Scorm12;

/// <summary>
/// One SCO with a root manifest (S01). The page is the player with the delivery adapter of
/// src/Enlight.Player/src/scorm12, which reports to the LMS.
/// </summary>
public static class Scorm12Publisher
{
    public const string Id = "org.enlight.publisher.scorm12", Launch = "scorm12.html", Manifest = "imsmanifest.xml";

    /// <summary>What cmi.suspend_data holds.</summary>
    public const int SuspendCharacters = 4096;

    private const string Cp = "http://www.imsproject.org/xsd/imscp_rootv1p1p2";
    private const string Adl = "http://www.adlnet.org/xsd/adlcp_rootv1p2";
    private const string Xsi = "http://www.w3.org/2001/XMLSchema-instance";

    // Mask positions the codec can hold.
    private const int MostPositions = 30;

    // The edition's four schemas. All travel with the package, unchanged.
    private static readonly string[] SchemaNames =
        ["ims_xml.xsd", "imscp_rootv1p1p2.xsd", "adlcp_rootv1p2.xsd", "imsmd_rootv1p2p1.xsd"];

    // What the manifest is validated against. The metadata schema is left out: .NET finds it ambiguous, and the
    // manifest holds no metadata of its kind. ims_xml.xsd declares the reserved "xml" namespace as its default,
    // which .NET refuses, so that one declaration is taken out of the copy it reads.
    private static byte[][] ValidationSchemas() =>
    [
        Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Schema(SchemaNames[0]))
            .Replace("xmlns=\"http://www.w3.org/XML/1998/namespace\"", "")),
        Schema(SchemaNames[1]),
        Schema(SchemaNames[2]),
    ];

    public static PublisherContribution Create() =>
        new(Id, "SCORM 1.2", 1, new(Completion: true, Success: true, Score: true, Resume: true, QuestionReports: false),
            new(SuspendCharacters), (snapshot, _) => Validate(snapshot),
            (job, cancellation) =>
            {
                cancellation.ThrowIfCancellationRequested();
                return Task.FromResult(Build(job.Snapshot));
            });

    private static byte[] Schema(string name)
    {
        using var stream = typeof(Scorm12Publisher).Assembly.GetManifestResourceStream(name)!;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    private static List<Finding> Validate(PublicationSnapshot snapshot)
    {
        var findings = new List<Finding>();
        void Error(string code, Guid? node, string message, string repair) =>
            findings.Add(new(FindingSeverity.Error, code, node, message, repair));
        var course = snapshot.Course();

        foreach (var node in course.Nodes)
        {
            if (node.Activity is not { } activity) continue;
            if (!LearnerContract.IsBuiltIn(activity.ModuleId))
                Error("no-component", node.Id, $"“{node.Title}” is drawn by a module, which this package cannot carry.",
                    "Replace it with a built-in activity.");
            else if (Count(activity.Data, "choices") > MostPositions || Count(activity.Data, "sections") > MostPositions)
                Error("too-many", node.Id, $"“{node.Title}” has more than {MostPositions} choices or sections.",
                    "Split it.");
        }
        // Saved progress names a part by the first eight digits of its ID.
        foreach (var twice in course.Nodes.GroupBy(n => Short(n.Id)).Where(g => g.Count() > 1))
            Error("short-id", twice.First().Id, $"“{twice.First().Title}” cannot be told from another part in saved progress.",
                "Delete it and add it again.");

        if (StateBound(course) is var bound && bound > SuspendCharacters)
        {
            var largest = course.Nodes.Where(n => n.Activity is not null)
                .OrderByDescending(n => EntryBound(n.Activity!)).ThenBy(n => n.ReadingOrder).Take(3);
            Error("suspend-too-large", largest.FirstOrDefault()?.Id,
                $"Saved progress could need {bound} characters, and SCORM 1.2 holds {SuspendCharacters}. "
                + $"Largest: {string.Join(", ", largest.Select(n => $"“{n.Title}”"))}.",
                "Publish fewer activities as one course, or choose a target with more room.");
        }

        return findings;
    }

    /// <summary>
    /// The longest saved progress the adapter's codec can write for this course, in characters. It counts every
    /// activity done and answered with its longest answer. Keep in step with codec.ts.
    /// </summary>
    public static int StateBound(LearnerCourse course) =>
        // Both IDs, the revision, the event number, the bookmark, the submissions and the best score.
        170 + course.Nodes.Where(n => n.Activity is not null).Sum(n => EntryBound(n.Activity!));

    // ["12345678",done,selected,submitted,open,seen], with trailing zeros left out.
    private static int EntryBound(LearnerActivity activity)
    {
        const int Done = 15; // ["12345678",1],
        static int Digits(int positions) =>
            ((1L << Math.Clamp(positions, 0, MostPositions)) - 1).ToString(CultureInfo.InvariantCulture).Length;
        if (Count(activity.Data, "choices") is > 0 and var choices) return Done + 1 + Digits(choices) + 2;
        if (Count(activity.Data, "sections") is > 0 and var sections) return Done + 4 + 2 * (1 + Digits(sections));
        var discloses = activity.ModuleId == LearnerContract.TextModule
            && activity.Data.TryGetProperty("summary", out var summary) && summary.GetString() is { Length: > 0 };
        return discloses ? Done + 6 : Done;
    }

    private static int Count(JsonElement data, string name) =>
        data.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array ? list.GetArrayLength() : 0;

    private static string Short(Guid id) => id.ToString("N")[..8];

    private static Package Build(PublicationSnapshot snapshot)
    {
        // The preview's pages, and the frame for module components, are no part of this delivery.
        var files = snapshot.Files
            .Where(f => f.Path is not ("player.html" or "dist/frame.js" or "component.html" or "dist/component.js"))
            .ToList();
        files.Add(new(Manifest, WriteManifest(snapshot.Course(), files.Select(f => f.Path))));
        // The schemas the manifest names travel with it (S01), and are no part of the resource.
        var schemas = SchemaNames.Select(name => new SnapshotFile(name, Schema(name))).ToArray();
        files.AddRange(schemas);
        return new(files, Launch)
        {
            ManifestPath = Manifest, Schemas = ValidationSchemas(),
        };
    }

    // No mastery score and no sequencing: the adapter decides pass and completion (S01).
    private static byte[] WriteManifest(LearnerCourse course, IEnumerable<string> files)
    {
        var title = string.Concat(course.Title.EnumerateRunes()
            .Where(r => r.Value is >= 0x20 and not (0xFFFE or 0xFFFF)));
        using var bytes = new MemoryStream();
        using (var xml = XmlWriter.Create(bytes, new()
        {
            Encoding = new UTF8Encoding(false), Indent = true, NewLineChars = "\n",
        }))
        {
            xml.WriteStartElement("manifest", Cp);
            xml.WriteAttributeString("identifier", $"course-{course.CourseId:N}");
            xml.WriteAttributeString("version", course.Revision.ToString(CultureInfo.InvariantCulture));
            xml.WriteAttributeString("xmlns", "adlcp", null, Adl);
            xml.WriteAttributeString("xmlns", "xsi", null, Xsi);
            xml.WriteAttributeString("schemaLocation", Xsi,
                $"{Cp} imscp_rootv1p1p2.xsd {Adl} adlcp_rootv1p2.xsd");
            xml.WriteStartElement("metadata", Cp);
            xml.WriteElementString("schema", Cp, "ADL SCORM");
            xml.WriteElementString("schemaversion", Cp, "1.2");
            xml.WriteEndElement();
            xml.WriteStartElement("organizations", Cp);
            xml.WriteAttributeString("default", "ORG");
            xml.WriteStartElement("organization", Cp);
            xml.WriteAttributeString("identifier", "ORG");
            xml.WriteElementString("title", Cp, title);
            xml.WriteStartElement("item", Cp);
            xml.WriteAttributeString("identifier", "ITEM");
            xml.WriteAttributeString("identifierref", "RES");
            xml.WriteAttributeString("isvisible", "true");
            xml.WriteElementString("title", Cp, title);
            xml.WriteEndElement();
            xml.WriteEndElement();
            xml.WriteEndElement();
            xml.WriteStartElement("resources", Cp);
            xml.WriteStartElement("resource", Cp);
            xml.WriteAttributeString("identifier", "RES");
            xml.WriteAttributeString("type", "webcontent");
            xml.WriteAttributeString("scormtype", Adl, "sco");
            xml.WriteAttributeString("href", Launch);
            foreach (var path in files.Order(StringComparer.Ordinal))
            {
                xml.WriteStartElement("file", Cp);
                xml.WriteAttributeString("href", path);
                xml.WriteEndElement();
            }
            xml.WriteEndElement();
            xml.WriteEndElement();
            xml.WriteEndElement();
        }
        return bytes.ToArray();
    }
}
