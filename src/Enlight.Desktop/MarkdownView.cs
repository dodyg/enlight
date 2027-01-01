using System.Text.RegularExpressions;
using Enlight.Application;
using Enlight.Contracts;
using Goo;
using Goo.Widgets;

/// <summary>
/// Editing Markdown source: the writing areas, their highlighting and messages, and the formatting module's
/// toolbar. The source stays editable in a plain area when the module is off.
/// </summary>
internal sealed partial class Workspace
{
    private sealed record Source(TextEditorController Controller, TextPresentationLayer Layer) : IDisposable
    {
        public string Styled { get; set; } = "";
        // A text area cannot change its controller, so a new one needs a new area.
        public Guid Area { get; } = Guid.NewGuid();
        public void Dispose() => Layer.Dispose();
    }

    private readonly Dictionary<(Guid Node, string Label), Source> sources = [];
    // The area the formatting commands act on: the last one of the selected item that had focus.
    private string writing = "Text";
    // Set while the conversion of schema 1 text is shown for a decision.
    private Guid converting;

    private bool Formatting_ => Tools.Active(DesktopModules.Markdown);

    private bool MarkdownSelected => shown is { ReadOnly: false }
        && Selected?.Activity is { ModuleId: Templates.TextModule, SchemaVersion: MarkdownTextData.Schema }
        && sources.ContainsKey((selected, "Text"));

    private void ForgetSources()
    {
        foreach (var source in sources.Values) source.Dispose();
        sources.Clear();
        (writing, converting) = ("Text", default);
    }

    // The same controller for as long as the field holds what was typed into it, so that the caret, the
    // selection and the area's own undo outlive a change of pane or item.
    private Source SourceOf(Guid node, string label, string value)
    {
        if (sources.TryGetValue((node, label), out var source))
        {
            if (source.Controller.Document.GetText().ReplaceLineEndings("\n") == value.ReplaceLineEndings("\n"))
                return source;
            source.Dispose();
        }
        var controller = new TextEditorController(value);
        return sources[(node, label)] = new(controller, new TextPresentationLayer(controller.Document));
    }

    private Blob MarkdownArea(CourseNode node, string label, string value, Func<string, Fields> with,
        ElementHandle? handle, bool main)
    {
        var source = SourceOf(node.Id, label, value);
        Highlight(source, value);
        return new TextArea(value, text =>
            {
                writing = label;
                Type(with(text));
                Highlight(source, text);
                if (MessagesChanged(node.Id, label, text)) Rebuild();
            }, label)
        {
            Key = $"{label}-{node.Id}-{source.Area}", Label = $"{label} (Markdown)",
            AccessibilityName = label, Handle = handle, Controller = source.Controller, Layers = [source.Layer],
            MinimumRows = main ? 10 : 3, Style = main ? new Style { FlexGrow = 1 } : null!,
            EditorStyle = main ? new Style { FlexGrow = 1 } : null!
        };
    }

    private readonly Dictionary<(Guid, string), string> messages = [];

    private static string MessagesOf(string text) => string.Join("\n",
        EnlightMarkdown.Parse(text).Diagnostics.Take(5).Select(d => $"Line {d.Line}: {d.Message}"));

    private bool MessagesChanged(Guid node, string label, string text) =>
        messages.GetValueOrDefault((node, label), "") != MessagesOf(text);

    private Blob[] Messages(Guid node, string label, string text)
    {
        var found = messages[(node, label)] = MessagesOf(text);
        return found.Length == 0 ? [] : [new Banner(found, Tone.Warning)];
    }

    private static void Highlight(Source source, string text)
    {
        if (source.Styled == text) return;
        source.Styled = text;
        var length = source.Controller.Document.Length;
        var styles = new List<TextStyleRange>();
        void Mark(Regex pattern, Style style, string name)
        {
            foreach (Match match in pattern.Matches(source.Controller.Document.GetText()))
                if (match.Index + match.Length <= length)
                    styles.Add(new TextStyleRange($"{name}-{match.Index}", match.Index, match.Length, style));
        }
        Mark(HeadingLine(), new Style { Color = Blue, FontWeight = 700 }, "heading");
        Mark(Lead(), new Style { Color = Slate }, "lead");
        Mark(CodeSpan(), new Style { Color = Slate, FontFamily = "Consolas" }, "code");
        Mark(LinkMark(), new Style { Color = Blue }, "link");
        Mark(Strong(), new Style { FontWeight = 700 }, "strong");
        source.Layer.ReplaceStyles(styles);
    }

    [GeneratedRegex(@"^#{1,6}[ \t].*$", RegexOptions.Multiline)]
    private static partial Regex HeadingLine();
    [GeneratedRegex(@"^[ \t]*(?:>[ \t]?)+|^[ \t]*(?:[-*+]|\d{1,9}[.)])(?=[ \t])", RegexOptions.Multiline)]
    private static partial Regex Lead();
    [GeneratedRegex(@"`[^`\n]+`")]
    private static partial Regex CodeSpan();
    [GeneratedRegex(@"\[[^\]\n]*\]\([^)\n]*\)")]
    private static partial Regex LinkMark();
    [GeneratedRegex(@"\*\*[^*\n]+\*\*")]
    private static partial Regex Strong();

    /// <summary>Writes or takes away marks around the selection, as one undo step of its own.</summary>
    internal void Format(FormatKind kind)
    {
        if (shown is not { ReadOnly: false } desk || !MarkdownSelected || !Apply()) return;
        var label = sources.ContainsKey((selected, writing)) ? writing : "Text";
        var source = sources[(selected, label)];
        var document = source.Controller.Document;
        var selectionNow = source.Controller.Selection;
        var (from, to) = (Math.Min(selectionNow.Anchor.Offset, selectionNow.Active.Offset),
            Math.Max(selectionNow.Anchor.Offset, selectionNow.Active.Offset));
        var edit = Formatting.Edit(document.GetText(), from, to - from, kind);
        document.ApplyTransaction([new TextChange(new TextRange(edit.Start, edit.Length), edit.Inserted)]);
        source.Controller.Selection = new(new TextPosition(edit.SelectionStart, default),
            new TextPosition(edit.SelectionStart + edit.SelectionLength, default));
        var text = document.GetText();
        Type(label == "Text" ? fields with { Text = text } : fields with { Detail = text });
        typedAt = 0;
        desk.Flush();
        Follow();
        Rebuild();
        if (label == "Text") FocusWhenShown(primaryBox);
    }

    // What the text can name by identity: a picture kept with the course, or an activity of this lesson.
    private Blob ReferenceBar(CourseNode node)
    {
        var lesson = shown!.PageOf(node.Id);
        var others = shown.Course.Nodes.Where(n => n.Activity is not null && n.Id != node.Id
            && shown.PageOf(n.Id) == lesson).ToArray();
        var row = new List<Blob> { new ActionButton("Add picture to text", AddPictureToText, ButtonVariant.Outline) };
        if (others.Length > 0)
            row.Add(new MenuButton("Refer to an activity",
                [.. others.Select(n => new Goo.Widgets.MenuItem($"refer-{n.Id}", n.Title,
                    () => WriteBlock(MarkdownReferences.Directive(n.Id)), ""))],
                null, ButtonVariant.Outline));
        return new Row([.. row]) { Gap = 8, FlexWrap = FlexWrap.Wrap, FlexShrink = 0 };
    }

    private void AddPictureToText()
    {
        if (!MarkdownSelected)
        {
            launcher.Say("Select a text component first.");
            return;
        }
        Choose("Choose a picture", "png;jpg;jpeg;webp", path => Act(desk =>
        {
            var stored = desk.Import(path);
            if (stored.Node is not { } asset) return stored;
            var name = Path.GetFileNameWithoutExtension(path).Replace('[', ' ').Replace(']', ' ');
            WriteBlock($"![{name}]({MarkdownReferences.AssetScheme}{asset:D})");
            return new(selected, null);
        }));
    }

    /// <summary>Writes a paragraph of its own where the caret is, as one undo step.</summary>
    internal void WriteBlock(string block)
    {
        if (shown is not { ReadOnly: false } desk || !MarkdownSelected || !Apply()) return;
        var label = sources.ContainsKey((selected, writing)) ? writing : "Text";
        var source = sources[(selected, label)];
        var document = source.Controller.Document;
        var at = source.Controller.Selection.Active.Offset;
        var all = document.GetText();
        // On the lines after the one the caret is in, with a blank line on each side.
        var end = all.IndexOf('\n', Math.Clamp(at, 0, all.Length));
        if (end < 0) end = all.Length;
        var written = (end == 0 ? "" : "\n\n") + block + (end < all.Length ? "\n" : "");
        document.ApplyTransaction([new TextChange(new TextRange(end, 0), written)]);
        var caret = new TextPosition(end + written.Length, default);
        source.Controller.Selection = new(caret, caret);
        var text = document.GetText();
        Type(label == "Text" ? fields with { Text = text } : fields with { Detail = text });
        typedAt = 0;
        desk.Flush();
        Follow();
        Rebuild();
    }

    private static readonly (string Id, string Name, string Shortcut, FormatKind Kind, Icon Icon)[] FormatCommands =
    [
        ("heading", "Heading", "", FormatKind.Heading2, Icon.TitleText),
        ("bold", "Bold", "Ctrl+B", FormatKind.Bold, Icon.Bold),
        ("italic", "Italic", "Ctrl+I", FormatKind.Italic, Icon.Italic),
        ("strike", "Strikethrough", "", FormatKind.Strike, Icon.Strike),
        ("link", "Link", "Ctrl+Shift+K", FormatKind.Link, Icon.Link),
        ("bullets", "Bulleted list", "", FormatKind.Bullets, Icon.Bullets),
        ("numbers", "Numbered list", "", FormatKind.Numbers, Icon.Numbers),
        ("quote", "Quote", "", FormatKind.Quote, Icon.Quote),
        ("code", "Code", "", FormatKind.Code, Icon.Code),
        ("table", "Table", "", FormatKind.Table, Icon.Table),
        ("callout", "Callout", "", FormatKind.Callout, Icon.Callout),
    ];

    // Icons alone, so each says its name on hover and to assistive technology.
    private Blob FormatBar() => new Row([.. FormatCommands.Select(c =>
    {
        var name = c.Shortcut.Length > 0 ? $"{c.Name} ({c.Shortcut})" : c.Name;
        return (Blob)new Column(new Tooltip(name, new IconButton(Draw(c.Icon, Ink, 18), name, () => Format(c.Kind))))
            { Key = c.Id, FlexShrink = 0 };
    })])
        { Gap = 2, FlexWrap = FlexWrap.Wrap, FlexShrink = 0 };

    // The text fields of a text component, in whichever form its schema keeps them.
    private void TextFields(List<Blob> column, List<Blob> properties, CourseNode node)
    {
        var markdown = node.Activity!.SchemaVersion == MarkdownTextData.Schema;
        column.Add(new Row(Space(), new ActionButton("Formatting help", () => OpenHelp("text"), ButtonVariant.Ghost)
            { Leading = Draw(Icon.Help) }) { FlexShrink = 0 });
        properties.Add(new TextField(fields.Summary, text => Type(fields with { Summary = text }), "Disclosure heading")
            { Key = $"Disclosure heading-{node.Id}", Label = "Disclosure heading",
                AccessibilityName = "Disclosure heading", OnSubmit = _ => Submit() });
        if (markdown)
        {
            if (Formatting_) column.Add(FormatBar());
            if (Tools.Active(DesktopModules.References)) column.Add(ReferenceBar(node));
            column.Add(MarkdownArea(node, "Text", fields.Text, text => fields with { Text = text }, primaryBox, true));
            column.AddRange(Messages(node.Id, "Text", fields.Text));
            properties.Add(MarkdownArea(node, "Disclosure text", fields.Detail,
                text => fields with { Detail = text }, null, false));
            properties.AddRange(Messages(node.Id, "Disclosure text", fields.Detail));
            return;
        }
        column.Add(new TextArea(fields.Text, text => Type(fields with { Text = text }), "Text")
        {
            Key = $"Text-{node.Id}", Label = "Text", AccessibilityName = "Text", Handle = primaryBox,
            MinimumRows = 10, Style = new Style { FlexGrow = 1 }, EditorStyle = new Style { FlexGrow = 1 }
        });
        properties.Add(new TextArea(fields.Detail, text => Type(fields with { Detail = text }), "Disclosure text")
            { Key = $"Disclosure text-{node.Id}", Label = "Disclosure text", AccessibilityName = "Disclosure text" });
        if (converting != node.Id)
        {
            column.Add(new ActionButton("Convert to Markdown…", () => { if (Apply()) { converting = node.Id; Rebuild(); } },
                ButtonVariant.Outline));
            return;
        }
        column.Add(Heading("Converted text", 15));
        column.Add(Hint("The learner sees the same words and lists. Signs that Markdown would read are escaped. "
            + "Undo takes the conversion back."));
        column.Add(new Text(MarkdownConversion.FromPlain(fields.Text)) { FontFamily = "Consolas" });
        if (fields.Detail.Length > 0)
        {
            column.Add(Heading("Converted disclosure text", 15));
            column.Add(new Text(MarkdownConversion.FromPlain(fields.Detail)) { FontFamily = "Consolas" });
        }
        column.Add(Buttons("convert",
            new ActionButton("Convert", () => { converting = default; KeepVersion("Before converting to Markdown");
                    Act(d => d.ConvertToMarkdown(node.Id)); },
                ButtonVariant.Primary),
            new ActionButton("Keep old formatting", () => { converting = default; Rebuild(); }, ButtonVariant.Outline)));
    }
}
