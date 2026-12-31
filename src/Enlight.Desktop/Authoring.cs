using Enlight.Contracts;
using Goo;
using Goo.Widgets;

/// <summary>
/// The course outline, contextual editor and live learner preview.
/// </summary>
internal sealed partial class Workspace
{
    private sealed record Dragged(Guid Node);

    private readonly ElementHandle canvas = new();
    private readonly Dictionary<Guid, ElementHandle> rows = [];
    private readonly HashSet<Guid> expanded = [];
    private Guid selected;
    private Fields fields = new("");
    private string? fieldError;
    private bool palette;
    private bool reviewOrder;
    // When the author last typed. After a pause the draft is committed and the preview shows it.
    private long typedAt;
    private const int TypingPause = 800;
    private bool propertiesOpen, rulesOpen;
    private Guid menuFor;
    private readonly ElementHandle primaryBox = new();
    private readonly ElementHandle descriptionBox = new(), transcriptBox = new(), captionButton = new();
    private double editorWidth = 1280;

    private readonly ElementHandle editor = new();

    private void Resize()
    {
        if (!editor.IsMounted) return;
        var width = editor.BorderBox.Width;
        if (Math.Abs(editorWidth - width) < 1) return;
        editorWidth = width;
        if (shown != null) Rebuild();
    }
    private long shownRevision;

    private CourseNode? Selected => shown?.Find(selected);
    private string draft => fields.Title;

    // The lesson the selection is on.
    private int selection => shown is { } desk && desk.PageOf(selected) is { } page
        ? Array.FindIndex(desk.Pages, p => p.Id == page) : 0;
    private ElementHandle[] topics => [.. (shown?.Pages ?? []).Select(page => Handle(page.Id))];

    private ElementHandle Handle(Guid node) => rows.TryGetValue(node, out var handle) ? handle : rows[node] = new();

    private void FocusSelected()
    {
        if (shown is not null) FocusWhenShown(Handle(selected));
    }

    // A pane that was just shown cannot take focus until it has been laid out.
    private ElementHandle? wanted;
    private long wantedUntil;

    private void FocusWhenShown(ElementHandle handle)
    {
        (wanted, wantedUntil) = (handle, Environment.TickCount64 + 500);
        if (handle.IsMounted && handle.BorderBox.Width <= 0) return;
        handle.Focus();
    }

    private void GiveFocus()
    {
        if (wanted is not { } handle) return;
        if (Environment.TickCount64 > wantedUntil || handle.IsFocused) wanted = null;
        else if (handle.IsMounted && handle.BorderBox.Width > 0) handle.Focus();
    }

    private void Forget()
    {
        rows.Clear();
        expanded.Clear();
        ForgetSources();
        (palette, drawer, menuFor, typedAt) = (false, false, default, 0);
        selected = shown?.Pages.FirstOrDefault()?.Id ?? default;
        Reload();
    }

    // Reads the fields again, dropping whatever was typed into them.
    private void Reload()
    {
        if (Selected is null) selected = shown?.Pages.FirstOrDefault()?.Id ?? default;
        fields = Selected is { } node ? Desk.FieldsOf(node, ModuleOf(node)) : new("");
        fieldError = null;
    }

    // The installed module of the node's activity, when this device may run it.
    private LearnerModule? ModuleOf(CourseNode node) => shown is { } desk && node.Activity is { } a
        && !LearnerContract.IsBuiltIn(a.ModuleId)
            ? launcher.Modules.EditorModules(desk).FirstOrDefault(m =>
                m.ModuleId == a.ModuleId && m.SchemaVersion == a.SchemaVersion)
            : null;

    private void Render()
    {
        if (shown is not { } desk || desk.Pages.Length == 0 || preview.Status() < 0) return;
        shownRevision = desk.Course.Header.Revision;
        LearnerModule[] modules = [];
        var folder = "";
        try { (modules, folder) = launcher.Modules.PreviewModules(desk); }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            // Their activities are noted as not shown; the rest of the course is previewed.
        }
        foreach (var other in comparing)
            other.Show(Path.Combine(desk.Folder, "assets", "originals"), folder,
                PreviewScript.Theme(desk.Course, comparedTheme is { } look2 ? desk.Theme with { Preset = look2 } : desk.Theme) + ";"
                    + PreviewScript.Testing(true) + ";"
                    + PreviewScript.Show(desk.Course, desk.PageOf(selected) ?? desk.Pages[0].Id, modules, Path.GetFileName(folder)));
        preview.Show(Path.Combine(desk.Folder, "assets", "originals"), folder,
            PreviewScript.Theme(desk.Course, desk.Theme) + ";"
                + PreviewScript.Testing(Testing || detached) + ";"
                + PreviewScript.Show(desk.Course, desk.PageOf(selected) ?? desk.Pages[0].Id, modules,
                    Path.GetFileName(folder)));
    }

    // The recovery timer writes typing on its own, and the preview shows what has been written.
    private void Follow()
    {
        if (shown is not { } desk || desk.Course.Header.Revision == shownRevision) return;
        Render();
        Rebuild();
    }

    private void Type(Fields changed)
    {
        fields = changed;
        if (Selected is not { } node) return;
        var (composed, problem) = Desk.Compose(node, fields);
        // What cannot be written leaves the last valid draft pending; the fields keep what was typed.
        if (composed is not null)
        {
            shown!.Type(composed);
            typedAt = Environment.TickCount64;
        }
        if (fieldError is not null || problem is not null)
        {
            fieldError = problem;
            Rebuild();
        }
    }

    // Continuous typing is one undo step. A pause ends it.
    private void Settle()
    {
        if (typedAt == 0 || Environment.TickCount64 - typedAt < TypingPause) return;
        typedAt = 0;
        if (shown is not { ReadOnly: false } desk) return;
        desk.Flush();
        Follow();
        Rebuild();
    }

    private void DiscardInvalid()
    {
        shown?.Flush();
        Reload();
        Follow();
        Rebuild();
        FocusSelected();
    }

    // False keeps the selection: a field is unusable, or it could not be written and would be lost.
    private bool Apply()
    {
        if (shown is not { ReadOnly: false } desk || Selected is not { } node) return true;
        var (composed, problem) = Desk.Compose(node, fields);
        if (composed is null)
        {
            fieldError = problem;
            Rebuild();
            titleBox.Focus();
            return false;
        }
        (fieldError, typedAt) = (null, 0);
        desk.Type(composed);
        var written = desk.Flush();
        Follow();
        Rebuild();
        return written;
    }

    private void Submit()
    {
        if (Apply()) FocusSelected();
    }

    // A part clicked in the preview. Focus stays in the preview, so the author can go on using it.
    private void Pick(Guid node)
    {
        if (shown?.Find(node) is not null && node != selected) Select(node, focus: false);
    }

    private void Select(Guid node, bool focus = true)
    {
        if (shown is not { } desk || !Apply()) return;
        var lesson = desk.PageOf(selected);
        selected = node;
        foreach (var above in desk.Line(node).Skip(1)) expanded.Add(above.Id);
        Reload();
        if (desk.PageOf(node) != lesson) Render();
        Rebuild();
        if (focus) FocusSelected();
    }

    // A structural edit. Typing is written first, so undo takes back one of the two at a time.
    private void Act(Func<Desk, Edited> edit)
    {
        if (shown is not { } desk || !Apply()) return;
        var result = edit(desk);
        launcher.Say(result.Problem ?? "");
        if (result.Node is { } node) selected = node;
        Reload();
        foreach (var above in desk.Line(selected).Skip(1)) expanded.Add(above.Id);
        Render();
        Rebuild();
        FocusSelected();
    }

    private void Palette(bool open)
    {
        if (palette == open || open && !Apply()) return;
        if (open && shown is { } desk)
        {
            try { installedCommands = launcher.Modules.Commands(desk); }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                installedCommands = [];
                launcher.Say("Cannot read installed commands. Check Modules.");
            }
        }
        else installedCommands = [];
        palette = open;
        ShowPreview(open ? 0 : 1);
        Rebuild();
        if (!open) FocusSelected();
    }

    // The nodes of the outline that are open to view, each with its depth.
    private IEnumerable<(CourseNode Node, int Depth)> Visible(Desk desk, Guid parent, int depth)
    {
        foreach (var node in desk.Children(parent))
        {
            yield return (node, depth);
            if (expanded.Contains(node.Id))
                foreach (var row in Visible(desk, node.Id, depth + 1)) yield return row;
        }
    }

    private bool Navigate(Goo.KeyEvent key)
    {
        lastEditorKey = key.Key;
        if (key.IsComposing || shown is not { } desk || palette) return false;
        var typing = key.TargetEditsText;
        if (key.Modifiers.HasPrimary && typing && Formatting_ && MarkdownSelected)
        {
            FormatKind? mark = key.Key switch
            {
                Goo.Key.B => FormatKind.Bold, Goo.Key.I => FormatKind.Italic,
                Goo.Key.K when key.Modifiers.HasShift => FormatKind.Link, _ => null,
            };
            if (mark is { } kind) { Format(kind); return true; }
        }
        if (key.Modifiers.HasPrimary && key.Modifiers.HasShift && key.Key == Goo.Key.F
            && Tools.Active(DesktopModules.Search))
        {
            ShowSearch(true);
            return true;
        }
        if (key.Modifiers.HasPrimary)
        {
            // A text field keeps its own undo, so these reach the course only from outside one.
            switch (key.Key)
            {
                case Goo.Key.S: Save(); return true;
                case Goo.Key.K: Palette(true); return true;
                case Goo.Key.Z when !typing: Act(d => d.Undo()); return true;
                case Goo.Key.Y when !typing: Act(d => d.Redo()); return true;
                case Goo.Key.D when !typing: Act(d => d.Duplicate(selected)); return true;
                default: return false;
            }
        }
        switch (key.Key)
        {
            case Goo.Key.F1: OpenHelp(); return true;
            case Goo.Key.Escape when drawer: drawer = false; Rebuild(); return true;
            case Goo.Key.Escape when mode == ViewMode.Focus: ChangeMode(previousMode); return true;
            case Goo.Key.F10 when key.Modifiers.HasShift && !typing: OpenMenu(selected); return true;
            case Goo.Key.F2:
                if (mode == ViewMode.Preview) ChangeMode(ViewMode.Edit);
                if (drawer) { drawer = false; Rebuild(); }
                FocusWhenShown(titleBox);
                return true;
            case Goo.Key.F6: EnterPreview(); return true;
        }
        if (typing) return false;
        if (key.Modifiers.HasAlt)
        {
            if (key.Key is not (Goo.Key.Up or Goo.Key.Down)) return false;
            Act(d => d.Shift(selected, key.Key == Goo.Key.Up ? -1 : 1));
            return true;
        }
        var visible = Visible(desk, desk.Course.Header.Id, 0).Select(row => row.Node).ToList();
        var at = visible.FindIndex(node => node.Id == selected);
        if (at < 0) return false;
        switch (key.Key)
        {
            case Goo.Key.Up: Select(visible[Math.Max(0, at - 1)].Id); return true;
            case Goo.Key.Down: Select(visible[Math.Min(visible.Count - 1, at + 1)].Id); return true;
            case Goo.Key.Right:
                if (desk.Children(selected) is not [var first, ..]) return true;
                if (expanded.Add(selected)) Rebuild(); else Select(first.Id);
                return true;
            case Goo.Key.Left:
                if (expanded.Remove(selected)) Rebuild();
                else if (desk.Find(visible[at].ParentId) is { } parent) Select(parent.Id);
                return true;
            case Goo.Key.Delete: Act(d => d.Delete(selected)); return true;
            default: return false;
        }
    }

    private Blob Row(Desk desk, CourseNode node, int depth)
    {
        var handle = Handle(node.Id);
        var lesson = Array.FindIndex(desk.Pages, p => p.Id == node.Id);
        var open = expanded.Contains(node.Id);
        var children = desk.Children(node.Id).Length > 0;
        void Toggle()
        {
            if (open && desk.Line(selected).Any(n => n.Id == node.Id) && selected != node.Id)
            {
                Select(node.Id);
                if (selected != node.Id) return;
            }
            if (open) expanded.Remove(node.Id); else expanded.Add(node.Id);
            Rebuild();
        }
        var line = new ElementHandle();
        return new Row(
            new Row(children
                ? new Button(Toggle, Heading(open ? "▾" : "▸", 15))
                    {
                        AccessibilityName = $"{(open ? "Collapse" : "Expand")} {node.Title}",
                        Padding = 5, BorderRadius = 5, BackgroundColor = Color.Transparent,
                        HoverStyle = new Style { BackgroundColor = Mist }
                    }
                : Draw(Icon.Grip, Color.Rgb(148, 158, 178)))
            {
                Width = 22, FlexShrink = 0, AccessibilityName = $"Drag {node.Title}",
                DragSource = new(_ => new DragData(new Dragged(node.Id), DragEffect.Move), _ => { }),
            },
            new ActionButton(node.Title, () => { Select(node.Id); CloseDrawer(); },
                selected == node.Id ? ButtonVariant.Primary : ButtonVariant.Ghost)
            {
                Leading = Draw(NodeIcon(node), selected == node.Id ? White : Slate),
                Handle = handle, Pressed = selected == node.Id,
                AccessibilityName = lesson >= 0 ? $"Lesson {lesson + 1}, {node.Title}" : $"{node.Kind}, {node.Title}"
            })
        {
            Key = node.Id.ToString(), Handle = line, Gap = 4, FlexShrink = 0, AlignItems = AlignItems.Center,
            Padding = new Edges(0, 0, 0, depth * 14),
            DropTarget = desk.ReadOnly ? null : Target(node, line),
            OnPointerDown = pointer => { if (pointer.Button == PointerButton.Secondary) OpenMenu(node.Id); },
        };
    }

    // What a row is: its level in the outline, and for a component the kind of content.
    private static Icon NodeIcon(CourseNode node) => node.Kind switch
    {
        NodeKind.Group => Icon.Folder,
        NodeKind.Page => Icon.Book,
        NodeKind.Article => Icon.Article,
        NodeKind.Block => Icon.Frame,
        _ => node.Activity?.ModuleId switch
        {
            Templates.TextModule => Icon.Paragraph,
            LearnerContract.ImageModule => Icon.Picture,
            LearnerContract.HotspotsModule => Icon.Pin,
            LearnerContract.AudioModule => Icon.Speaker,
            LearnerContract.VideoModule => Icon.Film,
            LearnerContract.InteractiveVideoModule => Icon.PlayCircle,
            LearnerContract.QuizModule => Icon.Question,
            LearnerContract.MultipleResponseModule => Icon.Ticked,
            LearnerContract.AccordionModule => Icon.Rows,
            LearnerContract.TabsModule => Icon.Folder,
            LearnerContract.FlashcardsModule => Icon.Shelf,
            LearnerContract.TimelineModule => Icon.Pin,
            LearnerContract.ScenarioModule => Icon.Question,
            LearnerContract.ProcessModule => Icon.Bullets,
            LearnerContract.GlossaryModule => Icon.Article,
            var interaction when LearnerContract.IsInteraction(interaction) => Icon.Frame,
            LearnerContract.CarouselModule => Icon.Frame,
            var exercise when ExerciseTypes.Is(exercise) => Icon.Question,
            _ => Icon.Blocks,
        },
    };

    // The upper part of a row puts before it, the lower part after it and the middle into it.
    private DropTarget Target(CourseNode node, ElementHandle line) => new(
        drag => drag.Data.Value is Dragged held && held.Node != node.Id ? DragEffect.Move : DragEffect.None,
        drag =>
        {
            if (drag.Kind != DragEventKind.Drop || drag.Data.Value is not Dragged held) return;
            var height = line.BorderBox.Height;
            var into = shown?.Find(held.Node)?.Kind > node.Kind;
            var place = into && drag.Position.Y > height * 0.3 && drag.Position.Y < height * 0.7 ? global::Place.Into
                : drag.Position.Y < height / 2 ? global::Place.Before : global::Place.After;
            Act(d => d.Drop(held.Node, node.Id, place));
        });

    private Blob Outline(Desk desk)
    {
        var column = new List<Blob> { Heading(desk.Name, 20) };
        if (desk.Recovered is { } when)
        {
            column.Add(new Banner($"Recovered changes made after the last Save, up to {when.ToLocalTime():g}.", Tone.Warning));
            column.Add(Buttons("recover",
                new ActionButton("Keep changes", () => { desk.KeepRecovered(); Rebuild(); }, ButtonVariant.Outline),
                new ActionButton("Use last save", ReturnToLastSave, ButtonVariant.Outline)));
        }
        if (launcher.Message.Length > 0) column.Add(new Banner(launcher.Message, Tone.Info));
        if (launcher.Modules.SafeMode) column.Add(new Banner("Safe mode · Optional modules paused", Tone.Info));
        column.Add(new Row(Draw(Icon.Outline), Heading("Course outline", 15), Space(),
            new Tooltip("Commands (Ctrl+K)", new IconButton(Draw(Icon.Plus, Blue), "Open commands", () => Palette(true))))
            { AlignItems = AlignItems.Center, Gap = 8, FlexShrink = 0 });
        column.AddRange(Visible(desk, desk.Course.Header.Id, 0).Select(row => Row(desk, row.Node, row.Depth)));
        column.Add(Space());
        if (!desk.ReadOnly) column.Add(AddContent(desk));
        column.Add(new Checkbox(reviewOrder, value => { reviewOrder = value; Rebuild(); }, "Show reading and focus order"));
        if (reviewOrder) column.Add(Hint("R · Reading order   T · Tab candidates. Check actual order with Tab and a screen reader. Review each embedded activity separately."));
        column.Add(new ActionButton("Focus preview (F6)", EnterPreview, ButtonVariant.Ghost)
            { Leading = Draw(Icon.Eye), AccessibilityName = "Focus preview (F6)" });
        return new Column([.. column]) { Padding = 16, Gap = 10, FlexGrow = 1, OverflowY = Overflow.Scroll, BackgroundColor = Paper };
    }

    private Blob Toolbar(Desk desk)
    {
        var tools = new List<Blob>();
        if (!desk.ReadOnly)
        {
            tools.Add(new Tooltip("Undo (Ctrl+Z)", new IconButton(Draw(Icon.Undo), "Undo", () => Act(d => d.Undo()))));
            tools.Add(new Tooltip("Redo (Ctrl+Y)", new IconButton(Draw(Icon.Redo), "Redo", () => Act(d => d.Redo()))
                { Disabled = !desk.CanRedo }));
        }
        var outlineAction = OutlineVisible ? "Hide outline" : "Show outline";
        tools.Add(new Tooltip(outlineAction, new IconButton(Draw(Icon.Outline), outlineAction, ToggleOutline)));
        tools.Add(new ActionButton("Commands  Ctrl+K", () => Palette(true), ButtonVariant.Ghost) { Leading = Draw(Icon.Bullets) });
        tools.Add(Space());
        foreach (var option in Enum.GetValues<ViewMode>())
            tools.Add(new ActionButton(option.ToString(), () => ChangeMode(option),
                EffectiveMode == option ? ButtonVariant.Primary : ButtonVariant.Ghost)
                { Disabled = option == ViewMode.Split && !detached && editorWidth < SplitMinimum });
        tools.Add(new ActionButton(detached ? "Dock preview" : "Detach preview", () => Detach(!detached),
            ButtonVariant.Ghost));
        if (mode == ViewMode.Preview)
            tools.Add(new ActionButton("Back to editing", () => ChangeMode(ViewMode.Split), ButtonVariant.Outline));
        tools.Add(Space());
        tools.Add(new ActionButton("Export", () => { if (ValidDraft()) Run(launcher.ExportAsync); }, ButtonVariant.Ghost)
            { Leading = Draw(Icon.Send), Disabled = desk.ReadOnly });
        if (!desk.ReadOnly)
            tools.Add(new ActionButton("Save as…", () => { if (ValidDraft()) Run(launcher.SaveAsAsync); }, ButtonVariant.Ghost));
        tools.Add(desk.ReadOnly
            ? new ActionButton("Save a copy", () => Run(launcher.SaveAsAsync), ButtonVariant.Primary)
            : new ActionButton("Save", Save, ButtonVariant.Primary));
        return new Row([.. tools])
        {
            Gap = 8, Padding = new Edges(8, 16), FlexShrink = 0, AlignItems = AlignItems.Center,
            BorderWidth = new Edges(0, 0, 1, 0), BorderColor = LineColor, FlexWrap = FlexWrap.Wrap
        };
    }

    // The selected item decides what fills the center pane.
    // A writing area keeps its controller only while it is matched to the one before it, so what stands around
    // it has keys of its own: a message that comes or goes must not shift it.
    private static List<Blob> Keyed(List<Blob> items)
    {
        var seen = new Dictionary<Type, int>();
        foreach (var item in items)
        {
            if (item.Key is { Length: > 0 }) continue;
            var number = seen[item.GetType()] = seen.GetValueOrDefault(item.GetType()) + 1;
            item.Key = $"{item.GetType().Name}-{number}";
        }
        return items;
    }

    private Blob Inspector(Desk desk)
    {
        if (Selected is not { } node)
            return new Column(Hint("Select something in the outline.")) { Padding = 16, FlexGrow = 1 };
        var page = node.Kind == NodeKind.Page;
        var column = new List<Blob>
        {
            new Text(string.Join(" / ", desk.Line(node.Id).Reverse().Select(n => n.Title))) { FontSize = 12, Color = Slate },
            Heading(page ? "Lesson" : node.Activity?.ModuleId switch
            {
                Templates.TextModule => "Text",
                Templates.QuizModule or LearnerContract.MultipleResponseModule => "Question",
                LearnerContract.ImageModule => "Image",
                LearnerContract.AudioModule => "Audio",
                LearnerContract.VideoModule => "Video",
                LearnerContract.AccordionModule => "Accordion",
                LearnerContract.TabsModule => "Tabs",
                LearnerContract.FlashcardsModule => "Flashcards",
                LearnerContract.TimelineModule => "Timeline",
                LearnerContract.ScenarioModule => "Scenario",
                LearnerContract.ProcessModule => "Process",
                LearnerContract.GlossaryModule => "Glossary",
                var interaction when InteractionTool.For(interaction) is { } tool => tool.Title,
                LearnerContract.CarouselModule => "Carousel",
                var exercise when ExerciseTypes.Is(exercise) => ExerciseTypes.Name(exercise!),
                LearnerContract.HotspotsModule => "Image hotspots",
                LearnerContract.InteractiveVideoModule => "Interactive video",
                { } module => ModuleOf(node)?.Name ?? module,
                null => node.Kind.ToString(),
            }, 21),
        };
        var properties = new List<Blob>();
        var completion = new List<Blob>();
        if (desk.ReadOnly)
        {
            column.Add(new Text(node.Title));
        }
        else
        {
            var name = page ? "Lesson title" : "Title";
            var titleAtFault = fieldError != null && !Desk.UsableTitle(fields.Title.Trim());
            column.Add(new TextField(fields.Title, text => Type(fields with { Title = text }), "Enter a title")
            {
                Key = $"title-{node.Id}", Handle = titleBox, Label = $"{name} (F2)", AccessibilityName = name,
                MaxLength = 80, OnSubmit = _ => Submit(), Invalid = titleAtFault, Error = titleAtFault ? fieldError : null
            });
            if (fieldError is not null)
            {
                if (!titleAtFault) column.Add(new Banner(fieldError, Tone.Warning));
                column.Add(new ActionButton("Discard invalid edit", DiscardInvalid, ButtonVariant.Outline));
            }
            Blob Area(string label, string value, Func<string, Fields> with, ElementHandle? handle = null) =>
                new TextArea(value, text => Type(with(text)), label)
                    { Key = $"{label}-{node.Id}", Label = label, AccessibilityName = label, Handle = handle };
            // The primary writing area takes the height that is left.
            Blob Main(string label, string value, Func<string, Fields> with, ElementHandle handle) =>
                new TextArea(value, text => Type(with(text)), label)
                {
                    Key = $"{label}-{node.Id}", Label = label, AccessibilityName = label, Handle = handle,
                    MinimumRows = 10, Style = new Style { FlexGrow = 1 }, EditorStyle = new Style { FlexGrow = 1 }
                };
            Blob Line(string label, string value, Func<string, Fields> with) =>
                new TextField(value, text => Type(with(text)), label)
                    { Key = $"{label}-{node.Id}", Label = label, AccessibilityName = label, OnSubmit = _ => Submit() };
            switch (node.Activity?.ModuleId)
            {
                case Templates.TextModule when fields.Unreadable:
                    column.Add(new Banner("This text is written in a form this version cannot read. It is kept as "
                        + "it is.", Tone.Info));
                    break;
                case Templates.TextModule:
                    TextFields(column, properties, node);
                    break;
                case Templates.QuizModule or LearnerContract.MultipleResponseModule:
                    column.Add(new TextArea(fields.Question, text => Type(fields with { Question = text }), "Question")
                        { Key = $"Question-{node.Id}", Label = "Question", AccessibilityName = "Question", Handle = questionBox });
                    ChoiceFields(column, node);
                    column.Add(new Checkbox(node.Activity.ModuleId == LearnerContract.MultipleResponseModule,
                        value => Rule(d => d.SetMultiple(node.Id, value)), "Several answers are correct"));
                    properties.Add(Area("Hint (optional)", fields.Hint, text => fields with { Hint = text }));
                    properties.Add(Area("Feedback when correct (optional)", fields.FeedbackCorrect,
                        text => fields with { FeedbackCorrect = text }));
                    properties.Add(Area("Feedback when not correct (optional)", fields.FeedbackIncorrect,
                        text => fields with { FeedbackIncorrect = text }));
                    break;
                case var exercise when ExerciseTypes.Is(exercise):
                    ExerciseFields(column, properties, node, (label, value, with) => Area(label, value, with));
                    if (exercise == LearnerContract.PinModule) ImageFields(column, desk, node);
                    break;
                case LearnerContract.AccordionModule:
                    SectionFields(column, node);
                    break;
                case LearnerContract.TabsModule:
                    SectionFields(column, node, "Tab");
                    break;
                case LearnerContract.FlashcardsModule:
                    SectionFields(column, node, "Card", "front", "back");
                    break;
                case LearnerContract.ScenarioModule:
                    column.Add(new TextArea(fields.Question, text => Type(fields with { Question = text }), "Introduction")
                        { Key = $"Question-{node.Id}", Label = "Introduction", AccessibilityName = "Introduction", Handle = questionBox });
                    column.Add(Hint(Enlight.Application.ScenarioSources.Format));
                    column.Add(Area("Steps", fields.Text, text => fields with { Text = text }));
                    column.Add(Heading("Paths", 14));
                    foreach (var path in Enlight.Application.ScenarioSources.Paths(new(fields.Question, fields.Text))) column.Add(new Text(path) { FontSize = 13 });
                    break;
                case LearnerContract.TimelineModule:
                    column.Add(Hint("Write a date and a name as “1969 | Moon landing”. Events show in this order."));
                    SectionFields(column, node, "Event", "date and name", "description");
                    break;
                case LearnerContract.ProcessModule:
                    SectionFields(column, node, "Step", "name", "instructions");
                    break;
                case LearnerContract.GlossaryModule:
                    column.Add(Hint("Each term is marked where it first appears in a lesson’s text, and opens its definition."));
                    SectionFields(column, node, "Term", "word", "definition");
                    break;
                case var interaction when InteractionTool.For(interaction) is { } tool:
                    column.Add(Hint(tool.Instructions));
                    SectionFields(column, node, tool.Noun, tool.Heading, tool.Body, tool.Pictures);
                    break;
                case LearnerContract.CarouselModule:
                    column.Add(Hint("Learners move through the items themselves. Nothing moves on its own."));
                    SectionFields(column, node, "Item", "caption", "text", pictures: true);
                    break;
                case LearnerContract.InteractiveVideoModule:
                    VideoFields(column, properties, desk, node);
                    break;
                case LearnerContract.HotspotsModule:
                    SpotFields(column, desk, node);
                    ImageFields(column, desk, node);
                    column.Add(Area("Description (alternative text)", fields.Alt, text => fields with { Alt = text }, descriptionBox));
                    properties.Add(Line("Caption", fields.Caption, text => fields with { Caption = text }));
                    break;
                case LearnerContract.ImageModule:
                    column.Add(new Checkbox(fields.Decorative,
                        value => { Type(fields with { Decorative = value }); Rebuild(); }, "Decorative, no description"));
                    if (!fields.Decorative)
                        column.Add(Area("Description (alternative text)", fields.Alt, text => fields with { Alt = text }, descriptionBox));
                    if (Tools.Active(DesktopModules.Media)) MediaButtons(column, node);
                    ImageFields(column, desk, node);
                    properties.Add(Line("Caption", fields.Caption, text => fields with { Caption = text }));
                    break;
                case LearnerContract.AudioModule or LearnerContract.VideoModule:
                    column.Add(Main("Transcript", fields.Transcript, text => fields with { Transcript = text }, transcriptBox));
                    var captioned = node.AssetIds.Any(id => desk.FindAsset(id)?.MediaType == "text/vtt");
                    column.Add(new Text(captioned ? "Captions attached." : "No captions.") { FontSize = 13 });
                    column.Add(new ActionButton("Choose a caption file", ChooseCaptions, ButtonVariant.Outline) { Handle = captionButton });
                    if (captioned)
                        column.Add(new ActionButton("Remove captions",
                            () => Act(d => d.SetCaptions(selected, null)), ButtonVariant.Outline));
                    if (Tools.Active(DesktopModules.Media)) MediaButtons(column, node);
                    if (TimingActive)
                    {
                        if (node.Activity.ModuleId == LearnerContract.AudioModule)
                            column.Add(new ActionButton(Deck.Recording ? "Stop recording" : "Record narration again",
                                Narrate, ButtonVariant.Outline));
                        TimingFields(column, desk, node);
                    }
                    properties.Add(Line("Caption", fields.Caption, text => fields with { Caption = text }));
                    break;
                case { } when fields.Values is not null:
                    ModuleFields(column, node);
                    break;
                case { } other when !LearnerContract.IsBuiltIn(other):
                    column.Add(new Banner("Its content is kept as it is. To edit it, turn its module on and trust "
                        + "the course under Modules.", Tone.Info));
                    break;
                case null:
                    Contents(column, desk, node);
                    break;
            }
            Rules(column, properties, completion, desk, node);
        }
        if (properties.Count > 0)
            column.Add(new Disclosure("Properties", propertiesOpen, open => { propertiesOpen = open; Rebuild(); },
                new Column([.. Keyed(properties)]) { Gap = 10, Padding = new Edges(8, 0) }));
        if (completion.Count > 0)
            column.Add(new Disclosure("Completion rules", rulesOpen, open => { rulesOpen = open; Rebuild(); },
                new Column([.. completion]) { Gap = 10, Padding = new Edges(8, 0) }));
        return new Column([.. Keyed(column)]) { Padding = 16, Gap = 10, FlexGrow = 1, OverflowY = Overflow.Scroll };
    }

    // A lesson, group, article or block shows what it holds, in order.
    private void Contents(List<Blob> column, Desk desk, CourseNode node)
    {
        column.Add(Heading("Contents", 15));
        foreach (var child in desk.Children(node.Id))
            column.Add(new ActionButton($"{child.Kind} · {child.Title}", () => Select(child.Id), ButtonVariant.Outline)
                { Key = $"child-{child.Id}", AccessibilityName = $"Open {child.Kind}, {child.Title}" });
    }

    private void CloseDrawer()
    {
        if (!drawer) return;
        drawer = false;
        Rebuild();
        FocusWhenShown(titleBox);
    }

    private void OpenMenu(Guid node)
    {
        if (shown is not { ReadOnly: false }) return;
        if (node != selected) Select(node, focus: false);
        if (selected != node) return;
        menuFor = node;
        Rebuild();
    }

    private Blob ContextMenu()
    {
        (string Id, string Label, string Shortcut, Func<Desk, Edited> Edit)[] actions =
        [
            ("up", "Move up", "Alt+Up", d => d.Shift(selected, -1)),
            ("down", "Move down", "Alt+Down", d => d.Shift(selected, 1)),
            ("duplicate", "Duplicate", "Ctrl+D", d => d.Duplicate(selected)),
            ("delete", "Delete", "Del", d => d.Delete(selected)),
        ];
        return new Menu(menuFor != default, Handle(menuFor == default ? selected : menuFor),
            [.. actions.Select(a => new Goo.Widgets.MenuItem(a.Id, a.Label, () => { menuFor = default; Act(a.Edit); },
                a.Shortcut))],
            null!, open => { if (!open) { menuFor = default; Rebuild(); } })
            { AccessibilityName = "Outline actions" };
    }

    // What can be added at the selection. A selected group takes lessons and groups only.
    private (string Id, string Label, Action Run)[] Insertions(Desk desk)
    {
        var inside = desk.PageOf(selected) is not null;
        var list = new List<(string, string, Action)>();
        foreach (var kind in Enum.GetValues<Insertable>())
        {
            if (!inside && kind is not (Insertable.Page or Insertable.Group)) continue;
            var name = kind switch
            {
                Insertable.Page => "lesson", Insertable.Group => "lesson group",
                _ => kind.ToString().ToLowerInvariant(),
            };
            list.Add(($"insert-{kind}", $"Insert {name}", () => Act(d => d.Insert(kind, selected))));
        }
        if (inside)
            // Installed activities, of the modules this course locks and this device may run.
            foreach (var module in launcher.Modules.EditorModules(desk).Where(m => Desk.FirstTrigger(m) is not null))
                list.Add(($"insert-module-{module.ModuleId}", $"Insert {module.Name}",
                    () => Act(d => d.InsertModule(module, selected))));
        return [.. list];
    }

    private Blob AddContent(Desk desk)
    {
        var insertions = Insertions(desk);
        var media = Tools.Commands.Where(c => inside(c.Declaration.Id))
            .Select(c => (c.Declaration.Id, c.Declaration.Title, c.Contribution.Execute));
        bool inside(string id) => desk.PageOf(selected) is not null
            && (InteractionTool.FromCommand(id) != null || id is DesktopModules.Image or DesktopModules.Audio or DesktopModules.Video or DesktopModules.Hotspots
            or DesktopModules.InteractiveVideo
            or DesktopModules.Tabs
            or DesktopModules.Flashcards or DesktopModules.Carousel or DesktopModules.Timeline or DesktopModules.Process or DesktopModules.Glossary or DesktopModules.Scenario) || id.StartsWith(DesktopModules.Questions, StringComparison.Ordinal);
        return new MenuButton("Add content",
            [.. insertions.Select(i => (i.Id, i.Label, i.Run)).Concat(media.Select(m => (m.Id, m.Title, (Action)m.Execute)))
                .Select(i => new Goo.Widgets.MenuItem(i.Item1, i.Item2, i.Item3, ""))],
            null, ButtonVariant.Outline) { Leading = Draw(Icon.Plus, Blue) };
    }

    // Each choice has its own field and says whether it is correct. A single-answer question has one correct choice.
    private void ChoiceFields(List<Blob> column, CourseNode node)
    {
        var answers = fields.Answers ?? [];
        var single = node.Activity!.ModuleId == Templates.QuizModule;
        void Restructure(IEnumerable<Answer> next)
        {
            Type(fields with { Answers = [.. next] });
            Rebuild();
        }
        for (var i = 0; i < answers.Length; i++)
        {
            var at = i;
            var number = at + 1;
            column.Add(new TextField(answers[at].Text, text =>
                {
                    var next = fields.Answers!.ToArray();
                    next[at] = next[at] with { Text = text };
                    Type(fields with { Answers = next });
                }, "Type a choice")
                {
                    Key = $"choice-{node.Id}-{at}", Label = $"Choice {number}", AccessibilityName = $"Choice {number}",
                    OnSubmit = _ => Submit()
                });
            var actions = new List<Blob>
            {
                new Checkbox(answers[at].Correct, value => Restructure(fields.Answers!.Select((x, j) =>
                    j == at ? x with { Correct = value || single }
                    : single && value ? x with { Correct = false } : x).ToArray()), "Correct")
                    { Key = $"correct-{node.Id}-{at}", AccessibilityName = $"Choice {number} is correct" },
            };
            if (at > 0)
                actions.Add(new ActionButton("Move up", () => Restructure(
                    fields.Answers!.Select((x, j) => j == at - 1 ? fields.Answers![at] : j == at ? fields.Answers![at - 1] : x)
                        .ToArray()), ButtonVariant.Ghost) { AccessibilityName = $"Move choice {number} up" });
            if (answers.Length > 2)
                actions.Add(new ActionButton("Remove", () => Restructure(fields.Answers!.Where((_, j) => j != at).ToArray()),
                    ButtonVariant.Ghost) { AccessibilityName = $"Remove choice {number}" });
            column.Add(Buttons($"choice-actions-{at}", [.. actions]));
        }
        column.Add(new ActionButton("Add a choice", () => Restructure([.. fields.Answers ?? [], new("")]),
            ButtonVariant.Outline));
    }

    // Each section has its own heading and text. Adding, removing and reordering apply at once.
    // The parts of an accordion, tabs or flashcards, under the names that fit.
    private void SectionFields(List<Blob> column, CourseNode node, string noun = "Section", string head = "heading",
        string body = "text", bool pictures = false)
    {
        var tool = InteractionTool.For(node.Activity?.ModuleId);
        var fixedPair = tool?.Module == LearnerContract.ComparisonModule;
        var lower = noun.ToLowerInvariant();
        var sections = fields.Sections ?? [];
        void Restructure(IEnumerable<AccordionSection> next)
        {
            Type(fields with { Sections = [.. next] });
            Rebuild();
        }
        void Set(int at, AccordionSection section)
        {
            var next = (fields.Sections ?? []).ToArray();
            next[at] = section;
            Type(fields with { Sections = next });
        }
        for (var i = 0; i < sections.Length; i++)
        {
            var at = i;
            var number = at + 1;
            column.Add(new TextField(sections[at].Title,
                    text => Set(at, fields.Sections![at] with { Title = text }), head)
                {
                    Key = $"section-{node.Id}-{at}", Label = $"{noun} {number} {head}",
                    AccessibilityName = $"{noun} {number} {head}", OnSubmit = _ => Submit()
                });
            column.Add(new TextArea(sections[at].Body, text => Set(at, fields.Sections![at] with { Body = text }), body)
            {
                Key = $"body-{node.Id}-{at}", Label = $"{noun} {number} {body}", AccessibilityName = $"{noun} {number} {body}"
            });
            if (tool?.Extra is { } extra)
            {
                var part = sections[at];
                var name = $"{noun} {number} {extra}";
                if (extra == "connections")
                    column.Add(new TextArea(part.Connections ?? "", text => Set(at, fields.Sections![at] with { Connections = text }), name)
                        { Key = $"links-{node.Id}-{at}", Label = name, AccessibilityName = name });
                else
                    column.Add(new TextField((extra == "zone" ? part.Zone : part.Value) ?? "", text =>
                        Set(at, extra == "zone" ? fields.Sections![at] with { Zone = text }
                            : fields.Sections![at] with { Value = text }), name)
                        { Key = $"extra-{node.Id}-{at}", Label = name, AccessibilityName = name });
            }
            if (tool?.Module == LearnerContract.ResourcesModule)
            {
                var attached = sections[at].Attachment;
                if (attached is { } file && shown?.FindAsset(file) is { } asset)
                    column.Add(Hint($"{ResourceFiles.Extension(asset.MediaType)} · {asset.Sha256[..12]}"));
                column.Add(new ActionButton(attached == null ? "Attach document" : "Change document",
                    () => ChooseItemFile(node.Id, at, document: true), ButtonVariant.Outline)
                    { AccessibilityName = $"Document for file {number}" });
            }
            if (pictures && sections[at].Picture is not null)
                column.Add(new TextField(sections[at].Alt ?? "",
                        text => Set(at, fields.Sections![at] with { Alt = text.Length == 0 ? null : text }), "what the picture shows")
                    {
                        Key = $"alt-{node.Id}-{at}", Label = $"{noun} {number} description", AccessibilityName = $"{noun} {number} description",
                        OnSubmit = _ => Submit()
                    });
            var actions = new List<Blob>();
            if (pictures)
            {
                actions.Add(new ActionButton(sections[at].Picture is null ? "Add picture…" : "Change picture…",
                    () => ChooseItemFile(node.Id, at), ButtonVariant.Ghost) { AccessibilityName = $"Picture for {lower} {number}" });
                if (sections[at].Picture is not null)
                    actions.Add(new ActionButton("Remove picture",
                        () => { Set(at, fields.Sections![at] with { Picture = null, Alt = null }); Apply(); Rebuild(); },
                        ButtonVariant.Ghost) { AccessibilityName = $"Remove picture of {lower} {number}" });
            }
            if (at > 0)
                actions.Add(new ActionButton("Move up", () => Restructure(
                    fields.Sections!.Select((s, j) => j == at - 1 ? fields.Sections![at] : j == at ? fields.Sections![at - 1] : s)
                        .ToArray()), ButtonVariant.Ghost) { AccessibilityName = $"Move {lower} {number} up" });
            if (!fixedPair && sections.Length > 1)
                actions.Add(new ActionButton("Remove", () => Restructure(fields.Sections!.Where((_, j) => j != at).ToArray()),
                    ButtonVariant.Ghost) { AccessibilityName = $"Remove {lower} {number}" });
            if (actions.Count > 0) column.Add(Buttons($"section-actions-{at}", [.. actions]));
        }
        if (fixedPair || tool != null && sections.Length >= 30) return;
        column.Add(new ActionButton($"Add a {lower}",
            () => Restructure([.. fields.Sections ?? [], new($"New {lower}", "")]), ButtonVariant.Outline));
    }

    private void ChooseItemFile(Guid component, int at, bool document = false) => Run(async () =>
    {
        if (shown is not { } desk || !Apply()
            || await launcher.ChooseFileAsync(document ? "Choose a download" : "Choose a picture",
                document ? "Documents" : "Pictures", document ? ResourceFiles.Picker : "png;jpg;jpeg;webp") is not { } path) return;
        var stored = desk.Import(path);
        if (stored.Node is not { } asset) { launcher.Say($"Not added: {stored.Problem}"); return; }
        // The author may have moved on while the chooser was open.
        if (Selected?.Id != component || fields.Sections is not { } sections || at >= sections.Length) return;
        var next = sections.ToArray();
        next[at] = document ? next[at] with { Attachment = asset } : next[at] with { Picture = asset };
        Type(fields with { Sections = next });
        Apply();
    });

    // One field for each property the module declares, named as it names it.
    private void ModuleFields(List<Blob> column, CourseNode node)
    {
        var values = fields.Values!;
        void Set(int at, ModuleValue value)
        {
            var next = fields.Values!.ToArray();
            next[at] = value;
            Type(fields with { Values = next });
        }
        var panel = launcher.Modules.PanelFor(shown!, node.Activity!.ModuleId);
        var controls = panel?.Fields ?? [];
        var positions = controls.Select((field, position) => (field.Name, position))
            .ToDictionary(item => item.Name, item => item.position);
        var order = Enumerable.Range(0, values.Length).OrderBy(i => positions.GetValueOrDefault(values[i].Name, int.MaxValue));
        foreach (var at in order)
        {
            var value = values[at];
            var control = controls.FirstOrDefault(p => p.Name == value.Name);
            var label = control?.Label ?? value.Name;
            if (control?.Hint is { } hint) column.Add(Hint(hint));
            if (control?.Transform is { } transform)
                column.Add(new ActionButton($"Apply {transform} to {label}", () =>
                {
                    var current = fields.Values![at];
                    Set(at, current with { Text = control.Apply(current.Text) });
                    Rebuild();
                }, ButtonVariant.Outline));
            switch (value.Kind)
            {
                case "flag":
                    column.Add(new Checkbox(value.Flag, on => { Set(at, fields.Values![at] with { Flag = on }); Rebuild(); },
                        label) { Key = $"value-{node.Id}-{value.Name}" });
                    break;
                case "number":
                    column.Add(new TextField(value.Text, text => Set(at, fields.Values![at] with { Text = text }), label)
                    {
                        Key = $"value-{node.Id}-{value.Name}", Label = label, AccessibilityName = label,
                        OnSubmit = _ => Submit()
                    });
                    break;
                case "texts":
                    var items = value.Items ?? [];
                    void Restructure(IEnumerable<string> next)
                    {
                        Set(at, fields.Values![at] with { Items = [.. next] });
                        Rebuild();
                    }
                    column.Add(Heading(label, 15));
                    for (var j = 0; j < items.Length; j++)
                    {
                        var item = j;
                        var name = $"{label} {item + 1}";
                        column.Add(new TextField(items[item], text =>
                            {
                                var next = fields.Values![at].Items!.ToArray();
                                next[item] = text;
                                Set(at, fields.Values![at] with { Items = next });
                            }, name)
                            {
                                Key = $"value-{node.Id}-{value.Name}-{item}", Label = name, AccessibilityName = name,
                                OnSubmit = _ => Submit()
                            });
                        column.Add(Buttons($"value-{value.Name}-{item}", new ActionButton("Remove",
                            () => Restructure(fields.Values![at].Items!.Where((_, k) => k != item)), ButtonVariant.Ghost)
                            { AccessibilityName = $"Remove {name}" }));
                    }
                    if (items.Length < ModuleValue.MostItems)
                        column.Add(new ActionButton("Add an item",
                            () => Restructure([.. fields.Values![at].Items ?? [], ""]), ButtonVariant.Outline)
                            { AccessibilityName = $"Add to {label}", Key = $"add-{value.Name}" });
                    break;
                default:
                    column.Add(new TextArea(value.Text, text => Set(at, fields.Values![at] with { Text = text }), label)
                        { Key = $"value-{node.Id}-{value.Name}", Label = label, AccessibilityName = label });
                    break;
            }
        }
    }

    private void MediaButtons(List<Blob> column, CourseNode node)
    {
        var shows = node.AssetIds.FirstOrDefault(id =>
            shown?.FindAsset(id) is { } asset && Desk.ModuleFor(asset.MediaType) == node.Activity!.ModuleId);
        if (shows != default)
            column.Add(new ActionButton("Replace file everywhere", () => Choose("Choose the new file", MediaFiles,
                path => Act(d => d.Replace(shows, path) is { Problem: { } why } ? global::Edited.Refused(why) : new(node.Id, null))),
                ButtonVariant.Outline));
    }

    private DesktopModules Tools => launcher.Modules.Tools;
    private bool HasLibrary => Tools.Active(DesktopModules.Media) || Tools.Active(DesktopModules.Templates)
        || Tools.Active(DesktopModules.Sources) || Tools.Active(DesktopModules.Shared);
    private bool CanPublish => Tools.Editions.Length > 0;

    // Registered desktop command callbacks run on the UI thread, never in the package worker.
    private void RunTool(string command)
    {
        if (InteractionTool.FromCommand(command) is { } tool)
        {
            Act(d => d.InsertParts(selected, tool.Module, tool.Title, tool.Initial));
            return;
        }
        switch (command)
        {
            case DesktopModules.Sources: ShowLibrary(true, DesktopModules.Sources); break;
            case DesktopModules.Shared: ShowLibrary(true, DesktopModules.Shared); break;
            case DesktopModules.Media:
            case DesktopModules.Templates:
            case DesktopModules.SaveTemplate: ShowLibrary(true); break;
            case DesktopModules.Appearance or DesktopModules.Brands or DesktopModules.Certificates: ShowCourseSettings(true); break;
            case DesktopModules.Hotspots: InsertHotspotImage(); break;
            case DesktopModules.Images:
                if (shown is { } current && current.Find(selected) is { } chosen && current.Picture(chosen) is not null)
                {
                    imaging = new() { Node = selected };
                    Rebuild();
                }
                else launcher.Say("Select an image or a hotspot activity first.");
                break;
            case DesktopModules.References: AddPictureToText(); break;
            case DesktopModules.Timing: Narrate(); break;
            case DesktopModules.InteractiveVideo: InsertInteractiveVideo(); break;
            case DesktopModules.Questions + ".truefalse": Act(d => d.InsertTrueFalse(selected)); break;
            case var question when question.StartsWith(DesktopModules.Questions + ".", StringComparison.Ordinal):
                var type = question[(DesktopModules.Questions.Length + 1)..];
                if (type == LearnerContract.PinModule) InsertImageQuestion();
                else Act(d => d.InsertExercise(selected, type));
                break;
            case DesktopModules.Scenario: Act(d => d.InsertScenario(selected)); break;
            case DesktopModules.Map: ShowCourseMap(); break;
            case DesktopModules.LearnerTools or DesktopModules.Reports: ShowCourseSettings(true); break;
            case DesktopModules.Translation: ShowTranslation(); break;
            case DesktopModules.Comments: ShowExchangeReview(); break;
            case DesktopModules.Clipboard + ".copy": CopyToClipboard(); break;
            case DesktopModules.Clipboard + ".paste": ShowPaste(); break;
            case DesktopModules.Import: ShowQuestionImport(); break;
            case DesktopModules.Screen: ShowScreenRecording(); break;
            case DesktopModules.Timeline:
                Act(d => d.InsertParts(selected, LearnerContract.TimelineModule, "Timeline", new("2025 | First event", ""), new("2026 | Second event", "")));
                break;
            case DesktopModules.Process:
                Act(d => d.InsertParts(selected, LearnerContract.ProcessModule, "Process", new("First step", ""), new("Second step", "")));
                break;
            case DesktopModules.Glossary:
                Act(d => d.InsertParts(selected, LearnerContract.GlossaryModule, "Glossary", new AccordionSection("Term", "Definition")));
                break;
            case DesktopModules.Catalog:
                launcher.Catalog.Rebuild();
                OpenTool(new ToolPageSpec("Course catalog", _ => CatalogRows()));
                break;
            case DesktopModules.Carousel:
                Act(d => d.InsertParts(selected, LearnerContract.CarouselModule, "Carousel", new("First item", ""), new("Second item", "")));
                break;
            case DesktopModules.Flashcards:
                Act(d => d.InsertParts(selected, LearnerContract.FlashcardsModule, "Flashcards", new AccordionSection("Front", "Back")));
                break;
            case DesktopModules.Tabs:
                Act(d => d.InsertParts(selected, LearnerContract.TabsModule, "Tabs", new("First tab", ""), new("Second tab", "")));
                break;
            case DesktopModules.Image: InsertFile("an image", "png;jpg;jpeg;webp"); break;
            case DesktopModules.Audio: InsertFile("audio", "mp3;wav"); break;
            case DesktopModules.Video: InsertFile("a video", "mp4"); break;
            case DesktopModules.Search: ShowSearch(true); break;
            case DesktopModules.Health: ShowHealth(true); break;
            case DesktopModules.Review: ShowReview(true); break;
            case DesktopModules.Statistics: ShowStatistics(true); break;
            case DesktopModules.Compare: ShowComparison(); break;
            case DesktopModules.Assessment: ShowAssessment(); break;
            case DesktopModules.Handout + ".learner": ExportHandout(instructor: false); break;
            case DesktopModules.Handout + ".instructor": ExportHandout(instructor: true); break;
            case DesktopModules.Consistency: ShowConsistency(); break;
            case DesktopModules.Writing: ShowWriting(); break;
            case DesktopModules.Inspection: ShowPublish(true); break;
            case DesktopModules.CourseTemplates: SaveCourseTemplate(); break;
            case DesktopModules.History: ShowVersions(true); break;
            case DesktopModules.Banks: ShowBanks(true); break;
            case DesktopModules.Exchange + ".file": ImportMarkdown(folder: false); break;
            case DesktopModules.Exchange + ".folder": ImportMarkdown(folder: true); break;
            case DesktopModules.Exchange + ".export": ExportMarkdown(); break;
            default:
                if (FormatCommands.FirstOrDefault(c => command == $"{DesktopModules.Markdown}.{c.Id}") is { Id: not null } format)
                    Format(format.Kind);
                break;
        }
    }

    private PackageCommand[] installedCommands = [];

    private Blob Commands(Desk desk)
    {
        var commands = new Dictionary<string, (string Label, string Shortcut, Action Run)>
        {
            ["save"] = ("Save", "Ctrl+S", Save),
            ["help"] = ("Open help", "F1", OpenHelp),
            ["preview"] = ("Focus preview", "F6", EnterPreview),
            ["course"] = ("Course settings and checks", "", () => ShowCourseSettings(true)),
        };
        foreach (var option in Enum.GetValues<ViewMode>())
            commands[$"layout/{option}"] = ($"{option} mode", "", () => ChangeMode(option));
        commands["layout/reset"] = ("Reset layout", "", ResetLayout);
        commands["layout/outline"] = ("Toggle outline", "", ToggleOutline);
        commands["layout/detach"] = (detached ? "Dock preview" : "Detach preview", "", () => Detach(!detached));
        commands["layout/order"] = ("Toggle reading and focus order", "", () => { reviewOrder = !reviewOrder; Rebuild(); });
        foreach (var command in installedCommands)
        {
            commands[$"package/{command.ModuleId}/{command.Id}"] = (command.Label, "", () => Run(async () =>
            {
                launcher.Say($"Running {command.Label}…");
                Rebuild();
                var message = await launcher.Modules.InvokeAsync(desk, command);
                if (shown == desk) launcher.Say(message);
            }));
        }
        if (CanPublish) commands["publish"] = ("Publish a SCORM package…", "", () => ShowPublish(true));
        foreach (var command in Tools.Commands)
        {
            var id = command.Declaration.Id;
            if (id.StartsWith(DesktopModules.Markdown + ".", StringComparison.Ordinal) && !MarkdownSelected) continue;
            if (desk.ReadOnly && id is not (DesktopModules.Sources or DesktopModules.Shared or DesktopModules.Media or DesktopModules.Templates or DesktopModules.Search or DesktopModules.Health
                or DesktopModules.Review or DesktopModules.Statistics
                    or DesktopModules.Compare or DesktopModules.Consistency or DesktopModules.Map
                    or DesktopModules.Comments or DesktopModules.Translation
                    or DesktopModules.Clipboard + ".copy"
                    or DesktopModules.Handout + ".learner" or DesktopModules.Handout + ".instructor" or DesktopModules.Writing
                    or DesktopModules.CourseTemplates or DesktopModules.History or DesktopModules.Banks
                    or DesktopModules.Exchange + ".export")) continue;
            if (id == DesktopModules.SaveTemplate && Selected is not { Kind: NodeKind.Block or NodeKind.Article }) continue;
            commands[id] = (command.Declaration.Title, "", command.Contribution.Execute);
        }
        if (!desk.ReadOnly)
        {
            foreach (var insertion in Insertions(desk))
                commands[insertion.Id] = (insertion.Label, "", insertion.Run);
            commands["duplicate"] = ("Duplicate", "Ctrl+D", () => Act(d => d.Duplicate(selected)));
            commands["delete"] = ("Delete", "Del", () => Act(d => d.Delete(selected)));
            commands["up"] = ("Move up", "Alt+Up", () => Act(d => d.Shift(selected, -1)));
            commands["down"] = ("Move down", "Alt+Down", () => Act(d => d.Shift(selected, 1)));
            commands["undo"] = ("Undo", "Ctrl+Z", () => Act(d => d.Undo()));
            commands["redo"] = ("Redo", "Ctrl+Y", () => Act(d => d.Redo()));
            if (Selected is { Kind: NodeKind.Page or NodeKind.Group } item)
            {
                foreach (var group in desk.Course.Nodes.Where(n => n.Kind == NodeKind.Group && n.Id != item.ParentId
                    && desk.Line(n.Id).All(above => above.Id != item.Id)))
                    commands[$"into-{group.Id}"] =
                        ($"Move into group: {group.Title}", "", () => Act(d => d.MoveToGroup(selected, group.Id)));
                if (item.ParentId != desk.Course.Header.Id)
                    commands["top"] = ("Move out to the top level", "",
                        () => Act(d => d.MoveToGroup(selected, d.Course.Header.Id)));
            }
            if (Selected is { Kind: NodeKind.Article or NodeKind.Block or NodeKind.Component })
                foreach (var page in desk.Pages.Where(p => p.Id != desk.PageOf(selected)))
                    commands[$"to-{page.Id}"] =
                        ($"Move to lesson: {page.Title}", "", () => Act(d => d.MoveToPage(selected, page.Id)));
        }
        return new CommandPalette(palette,
            [.. commands.Select(c => new CommandItem(c.Key, c.Value.Label, c.Value.Shortcut.Length > 0 ? c.Value.Shortcut : null, null, null))],
            id =>
            {
                Palette(false);
                commands[id].Run();
            },
            // Without a height the list of results is squeezed to nothing.
            Palette) { Style = new Style { Height = 440 } };
    }

    private Blob Editor(Desk desk) => new Column(
        new Column(Header([
            .. CanPublish ? new[] { Nav(Icon.Send, "Publish", () => ShowPublish(true)) } : [],
            Nav(Icon.Sliders, "Course", () => ShowCourseSettings(true)),
            .. HasLibrary ? new[] { Nav(Icon.Shelf, "Library", () => ShowLibrary(true)) } : [],
            Nav(Icon.Blocks, "Modules", () => { if (Apply()) ShowModules(true); }),
            HelpNav(),
            Nav(Icon.Close, "Close course", Close)]))
            { Display = mode == ViewMode.Focus ? Display.None : Display.Flex, FlexShrink = 0 },
        Toolbar(desk),
        WorkspacePanes(desk),
        new Row(Hint(shownStatus = desk.Status), Hint(fieldError is null ? "" : $"Check: {fieldError}"), Space(),
            Hint(fieldError is null ? previewState : "Preview shows the last valid version"))
        {
            Gap = 16, Padding = new Edges(7, 16), FlexShrink = 0, BackgroundColor = Paper,
            BorderWidth = new Edges(1, 0, 0, 0), BorderColor = LineColor
        },
        ContextMenu(),
        Commands(desk)) { Handle = editor, FlexGrow = 1, OnKeyDown = Navigate };
}
