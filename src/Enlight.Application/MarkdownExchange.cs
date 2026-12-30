using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Enlight.Contracts;
using Markdig.Extensions.Footnotes;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Enlight.Application;

/// <summary>Markdown as it was written, or an image. An image has the full path of its file.</summary>
public sealed record ImportPart(string? Text, string? Image = null, string Alt = "");
public sealed record ImportBlock(List<ImportPart> Parts);
public sealed record ImportArticle(string Title, List<ImportBlock> Blocks);
public sealed record ImportLesson(string Title, List<ImportArticle> Articles);

/// <summary>What importing would add, and what the author should know before it does.</summary>
public sealed record ImportPlan(string Title, ImportLesson[] Lessons, string[] Notes)
{
    public IEnumerable<ImportPart> Parts => Lessons.SelectMany(l => l.Articles).SelectMany(a => a.Blocks)
        .SelectMany(b => b.Parts);
    public string[] Images => [.. Parts.Where(p => p.Image is not null).Select(p => p.Image!).Distinct()];
}

public sealed record ExportImage(string Name, Asset Asset);
public sealed record ExportDocument(string Markdown, ExportImage[] Images, string[] Notes);

/// <summary>
/// Courses as Markdown. The first level 1 heading names the document, level 2 starts a lesson, level 3 an
/// article, and a horizontal rule a block.
/// </summary>
public static class MarkdownExchange
{
    public const int MostBytes = 2 << 20;
    private const int MostFiles = 200;

    /// <summary>One document, or every Markdown file below a folder in the order of their names.</summary>
    /// <exception cref="InvalidDataException">There is nothing to read, or too much.</exception>
    public static ImportPlan Read(string path)
    {
        var folder = Directory.Exists(path);
        var root = Path.GetFullPath(folder ? path : Path.GetDirectoryName(Path.GetFullPath(path))!);
        var files = folder
            ? Directory.EnumerateFiles(root, "*.md",
                new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint })
                .OrderBy(f => Path.GetRelativePath(root, f).Replace('\\', '/'), StringComparer.OrdinalIgnoreCase)
                .ThenBy(f => f, StringComparer.Ordinal).ToArray()
            : [path];
        if (files.Length == 0) throw new InvalidDataException("The folder holds no Markdown (.md) files.");
        if (files.Length > MostFiles) throw new InvalidDataException($"Import at most {MostFiles} files at once.");
        var lessons = new List<ImportLesson>();
        var notes = new List<string>();
        var title = "";
        foreach (var file in files)
        {
            var info = new FileInfo(file);
            if (info.Length > MostBytes) throw new InvalidDataException($"{info.Name} is larger than 2 MB.");
            string source;
            try { source = new UTF8Encoding(false, true).GetString(File.ReadAllBytes(file)).TrimStart('\uFEFF'); }
            catch (DecoderFallbackException) { throw new InvalidDataException($"{info.Name} is not UTF-8 text."); }
            var named = Document(source.ReplaceLineEndings("\n"), file, root, lessons, notes);
            if (title.Length == 0) title = named;
        }
        if (lessons.Count == 0) throw new InvalidDataException("There is no text to import.");
        return new(title, [.. lessons], [.. notes]);
    }

    private static string Document(string source, string file, string root, List<ImportLesson> lessons, List<string> notes)
    {
        var name = Path.GetFileName(file);
        var title = "";
        var front = FrontMatter(ref source, name, notes);
        if (front.TryGetValue("title", out var stated)) title = stated;
        var document = Markdig.Markdown.Parse(source, EnlightMarkdown.Pipeline);
        string Slice(SourceSpan span) => span.Start < 0 || span.End < span.Start || span.End >= source.Length
            ? "" : source[span.Start..(span.End + 1)];
        var links = document.Descendants<LinkReferenceDefinition>().Where(d => d is not FootnoteLinkReferenceDefinition)
            .Select(d => (Mark: $"[{d.Label}]", Source: Slice(d.Span))).Where(d => d.Source.Length > 0).ToArray();
        var footnotes = document.OfType<FootnoteGroup>().SelectMany(g => g.OfType<Footnote>())
            .Select(f => (Mark: $"[{f.Label}]", Source: $"[{f.Label}]: " + string.Join("\n\n    ",
                f.Select(b => Slice(b.Span))))).ToArray();

        ImportLesson? lesson = null;
        ImportArticle? article = null;
        ImportBlock? block = null;
        var text = new List<string>();

        string Fallback() => title.Length > 0 ? title : Path.GetFileNameWithoutExtension(file);
        ImportBlock Block()
        {
            if (lesson is null) lessons.Add(lesson = new(Usable(Fallback()), []));
            if (article is null) lesson.Articles.Add(article = new(lesson.Title, []));
            if (block is null) article.Blocks.Add(block = new([]));
            return block;
        }
        void Flush()
        {
            if (text.Count == 0) return;
            var written = string.Join("\n\n", text);
            foreach (var (mark, definition) in links.Concat(footnotes))
                if (written.Contains(mark, StringComparison.OrdinalIgnoreCase)) written += "\n\n" + definition;
            var target = Block();
            foreach (var found in EnlightMarkdown.Parse(written).Diagnostics.DistinctBy(d => d.Code))
                notes.Add($"{name}, {lesson!.Title}: {found.Message}");
            target.Parts.Add(new(written));
            text.Clear();
        }
        // A heading with nothing under it still makes its lesson or article.
        void Close()
        {
            Flush();
            if (lesson is not null && lesson.Articles.Count == 0) lesson.Articles.Add(new(lesson.Title, []));
        }

        var named = false;
        foreach (var item in document)
        {
            switch (item)
            {
                case LinkReferenceDefinitionGroup or FootnoteGroup: break;
                case HeadingBlock { Level: 1 } heading when !named:
                    named = true;
                    if (title.Length == 0) title = Plain(heading.Inline);
                    break;
                case HeadingBlock { Level: <= 2 } heading:
                    Close();
                    lessons.Add(lesson = new(Usable(Plain(heading.Inline)), []));
                    (article, block) = (null, null);
                    break;
                case HeadingBlock { Level: 3 } heading:
                    Flush();
                    if (lesson is null) lessons.Add(lesson = new(Usable(Fallback()), []));
                    lesson.Articles.Add(article = new(Usable(Plain(heading.Inline)), []));
                    block = null;
                    break;
                case ThematicBreakBlock:
                    Flush();
                    block = null;
                    break;
                case ParagraphBlock paragraph when Images(paragraph) is { } images:
                    var files = images.Select(i => (i, Path: Within(root, file, i.Url))).ToArray();
                    if (files.Any(i => i.Path is null))
                    {
                        foreach (var (image, _) in files.Where(i => i.Path is null))
                            notes.Add($"{name}: the image “{image.Url}” is not a file beside the document. "
                                + "Its line is kept as text.");
                        text.Add(Slice(item.Span));
                        break;
                    }
                    Flush();
                    foreach (var (image, path) in files) Block().Parts.Add(new(null, path, Plain(image)));
                    break;
                default:
                    var slice = Slice(item.Span);
                    if (slice.Length > 0) text.Add(slice);
                    break;
            }
        }
        Close();
        return title;
    }

    // Only these keys mean anything. The rest are named, not applied.
    private static Dictionary<string, string> FrontMatter(ref string source, string name, List<string> notes)
    {
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!source.StartsWith("---\n", StringComparison.Ordinal)) return found;
        var end = source.IndexOf("\n---\n", 3, StringComparison.Ordinal);
        if (end < 0) return found;
        var lines = source[4..(end + 1)].Split('\n', StringSplitOptions.RemoveEmptyEntries);
        // A rule followed by prose is not front matter.
        if (lines.Length > 0 && !lines[0].Contains(':')) return found;
        foreach (var line in lines)
        {
            var at = line.IndexOf(':');
            if (at > 0 && line[0] != ' ') found[line[..at].Trim()] = line[(at + 1)..].Trim().Trim('"', '\'');
        }
        var unused = found.Keys.Where(k => !k.Equals("title", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (unused.Length > 0) notes.Add($"{name}: front matter not imported: {string.Join(", ", unused)}.");
        source = source[(end + 5)..];
        return found;
    }

    // The images of a paragraph that holds nothing else.
    private static LinkInline[]? Images(ParagraphBlock paragraph)
    {
        var images = new List<LinkInline>();
        foreach (var inline in paragraph.Inline ?? Enumerable.Empty<Inline>())
        {
            if (inline is LinkInline { IsImage: true } image) images.Add(image);
            else if (inline is not LineBreakInline
                && !(inline is LiteralInline literal && string.IsNullOrWhiteSpace(literal.Content.ToString()))) return null;
        }
        return images.Count > 0 ? [.. images] : null;
    }

    private static string? Within(string root, string document, string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || url.Contains(':')) return null;
        try
        {
            var path = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(document))!,
                Uri.UnescapeDataString(url)));
            var relative = Path.GetRelativePath(root, path);
            if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative) || !File.Exists(path))
                return null;
            // A link could lead anywhere, so none is followed.
            for (var at = path; at.Length > root.Length; at = Path.GetDirectoryName(at)!)
                if (File.GetAttributes(at).HasFlag(FileAttributes.ReparsePoint)) return null;
            return path;
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string Plain(ContainerInline? inline) => inline is null ? "" : string.Concat(inline.Select(i => i switch
    {
        LiteralInline literal => literal.Content.ToString(),
        CodeInline code => code.Content,
        ContainerInline container => Plain(container),
        LineBreakInline => " ",
        _ => "",
    }));

    private static string Usable(string title)
    {
        var clean = new string([.. title.Where(c => !char.IsControl(c))]).Trim();
        return clean.Length == 0 ? "Untitled" : clean.Length > 200 ? clean[..200] : clean;
    }

    public static ExportDocument Write(CourseContent course, string title)
    {
        var written = new StringBuilder($"# {Escape(title)}\n");
        var images = new Dictionary<Guid, ExportImage>();
        var notes = new List<string>();
        var children = course.Nodes.ToLookup(n => n.ParentId);
        void Walk(CourseNode node, string page, bool first)
        {
            switch (node.Kind)
            {
                case NodeKind.Page: page = node.Title; written.Append($"\n## {Escape(node.Title)}\n"); break;
                case NodeKind.Article: written.Append($"\n### {Escape(node.Title)}\n"); break;
                // Blank lines, or the rule would turn the line above into a heading.
                case NodeKind.Block when !first: written.Append("\n---\n"); break;
                case NodeKind.Component: Component(node, page); break;
                case NodeKind.Group: notes.Add($"The group “{node.Title}” is not kept; its lessons are."); break;
            }
            var at = 0;
            foreach (var child in children[node.Id]) Walk(child, page, at++ == 0);
        }
        void Component(CourseNode node, string page)
        {
            var activity = node.Activity;
            var payload = activity is null ? null : JsonNode.Parse(activity.Payload) as JsonObject;
            string Value(string key) => payload?[key]?.ToString() ?? "";
            if (activity?.ModuleId == LearnerContract.TextModule && activity.SchemaVersion <= MarkdownTextData.Schema)
            {
                var markdown = activity.SchemaVersion == MarkdownTextData.Schema;
                string Source(string text) => Demote(markdown ? text : MarkdownConversion.FromPlain(text), page);
                // A picture in the text is written beside the document, and named by that path.
                string Beside(string text)
                {
                    foreach (var held in course.Assets.Where(a => node.AssetIds.Contains(a.Id)
                        && a.MediaType.StartsWith("image/", StringComparison.Ordinal)))
                    {
                        var address = MarkdownReferences.AssetScheme + held.Id.ToString("D");
                        if (!text.Contains(address, StringComparison.OrdinalIgnoreCase)) continue;
                        var path = "images/" + held.Sha256[..16] + Path.GetExtension(held.RelativePath);
                        images[held.Id] = new(path, held);
                        text = text.Replace(address, path, StringComparison.OrdinalIgnoreCase);
                    }
                    return text;
                }
                written.Append($"\n{Beside(Source(Value("text"))).Trim('\n')}\n");
                if (Value("summary").Length == 0 && Value("detail").Length == 0) return;
                notes.Add($"{page}: a disclosure is written as a heading and its text, and stays open.");
                written.Append($"\n#### {Escape(Value("summary"))}\n\n{Beside(Source(Value("detail"))).Trim('\n')}\n");
                return;
            }
            var asset = node.AssetIds.Select(id => course.Assets.FirstOrDefault(a => a.Id == id))
                .FirstOrDefault(a => a?.MediaType.StartsWith("image/", StringComparison.Ordinal) == true);
            if (activity?.ModuleId == LearnerContract.ImageModule && asset is not null)
            {
                var name = "images/" + asset.Sha256[..16] + Path.GetExtension(asset.RelativePath);
                images[asset.Id] = new(name, asset);
                var alt = payload?["decorative"]?.GetValue<bool>() == true ? "" : Value("alt");
                written.Append($"\n![{Escape(alt)}]({name})\n");
                if (Value("caption").Length > 0) notes.Add($"{page}: an image caption is not written.");
                return;
            }
            notes.Add($"{page}: “{node.Title}” has no Markdown form and is left out.");
        }
        // Headings that would be read back as structure move down, and rules that would split a block are named.
        string Demote(string source, string page)
        {
            source = source.ReplaceLineEndings("\n");
            var document = Markdig.Markdown.Parse(source, EnlightMarkdown.Pipeline);
            if (document.OfType<ThematicBreakBlock>().Any())
                notes.Add($"{page}: a horizontal rule inside text will start a new block when imported.");
            foreach (var heading in document.OfType<HeadingBlock>().Where(h => h.Level <= 3)
                         .OrderByDescending(h => h.Span.Start))
                source = source[..heading.Span.Start] + "#### " + Escape(Plain(heading.Inline))
                    + source[(heading.Span.End + 1)..];
            return source;
        }
        var top = 0;
        foreach (var node in children[course.Header.Id]) Walk(node, "", top++ == 0);
        return new(written.ToString(), [.. images.Values], [.. notes.Distinct()]);
    }

    private static string Escape(string text) => string.Concat(text.ReplaceLineEndings(" ")
        .Select(c => c is '\\' or '[' or ']' or '*' or '_' or '`' or '<' or '#' ? $"\\{c}" : c.ToString()));
}
