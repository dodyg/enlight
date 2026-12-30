using System.Globalization;
using System.Text;
using System.Xml;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;

namespace Enlight.Publishers.Scorm2004;

/// <summary>
/// SCORM 2004 4th Edition: one SCO with a root manifest and the default sequencing (S01). The page is the player
/// with the delivery adapter of src/Enlight.Player/src/scorm2004, which reports to the LMS.
/// </summary>
public static class Scorm2004Publisher
{
    public const string Id = "org.enlight.publisher.scorm2004", Launch = "scorm2004.html", Manifest = "imsmanifest.xml";

    /// <summary>What cmi.suspend_data holds.</summary>
    public const int SuspendCharacters = 64_000;

    private const string Cp = "http://www.imsglobal.org/xsd/imscp_v1p1";
    private const string Adl = "http://www.adlnet.org/xsd/adlcp_v1p3";

    private const string Xsi = "http://www.w3.org/2001/XMLSchema-instance";

    // The edition's schemas, what is imported before what imports it.
    private static readonly string[] SchemaNames = ["xml.xsd", "imscp_v1p1.xsd", "adlcp_v1p3.xsd"];

    public static PublisherContribution Create() =>
        new(Id, "SCORM 2004 4th Edition", 1,
            new(Completion: true, Success: true, Score: true, Resume: true, QuestionReports: false),
            new(SuspendCharacters), (snapshot, _) => Validate(snapshot),
            (job, cancellation) =>
            {
                cancellation.ThrowIfCancellationRequested();
                return Task.FromResult(Build(job.Snapshot));
            });

    private static List<Finding> Validate(PublicationSnapshot snapshot) =>
        SavedProgress.Check(snapshot.Course(), SuspendCharacters, "SCORM 2004");

    private static Package Build(PublicationSnapshot snapshot)
    {
        var files = PlayerDelivery.Files(snapshot, Launch, "scorm2004");
        files.Add(new(Manifest, WriteManifest(snapshot.Course(), files.Select(f => f.Path))));
        // The schemas the manifest names travel with it (S01), and are no part of the resource.
        var schemas = SchemaNames.Select(name => new SnapshotFile(name, Schema(name))).ToArray();
        files.AddRange(schemas);
        return new(files, Launch) { ManifestPath = Manifest, Schemas = [.. SchemaNames.Select(Schema)] };
    }

    private static byte[] Schema(string name)
    {
        using var stream = typeof(Scorm2004Publisher).Assembly.GetManifestResourceStream(name)!;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    // No completion threshold, passing score or sequencing rules: the adapter decides both outcomes (S01).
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
            xml.WriteAttributeString("schemaLocation", Xsi, $"{Cp} imscp_v1p1.xsd {Adl} adlcp_v1p3.xsd");
            xml.WriteStartElement("metadata", Cp);
            xml.WriteElementString("schema", Cp, "ADL SCORM");
            xml.WriteElementString("schemaversion", Cp, "2004 4th Edition");
            xml.WriteEndElement();
            xml.WriteStartElement("organizations", Cp);
            xml.WriteAttributeString("default", "ORG");
            xml.WriteStartElement("organization", Cp);
            xml.WriteAttributeString("identifier", "ORG");
            xml.WriteElementString("title", Cp, title);
            xml.WriteStartElement("item", Cp);
            xml.WriteAttributeString("identifier", "ITEM");
            xml.WriteAttributeString("identifierref", "RES");
            xml.WriteElementString("title", Cp, title);
            xml.WriteEndElement();
            xml.WriteEndElement();
            xml.WriteEndElement();
            xml.WriteStartElement("resources", Cp);
            xml.WriteStartElement("resource", Cp);
            xml.WriteAttributeString("identifier", "RES");
            xml.WriteAttributeString("type", "webcontent");
            xml.WriteAttributeString("scormType", Adl, "sco");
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
