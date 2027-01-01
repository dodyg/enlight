using System.Globalization;
using System.Text;
using System.Xml;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;

namespace Enlight.Publishers.Xapi;

/// <summary>
/// xAPI 1.0.3 (X03) and cmi5 (X04), two publishers that can be turned on apart. Both report to the learning record
/// store that the launch names; they differ in the launch, the order of what is said and what the package declares.
/// </summary>
public static class XapiPublishers
{
    public const string Xapi = "org.enlight.publisher.xapi", Cmi5 = "org.enlight.publisher.cmi5";
    public const string XapiLaunch = "xapi.html", Cmi5Launch = "cmi5.html", Tincan = "tincan.xml", Structure = "cmi5.xml";

    // What one state document is allowed to hold here. xAPI itself sets no limit.
    private const int Saved = 64_000;

    public static PublisherContribution CreateXapi() => Create(Xapi, "xAPI 1.0.3", XapiLaunch, "xapi", Tincan, WriteTincan);
    public static PublisherContribution CreateCmi5() => Create(Cmi5, "cmi5", Cmi5Launch, "cmi5", Structure, WriteStructure);

    private static PublisherContribution Create(string id, string name, string launch, string adapter, string manifest,
        Action<XmlWriter, LearnerCourse, string> write) =>
        new(id, name, 1, new(Completion: true, Success: true, Score: true, Resume: true, QuestionReports: true),
            new(Saved), (snapshot, _) => SavedProgress.Check(snapshot, Saved, name),
            (job, cancellation) =>
            {
                cancellation.ThrowIfCancellationRequested();
                var files = PlayerDelivery.Files(job.Snapshot, launch, adapter);
                using var bytes = new MemoryStream();
                using (var xml = XmlWriter.Create(bytes, new()
                    { Encoding = new UTF8Encoding(false), Indent = true, NewLineChars = "\n" }))
                    write(xml, job.Snapshot.Course(), job.Snapshot.Language());
                files.Add(new(manifest, bytes.ToArray()));
                return Task.FromResult(new Package(files, launch));
            });

    private static string Title(LearnerCourse course) => string.Concat(course.Title.EnumerateRunes()
        .Where(r => r.Value is >= 0x20 and not (0xFFFE or 0xFFFF)));

    private static void WriteTincan(XmlWriter xml, LearnerCourse course, string language)
    {
        const string ns = "http://projecttincan.com/tincan.xsd";
        var title = Title(course);
        xml.WriteStartElement("tincan", ns);
        xml.WriteStartElement("activities", ns);
        xml.WriteStartElement("activity", ns);
        xml.WriteAttributeString("id", $"urn:uuid:{course.CourseId:D}");
        xml.WriteAttributeString("type", "http://adlnet.gov/expapi/activities/course");
        xml.WriteElementString("name", ns, title);
        foreach (var (element, value) in new[] { ("description", title), ("launch", XapiLaunch) })
        {
            xml.WriteStartElement(element, ns);
            xml.WriteAttributeString("lang", language);
            xml.WriteString(value);
            xml.WriteEndElement();
        }
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    private static void WriteStructure(XmlWriter xml, LearnerCourse course, string language)
    {
        const string ns = "https://w3id.org/xapi/profiles/cmi5/v1/CourseStructure.xsd";
        var title = Title(course);
        void Said(string element)
        {
            xml.WriteStartElement(element, ns);
            xml.WriteStartElement("langstring", ns);
            xml.WriteAttributeString("lang", language);
            xml.WriteString(title);
            xml.WriteEndElement();
            xml.WriteEndElement();
        }
        xml.WriteStartElement("courseStructure", ns);
        xml.WriteStartElement("course", ns);
        xml.WriteAttributeString("id", $"urn:uuid:{course.CourseId:D}");
        Said("title");
        Said("description");
        xml.WriteEndElement();
        xml.WriteStartElement("au", ns);
        xml.WriteAttributeString("id", $"urn:uuid:{course.CourseId:D}/au");
        xml.WriteAttributeString("moveOn", course.Assessment is null ? "Completed" : "CompletedAndPassed");
        if (course.Assessment is { } assessment)
            xml.WriteAttributeString("masteryScore", (assessment.PassPercent / 100m).ToString(CultureInfo.InvariantCulture));
        xml.WriteAttributeString("launchMethod", "AnyWindow");
        Said("title");
        Said("description");
        xml.WriteElementString("url", ns, Cmi5Launch);
        xml.WriteEndElement();
        xml.WriteEndElement();
    }
}
