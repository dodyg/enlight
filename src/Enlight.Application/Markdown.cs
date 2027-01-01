using System.Text;
using System.Text.RegularExpressions;
using Enlight.Contracts;
using Markdig;
using Markdig.Extensions.Alerts;
using Markdig.Extensions.DefinitionLists;
using Markdig.Extensions.EmphasisExtras;
using Markdig.Extensions.Footnotes;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Enlight.Application;

/// <summary>Something in Markdown source that will not reach the learner as written, and where it is.</summary>
public sealed record MarkdownDiagnostic(string Code, int Line, int Column, string Message, bool Blocks = false);

public sealed record MarkdownDocumentResult(MarkdownNode[] Nodes, MarkdownDiagnostic[] Diagnostics)
{
    public bool Blocked => Diagnostics.Any(d => d.Blocks);
}

/// <summary>
/// Enlight Markdown v1: CommonMark with strikethrough, tables, task lists, footnotes, definition lists and
/// callouts. Raw HTML stays text, nothing is fetched, and only web, mail and course links are kept.
/// The parser configuration and source locations follow Larik.Markdown (third-party/Larik/LICENSE).
/// </summary>
public static class EnlightMarkdown
{
    public const int MostCharacters = 100_000;
    private const int MostDepth = 24;
    private const string CoursePrefix = "enlight://lesson/";

    internal static readonly MarkdownPipeline Pipeline = Build();

    private static MarkdownPipeline Build()
    {
        var builder = new MarkdownPipelineBuilder()
            .UsePreciseSourceLocation()
            .UsePipeTables()
            .UseTaskLists()
            .UseFootnotes()
            .UseDefinitionLists()
            .UseAlertBlocks()
            .UseEmphasisExtras(EmphasisExtraOptions.Strikethrough)
            .DisableHtml();
        return builder.Build();
    }

    public static MarkdownDocumentResult Parse(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Length > MostCharacters)
            return Plain(source[..MostCharacters], new("too-long", 1, 1,
                $"Text is longer than {MostCharacters:N0} characters. Split it into several components.", true));
        try
        {
            var reader = new Reader(source);
            var nodes = reader.Blocks(Markdig.Markdown.Parse(source, Pipeline), 0);
            return new(nodes, [.. reader.Found.OrderBy(d => d.Line).ThenBy(d => d.Column)]);
        }
        catch (ArgumentException)
        {
            // The parser refuses very deep nesting.
            return Plain(source, TooDeep(1, 1));
        }
    }

    private static MarkdownDiagnostic TooDeep(int line, int column) =>
        new("too-deep", line, column, "Lists or quotes are nested too deeply.", true);

    private static MarkdownDocumentResult Plain(string source, MarkdownDiagnostic why) =>
        new([new("p") { Children = [Leaf("text", source)] }], [why]);

    private static MarkdownNode Leaf(string type, string text) => new(type) { Text = text };

    /// <summary>Where the source holds code or the destination of a link: not words to search or check.</summary>
    public static IReadOnlyList<(int Start, int End)> Protected(string source)
    {
        if (source.Length > MostCharacters) return [];
        var found = new List<(int, int)>();
        try
        {
            foreach (var item in Markdig.Markdown.Parse(source, Pipeline).Descendants())
            {
                if (item is CodeBlock or CodeInline or AutolinkInline) found.Add((item.Span.Start, item.Span.End + 1));
                else if (item is LinkInline { UrlSpan: { Length: > 0 } url }) found.Add((url.Start, url.End + 1));
                else if (item is LinkReferenceDefinition definition)
                    found.Add((definition.UrlSpan.Start, definition.UrlSpan.End + 1));
            }
        }
        catch (ArgumentException) { return [(0, source.Length)]; }
        return found;
    }

    /// <summary>Every node of one type, however deep.</summary>
    public static IEnumerable<MarkdownNode> OfType(IEnumerable<MarkdownNode> nodes, string type) =>
        nodes.SelectMany(n => n.Type == type ? [n] : OfType(n.Children ?? [], type));

    /// <summary>Every course link in the nodes, as the text after the scheme.</summary>
    public static IEnumerable<string> CourseLinks(IEnumerable<MarkdownNode> nodes) =>
        nodes.SelectMany(n => n.Type == "courseLink" ? [n.Href!] : CourseLinks(n.Children ?? []));

    /// <summary>The words a learner reads, without any mark, one line for each block.</summary>
    public static string VisibleText(IEnumerable<MarkdownNode> nodes)
    {
        var text = new StringBuilder();
        void Add(MarkdownNode node)
        {
            if (node.Text is { } words) text.Append(words);
            foreach (var child in node.Children ?? []) Add(child);
            if (node.Type is "p" or "heading" or "li" or "code" or "row" or "dt" or "dd" or "br") text.Append('\n');
            else if (node.Type is "th" or "td") text.Append(' ');
        }
        foreach (var node in nodes) Add(node);
        return text.ToString().Trim();
    }

    private sealed class Reader(string source)
    {
        public List<MarkdownDiagnostic> Found { get; } = [];

        private void Note(MarkdownObject at, string code, string message, bool blocks = false) =>
            Found.Add(new(code, at.Line + 1, at.Column + 1, message, blocks));

        public MarkdownNode[] Blocks(IEnumerable<Block> blocks, int depth)
        {
            var made = new List<MarkdownNode>();
            foreach (var block in blocks)
            {
                if (depth > MostDepth)
                {
                    Found.Add(TooDeep(block.Line + 1, block.Column + 1));
                    break;
                }
                switch (block)
                {
                    case HeadingBlock heading:
                        made.Add(new("heading") { Level = heading.Level, Children = Inlines(heading.Inline, depth) });
                        break;
                    case ParagraphBlock paragraph:
                        made.Add(Reference(paragraph) ?? new("p") { Children = Inlines(paragraph.Inline, depth) });
                        break;
                    case AlertBlock alert:
                        made.Add(new("callout")
                        {
                            Text = alert.Kind.ToString().ToLowerInvariant(), Children = Blocks(alert, depth + 1),
                        });
                        break;
                    case QuoteBlock quote:
                        made.Add(new("quote") { Children = Blocks(quote, depth + 1) });
                        break;
                    case ListBlock list:
                        made.Add(List(list, depth));
                        break;
                    case ThematicBreakBlock:
                        made.Add(new("hr"));
                        break;
                    case CodeBlock code:
                        var language = (code as FencedCodeBlock)?.Info?.Trim().ToLowerInvariant();
                        made.Add(Leaf("code", code.Lines.ToString()) with
                        {
                            Language = language is not null && Regex.IsMatch(language, @"\A[a-z0-9#+-]{1,20}\z") ? language : null,
                        });
                        break;
                    case Table table:
                        made.Add(Grid(table, depth));
                        break;
                    case DefinitionList definitions:
                        made.Add(new("dl") { Children = [.. definitions.OfType<DefinitionItem>().SelectMany(i => Item(i, depth))] });
                        break;
                    case FootnoteGroup notes:
                        made.Add(new("footnotes")
                        {
                            Children = [.. notes.OfType<Footnote>().Where(f => f.Order > 0).OrderBy(f => f.Order)
                                .Select(f => new MarkdownNode("footnote") { Level = f.Order, Children = Blocks(f, depth + 1) })],
                        });
                        break;
                    case ContainerBlock container:
                        made.AddRange(Blocks(container, depth + 1));
                        break;
                }
            }
            return [.. made];
        }

        // A paragraph that is a component directive, or null. One that is meant as such and is not says so.
        private MarkdownNode? Reference(ParagraphBlock paragraph)
        {
            if (paragraph.Span.End >= source.Length || paragraph.Span.Length <= 0) return null;
            var written = source.Substring(paragraph.Span.Start, paragraph.Span.Length).Trim();
            if (!written.StartsWith(":::component", StringComparison.Ordinal)) return null;
            var match = Regex.Match(written,
                @"\A:::component(?:[ \t]+type=""[\w.-]+"")?[ \t]+id=""([0-9a-fA-F-]{36})""[ \t]*\r?\n[ \t]*:::\z");
            if (match.Success && Guid.TryParse(match.Groups[1].Value, out var id))
                return new("componentRef") { Href = id.ToString("D") };
            Note(paragraph, "component-directive",
                "Write a component reference as :::component id=\"…\" with ::: on the next line, apart from other text.", true);
            return null;
        }

        private IEnumerable<MarkdownNode> Item(DefinitionItem item, int depth)
        {
            foreach (var term in item.OfType<DefinitionTerm>())
                yield return new("dt") { Children = Inlines(term.Inline, depth) };
            var body = Blocks(item.Where(b => b is not DefinitionTerm), depth + 1);
            yield return new("dd") { Children = body is [{ Type: "p" } only] ? only.Children : body };
        }

        private MarkdownNode List(ListBlock list, int depth)
        {
            var items = list.OfType<ListItemBlock>().Select(item =>
            {
                var content = Blocks(item, depth + 1);
                bool? done = item.Count > 0 && item[0] is ParagraphBlock { Inline.FirstChild: TaskList task }
                    ? task.Checked : null;
                // A tight list draws its text in the item itself, with no paragraph around it.
                if (!list.IsLoose)
                    content = [.. content.SelectMany(n => n.Type == "p" ? n.Children ?? [] : [n])];
                return new MarkdownNode("li") { Checked = done, Children = content };
            }).ToArray();
            int? start = list.IsOrdered && int.TryParse(list.OrderedStart, out var first) && first != 1 ? first : null;
            return new(list.IsOrdered ? "ol" : "ul") { Level = start, Children = items };
        }

        private MarkdownNode Grid(Table table, int depth)
        {
            var rows = table.OfType<TableRow>().Select(row => new MarkdownNode("row")
            {
                Children = [.. row.OfType<TableCell>().Select(cell => new MarkdownNode(row.IsHeader ? "th" : "td")
                {
                    Children = [.. Blocks(cell, depth + 1).SelectMany(n => n.Type == "p" ? n.Children ?? [] : [n])],
                })],
            }).ToArray();
            if (rows.Length > 0 && rows[0].Children!.All(c => c.Children is null or []))
                Note(table, "table-headers", "Give every table a header row that names its columns.");
            return new("table") { Children = rows };
        }

        private MarkdownNode[] Inlines(ContainerInline? container, int depth)
        {
            var made = new List<MarkdownNode>();
            var text = new StringBuilder();
            void Flush()
            {
                if (text.Length > 0) made.Add(Leaf("text", text.ToString()));
                text.Clear();
            }
            void Add(MarkdownNode node)
            {
                Flush();
                made.Add(node);
            }
            void Walk(Inline inline, int level)
            {
                if (level > MostDepth)
                {
                    Found.Add(TooDeep(inline.Line + 1, inline.Column + 1));
                    return;
                }
                switch (inline)
                {
                    case LiteralInline literal:
                        var words = literal.Content.ToString();
                        if (words.Contains('<') && LooksLikeTag(words))
                            Note(literal, "raw-html", "HTML is not interpreted. The learner sees it as text.");
                        text.Append(words);
                        break;
                    case HtmlEntityInline entity:
                        text.Append(entity.Transcoded.ToString());
                        break;
                    case CodeInline code:
                        Add(Leaf("codeSpan", code.Content));
                        break;
                    case LineBreakInline line:
                        if (line.IsHard) Add(new("br"));
                        else text.Append(' ');
                        break;
                    case EmphasisInline emphasis:
                        Add(new(emphasis.DelimiterChar == '~' ? "del" : emphasis.DelimiterCount >= 2 ? "strong" : "em")
                            { Children = Inlines(emphasis, level + 1) });
                        break;
                    case AutolinkInline auto:
                        var address = auto.IsEmail ? "mailto:" + auto.Url : auto.Url;
                        if (Web(address)) Add(new("link") { Href = address, Children = [Leaf("text", auto.Url)] });
                        else
                        {
                            Note(auto, "unsafe-link", "Only web, mail and lesson addresses can be linked.");
                            text.Append(auto.Url);
                        }
                        break;
                    case LinkInline link:
                        Link(link, level);
                        break;
                    case FootnoteLink note:
                        if (!note.IsBackLink) Add(new("footnoteRef") { Level = note.Footnote.Order });
                        break;
                    case TaskList:
                        break;
                    case ContainerInline other:
                        foreach (var child in other) Walk(child, level + 1);
                        break;
                    default:
                        if (inline.Span.Length > 0 && inline.Span.End < source.Length)
                            text.Append(source, inline.Span.Start, inline.Span.Length);
                        break;
                }
            }
            void Link(LinkInline link, int level)
            {
                var url = link.Url ?? "";
                var label = Inlines(link, level + 1);
                if (link.IsImage && url.StartsWith(MarkdownReferences.AssetScheme, StringComparison.OrdinalIgnoreCase)
                    && Guid.TryParse(url[MarkdownReferences.AssetScheme.Length..], out var asset))
                {
                    var alt = VisibleText(label).Trim();
                    if (alt.Length == 0) Note(link, "image-description", "Describe the picture between the square brackets.", true);
                    Add(new("image") { Href = asset.ToString("D"), Text = alt });
                }
                else if (link.IsImage)
                {
                    Note(link, "unsupported-image",
                        "Only pictures kept with the course are shown. Use Add picture to text, or an image component.");
                    Flush();
                    made.AddRange(label);
                }
                else if (url.StartsWith(CoursePrefix, StringComparison.OrdinalIgnoreCase))
                    Add(new("courseLink") { Href = url[CoursePrefix.Length..].ToLowerInvariant(), Children = label });
                else if (Web(url)) Add(new("link") { Href = url, Children = label });
                else
                {
                    Note(link, "unsafe-link", $"“{url}” cannot be linked. Use an https, http, mailto or lesson address.");
                    Flush();
                    made.AddRange(label);
                }
            }
            if (container is not null)
                foreach (var inline in container) Walk(inline, depth);
            Flush();
            return [.. made];
        }

        private static bool LooksLikeTag(string words)
        {
            var at = words.IndexOf('<');
            return at >= 0 && at + 1 < words.Length && (char.IsAsciiLetter(words[at + 1]) || words[at + 1] is '/' or '!');
        }

        private static bool Web(string url) => Uri.TryCreate(url, UriKind.Absolute, out var parsed)
            && parsed.Scheme is "https" or "http" or "mailto";
    }
}
