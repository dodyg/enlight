using System.Text.Json;
using System.Text.Json.Nodes;
using Enlight.Contracts;

namespace Enlight.Application;

public enum SearchKind { Everything, Titles, Text, Questions, Sections, Media, Modules }

/// <summary>One occurrence and where it is: a node, the field in it and the place in that field.</summary>
/// <param name="Field">“title”, or the path of a value in the activity's payload, such as <c>sections/0/body</c>.</param>
public sealed record TextHit(
    Guid Node, string Field, string Label, int Start, int Length, string Before, string Match, string After);

/// <summary>
/// Literal search and replacement over what authors write. IDs, answer keys, settings, and in Markdown the code
/// and the link destinations, are never searched and so never replaced.
/// </summary>
public static class CourseSearch
{
    private sealed record Field(string Path, string Label, string Value, bool Markdown);

    private const int Context = 30;

    public static TextHit[] Find(CourseContent course, string query, bool matchCase = false, Guid? page = null,
        SearchKind kind = SearchKind.Everything, IReadOnlyList<LearnerModule>? modules = null)
    {
        if (query.Length == 0) return [];
        var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var index = course.Nodes.ToDictionary(n => n.Id);
        bool OnPage(CourseNode node)
        {
            for (CourseNode? at = node; at is not null; at = index.GetValueOrDefault(at.ParentId))
                if (at.Id == page) return true;
            return false;
        }
        var found = new List<TextHit>();
        foreach (var node in course.Nodes.Where(n => page is null || OnPage(n)))
        {
            foreach (var field in Fields(node, kind, modules))
            {
                var skipped = field.Markdown ? EnlightMarkdown.Protected(field.Value) : [];
                for (var at = field.Value.IndexOf(query, comparison); at >= 0;
                     at = field.Value.IndexOf(query, at + query.Length, comparison))
                {
                    if (skipped.Any(s => at < s.End && at + query.Length > s.Start)) continue;
                    var from = Math.Max(0, at - Context);
                    var to = Math.Min(field.Value.Length, at + query.Length + Context);
                    static string Line(string text) => text.ReplaceLineEndings(" ");
                    found.Add(new(node.Id, field.Path, $"{node.Title} · {field.Label}", at, query.Length,
                        (from > 0 ? "…" : "") + Line(field.Value[from..at]), field.Value.Substring(at, query.Length),
                        Line(field.Value[(at + query.Length)..to]) + (to < field.Value.Length ? "…" : "")));
                }
            }
        }
        return [.. found];
    }

    /// <summary>Every authored text of a node, by where it is. Answer keys are not among them.</summary>
    public static (string Field, string Label, string Value, bool Markdown)[] Texts(CourseNode node,
        IReadOnlyList<LearnerModule>? modules = null) =>
        [.. Fields(node, SearchKind.Everything, modules).Select(f => (f.Path, f.Label, f.Value, f.Markdown))];

    /// <summary>
    /// The nodes with the chosen occurrences replaced, or why nothing may change. Properties that are not
    /// searched keep their values.
    /// </summary>
    public static (CourseNode[] Changed, string? Problem) Replace(
        CourseContent course, IReadOnlyList<TextHit> chosen, string replacement)
    {
        var changed = new List<CourseNode>();
        foreach (var group in chosen.GroupBy(h => h.Node))
        {
            var node = course.Nodes.FirstOrDefault(n => n.Id == group.Key);
            if (node is null) return Stale();
            JsonNode? payload = null;
            foreach (var field in group.GroupBy(h => h.Field))
            {
                JsonNode? holder = null;
                string last = "";
                string? value;
                if (field.Key == "title") value = node.Title;
                else
                {
                    if (node.Activity is null) return Stale();
                    payload ??= JsonNode.Parse(node.Activity.Payload);
                    var path = field.Key.Split('/');
                    holder = payload;
                    foreach (var step in path[..^1]) holder = At(holder, step);
                    last = path[^1];
                    value = At(holder, last) is JsonValue text && text.TryGetValue<string>(out var read) ? read : null;
                }
                if (value is null) return Stale();
                var end = value.Length;
                foreach (var hit in field.OrderByDescending(h => h.Start))
                {
                    if (hit.Start + hit.Length > end || value.Substring(hit.Start, hit.Length) != hit.Match)
                        return Stale();
                    value = value[..hit.Start] + replacement + value[(hit.Start + hit.Length)..];
                    end = hit.Start;
                }
                if (field.Key == "title")
                {
                    if (string.IsNullOrWhiteSpace(value) || value.Any(char.IsControl))
                        return ([], $"“{node.Title}” would be left without a usable title.");
                    node = node with { Title = value.Trim() };
                }
                else if (holder is JsonArray list) list[int.Parse(last)] = value;
                else holder![last] = value;
            }
            if (payload is not null)
                node = node with
                {
                    Activity = node.Activity! with { Payload = JsonSerializer.SerializeToUtf8Bytes(payload, SearchJson.Default.JsonNode) },
                };
            changed.Add(node);
        }
        return ([.. changed], null);

        static (CourseNode[], string?) Stale() => ([], "The course changed since the search. Search again.");
    }

    private static JsonNode? At(JsonNode? holder, string step) => holder switch
    {
        JsonObject map => map[step],
        JsonArray list when int.TryParse(step, out var at) && at >= 0 && at < list.Count => list[at],
        _ => null,
    };

    private static IEnumerable<Field> Fields(CourseNode node, SearchKind kind, IReadOnlyList<LearnerModule>? modules)
    {
        if (kind is SearchKind.Everything or SearchKind.Titles) yield return new("title", "Title", node.Title, false);
        if (node.Activity is not { } activity || kind == SearchKind.Titles) yield break;
        var module = modules?.FirstOrDefault(m =>
            m.ModuleId == activity.ModuleId && m.SchemaVersion == activity.SchemaVersion);
        var own = activity.ModuleId switch
        {
            LearnerContract.TextModule => SearchKind.Text,
            var q when LearnerContract.IsGradable(q) => SearchKind.Questions,
            var interaction when LearnerContract.IsInteraction(interaction) => SearchKind.Sections,
            LearnerContract.AccordionModule or LearnerContract.HotspotsModule
                or LearnerContract.TabsModule or LearnerContract.FlashcardsModule or LearnerContract.TimelineModule
                or LearnerContract.ProcessModule or LearnerContract.GlossaryModule or LearnerContract.CarouselModule => SearchKind.Sections,
            LearnerContract.ImageModule or LearnerContract.AudioModule or LearnerContract.VideoModule
                or LearnerContract.InteractiveVideoModule => SearchKind.Media,
            _ => SearchKind.Modules,
        };
        if (kind != SearchKind.Everything && kind != own) yield break;
        JsonNode? payload;
        try { payload = JsonNode.Parse(activity.Payload); }
        catch (JsonException) { yield break; }
        if (payload is not JsonObject map) yield break;
        var markdown = activity.ModuleId == LearnerContract.TextModule && activity.SchemaVersion == MarkdownTextData.Schema;
        // Text in a dialect this build cannot read is left alone.
        if (markdown && (map["dialect"] as JsonValue)?.ToString() != MarkdownTextData.Current) yield break;
        if (own == SearchKind.Text && activity.SchemaVersion > MarkdownTextData.Schema) yield break;

        IEnumerable<Field> One(string name, string label, bool formatted = false)
        {
            if (map[name] is JsonValue value && value.TryGetValue<string>(out var text))
                yield return new(name, label, text, formatted);
        }
        IEnumerable<Field> Many(string name, string label)
        {
            if (map[name] is not JsonArray list) yield break;
            for (var i = 0; i < list.Count; i++)
                if (list[i] is JsonValue value && value.TryGetValue<string>(out var text))
                    yield return new($"{name}/{i}", $"{label} {i + 1}", text, false);
        }
        IEnumerable<Field> All() => own switch
        {
            SearchKind.Text => [.. One("text", "Text", markdown), .. One("summary", "Disclosure heading"),
                .. One("detail", "Disclosure text", markdown)],
            SearchKind.Questions => [.. One("question", "Question"), .. Many("choices", "Choice"),
                .. One("feedbackCorrect", "Feedback when correct"), .. One("feedbackIncorrect", "Feedback when not correct")],
            SearchKind.Media => [.. One("alt", "Description"), .. One("caption", "Caption"),
                .. One("transcript", "Transcript")],
            SearchKind.Sections => Sections(map),
            // Only what the module declares as text.
            _ => (module?.Fields ?? new Dictionary<string, string>()).OrderBy(f => f.Key, StringComparer.Ordinal)
                .SelectMany(f => f.Value == "text" ? One(f.Key, f.Key) : f.Value == "texts" ? Many(f.Key, f.Key) : []),
        };
        foreach (var field in All()) yield return field;
    }

    private static IEnumerable<Field> Sections(JsonObject map)
    {
        if (map["sections"] is not JsonArray sections) yield break;
        for (var i = 0; i < sections.Count; i++)
            foreach (var (name, label) in new[] { ("title", "heading"), ("body", "text") })
                if (sections[i] is JsonObject section && section[name] is JsonValue value
                    && value.TryGetValue<string>(out var text))
                    yield return new($"sections/{i}/{name}", $"Section {i + 1} {label}", text, false);
    }
}

[System.Text.Json.Serialization.JsonSerializable(typeof(JsonNode))]
internal sealed partial class SearchJson : System.Text.Json.Serialization.JsonSerializerContext;
