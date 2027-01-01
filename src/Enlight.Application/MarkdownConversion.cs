using System.Text;
using System.Text.RegularExpressions;

namespace Enlight.Application;

/// <summary>
/// Turns schema 1 text, where only hugging * and ** and simple lists mean anything, into Markdown that reads the
/// same. Everything else is escaped. It follows prose() in the player.
/// </summary>
public static partial class MarkdownConversion
{
    public static string FromPlain(string text)
    {
        var blocks = BlankLines().Split(text.ReplaceLineEndings("\n")).Where(b => !string.IsNullOrWhiteSpace(b));
        var made = new List<string>();
        foreach (var block in blocks)
        {
            var lines = block.Split('\n').Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l.TrimEnd()).ToArray();
            string? list = null;
            foreach (var (start, ordered) in new[] { (Bullet(), false), (Number(), true) })
                if (list is null && lines.All(l => start.IsMatch(l)))
                    list = string.Join('\n', lines.Select((l, at) =>
                        (ordered ? $"{at + 1}. " : "- ") + Line(start.Replace(l, "", 1))));
            made.Add(list ?? string.Join('\n', lines.Select(l => Line(l.TrimStart()))));
        }
        return string.Join("\n\n", made);
    }

    private static string Line(string line)
    {
        var made = new StringBuilder();
        var parts = Marks().Split(line);
        for (var at = 0; at < parts.Length; at++)
        {
            if (at % 2 == 0) made.Append(Escape(parts[at]));
            else
            {
                var marks = parts[at].StartsWith("**", StringComparison.Ordinal) ? "**" : "*";
                made.Append(marks).Append(Escape(parts[at][marks.Length..^marks.Length])).Append(marks);
            }
        }
        // Signs that only mean something at the start of a line.
        var result = made.ToString();
        if (result.Length > 0 && result[0] is '+' or '-' or '=' or ':') return "\\" + result;
        var number = LeadingNumber().Match(result);
        return number.Success ? result.Insert(number.Length - 1, "\\") : result;
    }

    private static string Escape(string text) => Special().Replace(text, "\\$0");

    [GeneratedRegex(@"\n\s*\n")]
    private static partial Regex BlankLines();
    [GeneratedRegex(@"^\s*-\s+")]
    private static partial Regex Bullet();
    [GeneratedRegex(@"^\s*\d+[.)]\s+")]
    private static partial Regex Number();
    [GeneratedRegex(@"(\*\*[^*\s](?:[^*]*[^*\s])?\*\*|\*[^*\s](?:[^*]*[^*\s])?\*)")]
    private static partial Regex Marks();
    [GeneratedRegex(@"[\\`*_\[\]<>#~|&^]")]
    private static partial Regex Special();
    [GeneratedRegex(@"^\d+[.)](?=\s|$)")]
    private static partial Regex LeadingNumber();
}
