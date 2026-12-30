using System.Text;
using System.Text.RegularExpressions;
using Enlight.Contracts;

namespace Enlight.Application;

public sealed record EditorialFinding(Guid? Node, string Message);

/// <summary>One written problem: the field it is in, the words and what could stand there.</summary>
public sealed record WritingIssue(Guid Node, string Field, string Label, int Start, string Match, string Message,
    string[] Suggestions);

/// <summary>Spelling of one language. The desktop brings the system's; checks without one skip spelling.</summary>
public interface ISpeller
{
    /// <summary>Each wrong word as where it starts, how long it is and what it might have been.</summary>
    IEnumerable<(int Start, int Length, string[] Suggestions)> Check(string text);
}

/// <summary>Consistency of the whole course (QA05) and writing aid for its texts (AUTH06). Nothing is sent anywhere.</summary>
public static partial class Editorial
{
    public static EditorialFinding[] Check(CourseContent course)
    {
        var found = new List<EditorialFinding>();
        foreach (var same in course.Nodes.Where(n => n.Kind == NodeKind.Page)
            .GroupBy(n => n.Title.Trim(), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            found.Add(new(same.Last().Id, $"{same.Count()} lessons are called “{same.Key}”."));

        // A word spelled with and without a hyphen, or capitalised differently mid-sentence.
        var forms = new Dictionary<string, Dictionary<string, Guid>>(StringComparer.Ordinal);
        foreach (var node in course.Nodes)
        {
            if (node.Activity is { } activity && activity.ModuleId == LearnerContract.TextModule
                && CourseSearch.Texts(node).FirstOrDefault(t => t.Field == "text").Value is "" or "New text")
                found.Add(new(node.Id, $"“{node.Title}” has no text of its own yet."));
            foreach (var field in CourseSearch.Texts(node))
            {
                if (field.Field.StartsWith("sections/", StringComparison.Ordinal) && field.Field.EndsWith("/body", StringComparison.Ordinal)
                    && string.IsNullOrWhiteSpace(field.Value))
                    found.Add(new(node.Id, $"“{node.Title}”, {field.Label.ToLowerInvariant()} is empty."));
                if (field.Field == "title") continue;
                foreach (Match word in Word().Matches(Prose(field.Value, field.Markdown)))
                {
                    var key = word.Value.Replace("-", "").ToLowerInvariant();
                    var written = word.Value.Contains('-') ? word.Value.ToLowerInvariant() : key;
                    if (!forms.TryGetValue(key, out var seen)) forms[key] = seen = new(StringComparer.Ordinal);
                    seen.TryAdd(written, node.Id);
                }
            }
        }
        foreach (var (_, seen) in forms.Where(f => f.Value.Count > 1).OrderBy(f => f.Key, StringComparer.Ordinal))
            found.Add(new(seen.Values.Last(), $"Written two ways: {string.Join(" and ", seen.Keys.Order(StringComparer.Ordinal))}."));
        return [.. found];
    }

    /// <summary>The web addresses the course links to, for checking by hand or on request.</summary>
    public static (Guid Node, string Address)[] Links(CourseContent course) =>
        [.. course.Nodes.SelectMany(node => CourseSearch.Texts(node)
            .SelectMany(t => Address().Matches(t.Value).Select(m => (node.Id, m.Value.TrimEnd('.', ',', ';', ':', ')')))))
            .DistinctBy(l => l.Item2)];

    /// <param name="words">Words that are right in this course.</param>
    /// <param name="preferred">What to write instead of a term, as avoided and preferred.</param>
    public static WritingIssue[] Writing(CourseContent course, ISpeller? speller, IReadOnlySet<string> words,
        IReadOnlyList<(string Avoid, string Use)> preferred, Guid? page = null)
    {
        var index = course.Nodes.ToDictionary(n => n.Id);
        bool OnPage(CourseNode node)
        {
            for (CourseNode? at = node; at is not null; at = index.GetValueOrDefault(at.ParentId))
                if (at.Id == page) return true;
            return false;
        }
        var found = new List<WritingIssue>();
        foreach (var node in course.Nodes.Where(n => page is null || OnPage(n)))
            foreach (var field in CourseSearch.Texts(node))
            {
                var text = Prose(field.Value, field.Markdown);
                if (string.IsNullOrWhiteSpace(text)) continue;
                void Add(int at, int length, string message, params string[] suggestions) => found.Add(new(
                    node.Id, field.Field, $"{node.Title} · {field.Label}", at, field.Value.Substring(at, length), message, suggestions));
                foreach (Match twice in Repeated().Matches(text))
                    Add(twice.Index, twice.Length, "The same word twice.", twice.Groups[1].Value);
                foreach (Match gap in Spaces().Matches(text))
                    Add(gap.Index, gap.Length, "More than one space.", " ");
                foreach (Match space in SpaceBefore().Matches(text))
                    Add(space.Index, space.Length, "A space before punctuation.", space.Value.TrimStart());
                foreach (var (avoid, use) in preferred)
                    foreach (Match term in Regex.Matches(text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(avoid)}(?![\p{{L}}\p{{N}}])",
                        RegexOptions.IgnoreCase))
                        Add(term.Index, term.Length, $"The course writes “{use}”.", use);
                if (speller is null) continue;
                foreach (var (start, length, suggestions) in speller.Check(text))
                    if (start >= 0 && length > 0 && start + length <= text.Length
                        && !words.Contains(text.Substring(start, length).ToLowerInvariant()))
                        Add(start, length, "Not in the dictionary.", [.. suggestions.Take(3)]);
            }
        return [.. found];
    }

    // The text with code and addresses blanked, so that positions stay and nothing in them is read.
    private static string Prose(string value, bool markdown)
    {
        var text = new StringBuilder(value);
        void Blank(int from, int to)
        {
            for (var i = Math.Max(0, from); i < Math.Min(text.Length, to); i++)
                if (text[i] != '\n') text[i] = '\u0001';
        }
        if (markdown)
            foreach (var span in EnlightMarkdown.Protected(value)) Blank(span.Start, span.End);
        foreach (Match address in Address().Matches(value)) Blank(address.Index, address.Index + address.Length);
        return text.ToString();
    }

    [GeneratedRegex(@"[\p{L}]+(?:-[\p{L}]+)*")]
    private static partial Regex Word();

    [GeneratedRegex(@"(?<![\p{L}])([\p{L}]+) \1(?![\p{L}])", RegexOptions.IgnoreCase)]
    private static partial Regex Repeated();

    [GeneratedRegex(@"(?<=[^\s\u0001]) {2,}(?=[^\s\u0001])")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"(?<=[\p{L}\p{N}]) +[,;!?](?![\p{L}\p{N}])")]
    private static partial Regex SpaceBefore();

    [GeneratedRegex(@"(?:https?://|mailto:|enlight://|asset://)[^\s)\]>""]+")]
    private static partial Regex Address();
}
