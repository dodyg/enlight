using System.Text;
using System.Xml;
using System.Xml.Linq;
using Enlight.Contracts;

namespace Enlight.Application;

public sealed record TranslationResult(CourseNode[] Changed, int Applied, string[] Problems);

/// <summary>
/// The course's texts out as XLIFF 1.2 and back (Y06). A segment is named by its node and field, so it is found
/// again however the course was reordered. Code and addresses travel as placeholders.
/// </summary>
public static class Xliff
{
    private static readonly XNamespace Ns = "urn:oasis:names:tc:xliff:document:1.2";
    // Written answers and scenarios are lines in a form of their own.
    internal static (string Field, string Label, string Value, bool Markdown)[] Segments(CourseNode node,
        IReadOnlyList<LearnerModule>? modules = null)
    {
        var found = CourseSearch.Texts(node, modules).ToList();
        if (node.Activity is { } activity && (LearnerContract.IsExercise(activity.ModuleId)
            || activity.ModuleId is LearnerContract.SurveyModule or LearnerContract.ScenarioModule)
            && System.Text.Json.Nodes.JsonNode.Parse(activity.Payload)?["source"]?.ToString() is { } source)
        {
            found.RemoveAll(f => f.Field == "source");
            if (!found.Any(f => f.Field == "question")
                && System.Text.Json.Nodes.JsonNode.Parse(activity.Payload)?["question"]?.ToString() is { } question)
                found.Add(("question", "Question", question, false));
            found.Add(("source", "Answers, keeping the form of the lines", source, false));
        }
        return [.. found.Where(f => !string.IsNullOrWhiteSpace(f.Value))];
    }

    public static (string Document, int Count) Export(CourseContent course, string from, string to)
    {
        var count = 0;
        var body = new XElement(Ns + "body");
        foreach (var node in course.Nodes)
            foreach (var segment in Segments(node))
            {
                var unit = new XElement(Ns + "trans-unit", new XAttribute("id", $"{node.Id:D}/{segment.Field}"),
                    new XAttribute(XNamespace.Xml + "space", "preserve"));
                var source = new XElement(Ns + "source");
                var at = 0;
                var id = 0;
                if (segment.Markdown)
                    foreach (var span in EnlightMarkdown.Protected(segment.Value).OrderBy(s => s.Start))
                    {
                        if (span.Start < at) continue;
                        source.Add(new XText(segment.Value[at..span.Start]),
                            new XElement(Ns + "ph", new XAttribute("id", ++id), segment.Value[span.Start..span.End]));
                        at = span.End;
                    }
                source.Add(new XText(segment.Value[at..]));
                unit.Add(source, new XElement(Ns + "note", $"{node.Title} · {segment.Label}"));
                body.Add(unit);
                count++;
            }
        var document = new XDocument(new XElement(Ns + "xliff", new XAttribute("version", "1.2"),
            new XElement(Ns + "file", new XAttribute("original", course.Header.Id), new XAttribute("source-language", from),
                new XAttribute("target-language", to), new XAttribute("datatype", "plaintext"), body)));
        using var bytes = new MemoryStream();
        using (var writer = XmlWriter.Create(bytes, new() { Encoding = new UTF8Encoding(false), Indent = false }))
            document.Save(writer);
        return (Encoding.UTF8.GetString(bytes.ToArray()), count);
    }

    /// <summary>
    /// The nodes with their translations. A segment whose source has changed since the export, or that lost a
    /// placeholder, is left as it is and named.
    /// </summary>
    public static TranslationResult Import(CourseContent course, string xml)
    {
        XDocument document;
        try
        {
            using var reader = XmlReader.Create(new StringReader(xml),
                new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            document = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        }
        catch (XmlException error) { return new([], 0, [$"Not an XLIFF file: {error.Message}"]); }

        var nodes = course.Nodes.ToDictionary(n => n.Id);
        var changed = new Dictionary<Guid, CourseNode>();
        var problems = new List<string>();
        var applied = 0;
        foreach (var unit in document.Descendants(Ns + "trans-unit"))
        {
            var id = unit.Attribute("id")?.Value.Split('/', 2);
            if (id is not [var named, var field] || !Guid.TryParse(named, out var key)) continue;
            if (unit.Element(Ns + "target") is not { } target || target.Value.Length == 0) continue;
            if (!nodes.TryGetValue(key, out var node)) { problems.Add("A translated part is no longer in the course."); continue; }
            var now = Segments(node).FirstOrDefault(s => s.Field == field);
            if (now.Value is null || unit.Element(Ns + "source")?.Value != now.Value)
            {
                problems.Add($"“{node.Title}” changed since the export. Its translation is out of date.");
                continue;
            }
            var placed = unit.Element(Ns + "source")!.Elements(Ns + "ph").Select(p => p.Value).ToArray();
            if (placed.Any(p => !target.Value.Contains(p, StringComparison.Ordinal)))
            {
                problems.Add($"“{node.Title}”: a code or address placeholder is missing from the translation.");
                continue;
            }
            var current = changed.GetValueOrDefault(key, node);
            var (made, why) = Write(current, field, target.Value);
            if (made is null) problems.Add($"“{node.Title}”: {why}");
            else { changed[key] = made; applied++; }
        }
        return new([.. changed.Values], applied, [.. problems]);
    }

    internal static (CourseNode?, string?) Write(CourseNode node, string field, string next)
    {
        if (field == "title")
            return string.IsNullOrWhiteSpace(next) || next.Any(char.IsControl) ? (null, "the title cannot be used.")
                : (node with { Title = next.Trim() }, null);
        var payload = System.Text.Json.Nodes.JsonNode.Parse(node.Activity!.Payload)!;
        var path = field.Split('/');
        System.Text.Json.Nodes.JsonNode? holder = payload;
        foreach (var step in path[..^1])
            holder = holder is System.Text.Json.Nodes.JsonArray list ? list[int.Parse(step)] : holder![step];
        if (holder is System.Text.Json.Nodes.JsonArray array) array[int.Parse(path[^1])] = next;
        else holder![path[^1]] = next;
        var made = node with
        {
            Activity = node.Activity with
            {
                Payload = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(payload, SearchJson.Default.JsonNode),
            },
        };
        // A translation must not break what the learner answers.
        if (field == "source")
        {
            var question = payload["question"]?.ToString() ?? "";
            var problem = node.Activity.ModuleId == LearnerContract.ScenarioModule
                ? ScenarioSources.Read(new(question, next)).Problem : ExerciseSources.Read(node.Activity.ModuleId, new(question, next)).Problem;
            if (problem is not null) return (null, problem);
        }
        return (made, null);
    }
}
