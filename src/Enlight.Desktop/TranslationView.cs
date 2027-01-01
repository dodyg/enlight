using Enlight.Application;
using Enlight.Contracts;
using Enlight.Storage;
using Goo;
using Goo.Widgets;

// The original beside its translation, and the exchange with a translator as XLIFF (Y06).
internal sealed partial class Workspace
{
    private string translateFrom = "", translateTo = "fr-FR", translationReport = "";
    private TranslationSession? translating;

    private sealed class TranslationSession(Desk desk)
    {
        public Desk Desk { get; } = desk;
        public ReadOnlyCourse? Original;
        public string Problem = "";
        public Guid Lesson;
        public bool Open;
        // What the filter found when it was chosen. A text stays on view while it is being translated.
        public HashSet<string>? Kept;
        // What was typed, and which of it is not written yet.
        public readonly Dictionary<string, string> Typed = [];
        public readonly HashSet<string> Pending = [];
        public Dictionary<string, string> Refused = [];
        public long TypedAt;
        public bool Warned;
    }

    private void ShowTranslation()
    {
        if (!Tools.Active(DesktopModules.Translation) || shown is not { } desk || !Apply()) return;
        (translationReport, translateFrom) = ("", desk.Theme.Language is { Length: > 0 } own ? own : language);
        // Opening the page closes the one before, which writes what was typed there.
        OpenTool(new("Translation", TranslationPage, () =>
        {
            if (translating is not { } session) return;
            if (shown == session.Desk && WriteTranslations().Length > 0) launcher.Say(Unwritten(session));
            translating = null;
        }));
        if (tool is null) return;
        translating = new(desk);
        if (desk.Translation() is { } link) (translateFrom, translateTo) = (link.From, link.To);
        ReadOriginal();
        Rebuild();
    }

    private LearnerModule[] TranslatedModules(Desk desk)
    {
        try { return launcher.Modules.EditorModules(desk); }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException) { return []; }
    }

    private void ReadOriginal()
    {
        if (translating is not { } session) return;
        (session.Original, session.Problem, session.Kept) = (null, "", null);
        if (session.Desk.Translation() is not { } link) return;
        try
        {
            var found = Project.ReadOnly(link.Folder);
            if (found.Committed.Header.Id == link.Original) session.Original = found;
            else session.Problem = $"{link.Folder} holds another course. Choose the original again.";
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException
            or Microsoft.Data.Sqlite.SqliteException or System.Text.Json.JsonException)
        {
            session.Problem = $"The original could not be read at {link.Folder}. Choose it again if it was moved.";
        }
    }

    private TranslationRow[] TranslationRows(TranslationSession session) =>
        session is { Original: { } original } && session.Desk.Translation() is { } link
            ? Translations.Rows(original.Committed, session.Desk.Course, link.Basis, TranslatedModules(session.Desk)) : [];

    // Typing is written after a pause, as it is in the editor.
    private void SettleTranslation()
    {
        if (translating is not { TypedAt: > 0 } session || Environment.TickCount64 - session.TypedAt < TypingPause) return;
        WriteTranslations();
        Rebuild();
    }

    // Gives the labels of what could not be written.
    private string[] WriteTranslations()
    {
        if (translating is not { } session) return [];
        session.TypedAt = 0;
        if (session.Pending.Count == 0) return [];
        // An emptied field is a translation not written yet, and leaves the text that was there.
        session.Pending.RemoveWhere(key => string.IsNullOrWhiteSpace(session.Typed[key]));
        var rows = TranslationRows(session).Where(r => session.Pending.Contains(r.Key)).ToArray();
        try
        {
            session.Refused = session.Desk.Translate([.. rows.Select(r => (r, session.Typed[r.Key]))], TranslatedModules(session.Desk));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            session.Refused = rows.ToDictionary(r => r.Key, _ => $"not kept as translated: {error.Message}");
        }
        session.Pending.IntersectWith(session.Refused.Keys);
        // The editor behind this page holds the texts it had, and would write them back.
        Reload();
        return [.. rows.Where(r => session.Refused.ContainsKey(r.Key)).Select(r => r.Label)];
    }

    private static string Unwritten(TranslationSession session) =>
        $"{session.Pending.Count} translations could not be saved: {string.Join(" ", session.Refused.Values.Distinct().Take(3))}";

    /// <summary>False, once, when closing would lose a translation that could not be written.</summary>
    private bool LeaveTranslation()
    {
        if (translating is not { Warned: false } session || WriteTranslations().Length == 0) return true;
        session.Warned = true;
        launcher.Say(Unwritten(session) + " Close again to discard them.");
        return false;
    }

    private List<Blob> TranslationPage(Desk desk)
    {
        var column = new List<Blob>();
        if (translationReport.Length > 0) column.Add(new Banner(translationReport, Tone.Info));
        if (translating is not { } session) return column;
        if (session.Problem.Length > 0) column.Add(new Banner(session.Problem, Tone.Warning));
        if (session.Original is { } original) Compared(column, session, original);
        else Unlinked(column, desk);
        Exchanged(column, desk);
        return column;
    }

    private void Unlinked(List<Blob> column, Desk desk)
    {
        var rows = new List<Blob>
        {
            Heading("Translate side by side"),
            Hint("A translation is a course of its own. Start one here to get a linked copy, then translate each text beside the original. This course stays as it is."),
            Buttons("languages",
                new Column(new TextField(translateFrom, v => translateFrom = v.Trim(), "en-US")
                    { Label = "This course is in", AccessibilityName = "This course is in", MaxLength = 20 }) { FlexGrow = 1, FlexBasis = 160 },
                new Column(new TextField(translateTo, v => translateTo = v.Trim(), "fr-FR")
                    { Label = "Translate to", AccessibilityName = "Translate to", MaxLength = 20 }) { FlexGrow = 1, FlexBasis = 160 }),
            Buttons("start-translation", new ActionButton("Start a translation…", () => Run(() => StartTranslation(desk)), ButtonVariant.Primary)),
        };
        if (!desk.ReadOnly)
        {
            rows.Add(Hint("Is this course already a translated copy? Choose the course it was copied from."));
            rows.Add(Buttons("link-translation", new ActionButton("Choose the original…", () => Run(() => LinkOriginal(desk)), ButtonVariant.Outline)));
        }
        column.Add(Panel(rows));
    }

    private async Task StartTranslation(Desk desk)
    {
        if (!CourseLanguage.IsCode(translateTo)) { launcher.Say("Write the language to translate to as a code, such as fr-FR."); return; }
        if (await launcher.ChooseSaveAsync("Save the translation as", $"{desk.Name} {translateTo}.enlight") is not { } chosen) return;
        var folder = chosen.EndsWith(".enlight", StringComparison.OrdinalIgnoreCase) ? chosen : chosen + ".enlight";
        desk.StartTranslation(folder, translateFrom, translateTo, TranslatedModules(desk));
        launcher.Open(folder);
        ShowTranslation();
    }

    private async Task LinkOriginal(Desk desk)
    {
        if (await launcher.ChooseFolderAsync("Choose the original course") is not { } folder) return;
        WriteTranslations();
        var problem = File.Exists(Path.Combine(folder, "project.sqlite"))
            ? desk.LinkTranslation(Project.ReadOnly(folder), translateFrom, translateTo, TranslatedModules(desk))
            : "That folder is not an Enlight course.";
        launcher.Say(problem ?? "");
        if (problem is null) ReadOriginal();
    }

    private void Compared(List<Blob> column, TranslationSession session, ReadOnlyCourse original)
    {
        var desk = session.Desk;
        var link = desk.Translation()!;
        var rows = TranslationRows(session);
        int Count(TranslationState state) => rows.Count(r => r.State == state);
        static bool Needs(TranslationRow row) => row.State != TranslationState.Translated || row.Lost.Length > 0;
        var lessons = rows.GroupBy(r => r.Lesson).ToArray();
        if (lessons.All(l => l.Key != session.Lesson)) session.Lesson = lessons.FirstOrDefault()?.Key ?? default;
        // Leaving a view writes what was typed in it.
        void Look(Action change)
        {
            WriteTranslations();
            change();
            session.Kept = session.Open ? [.. TranslationRows(session).Where(Needs).Select(r => r.Key)] : null;
            Rebuild();
        }

        var head = new List<Blob>
        {
            Heading($"{link.From} to {link.To}"),
            Hint($"Original: {original.Folder}"),
            new Text($"{Count(TranslationState.Translated)} of {rows.Length} translated · {Count(TranslationState.Missing)} missing · "
                + $"{Count(TranslationState.Outdated)} outdated · {Count(TranslationState.Absent)} not in the translation") { FontSize = 14, Color = Ink },
            Hint("Translations are saved as you type. The original is only read."),
            Buttons("original",
                new ActionButton("Read the original again", () => Look(() =>
                {
                    ReadOriginal();
                    session.Typed.Clear();
                    session.Pending.Clear();
                }), ButtonVariant.Outline),
                new ActionButton("Choose the original…", () => Run(() => LinkOriginal(desk)), ButtonVariant.Ghost)),
            Choice("texts", session.Open ? "open" : "all", value => Look(() => session.Open = value == "open"),
                ("all", "All texts"), ("open", "Needs work")),
            new Text("Lesson") { FontSize = 13 },
            Choice("lesson", session.Lesson.ToString(), value => Look(() => session.Lesson = Guid.Parse(value)),
                [.. lessons.Select((l, i) => (l.Key.ToString(), $"{i + 1}. {l.First().Original}"
                    + (l.Count(Needs) is > 0 and var left ? $" ({left})" : "")))]),
        };
        column.Add(Panel(head));

        var visible = rows.Where(r => r.Lesson == session.Lesson && (session.Kept is null || session.Kept.Contains(r.Key))).ToArray();
        if (visible.Length == 0) { column.Add(new Banner("Nothing in this lesson needs work.", Tone.Info)); return; }
        var list = new List<Blob>
        {
            Sides("sides", Heading($"Original · {link.From}", 15), Heading($"Translation · {link.To}", 15)),
        };
        foreach (var row in visible) list.Add(Compared(session, row));
        column.Add(Panel(list));
    }

    private static Blob Sides(string key, Blob left, Blob right) => new Row(
        new Column(left) { FlexGrow = 1, FlexBasis = 300, MinWidth = 0 },
        new Column(right) { FlexGrow = 1, FlexBasis = 300, MinWidth = 0 })
        { Key = key, Gap = 20, FlexWrap = FlexWrap.Wrap, FlexShrink = 0 };

    private Blob Compared(TranslationSession session, TranslationRow row)
    {
        var desk = session.Desk;
        var (mark, ground, ink) = row.State switch
        {
            TranslationState.Missing => ("Missing", Color.Rgb(253, 232, 226), Color.Rgb(138, 42, 16)),
            TranslationState.Outdated => ("Outdated", Color.Rgb(255, 241, 200), Color.Rgb(102, 68, 0)),
            TranslationState.Absent => ("Not in the translation", Color.Rgb(232, 236, 243), Ink),
            _ => ("Translated", Color.Rgb(224, 244, 231), Color.Rgb(18, 84, 46)),
        };
        var left = new List<Blob>
        {
            new Text(row.Label) { FontSize = 13, Color = Slate },
            new Text(row.Original) { FontSize = 14, Color = Ink, Selectable = true },
        };
        if (row.Was is { } was)
        {
            left.Add(new Text("Translated from:") { FontSize = 13, Color = Slate });
            left.Add(new Text(was) { FontSize = 13, Color = Slate, Selectable = true });
        }
        var right = new List<Blob>
        {
            new Row(new Column(new Text(mark) { FontSize = 12, FontWeight = 600, Color = ink })
                { BackgroundColor = ground, BorderRadius = 5, Padding = new Edges(3, 8) }) { FlexShrink = 0 },
        };
        if (row.Translation is not { } translation)
            right.Add(Hint("The original has this and the translation does not. Add it to the translation in the editor."));
        else if (desk.ReadOnly) right.Add(new Text(translation) { FontSize = 14, Color = Ink, Selectable = true });
        else
        {
            // Answers keep a form of their own, so they start from the original's lines.
            var value = session.Typed.GetValueOrDefault(row.Key)
                ?? (row.State == TranslationState.Missing && row.Field != "source" ? "" : translation);
            right.Add(new TextArea(value, text =>
            {
                session.Typed[row.Key] = text;
                session.Pending.Add(row.Key);
                (session.TypedAt, session.Warned) = (Environment.TickCount64, false);
            }, "Write the translation") { Key = row.Key, MinimumRows = row.Original.Length > 70 || row.Original.Contains('\n') ? 3 : 1, AccessibilityName = $"Translation of {row.Label}: {Short(row.Original)}" });
            if (session.Refused.GetValueOrDefault(row.Key) is { } why) right.Add(new Banner($"Not saved: {why}", Tone.Warning));
            if (row.Lost.Length > 0)
                right.Add(new Banner($"Missing from the translation: {string.Join(", ", row.Lost.Take(3).Select(Short))}", Tone.Warning));
            if (row.State is TranslationState.Missing or TranslationState.Outdated)
            {
                var same = row.State == TranslationState.Missing;
                var label = same ? "Same in both languages" : "Still correct";
                right.Add(Buttons($"done-{row.Key}", new ActionButton(label, () => Do(() =>
                {
                    WriteTranslations();
                    // What was typed meanwhile decides for itself.
                    if (TranslationRows(session).FirstOrDefault(r => r.Key == row.Key) is not { } now || now.State != row.State) return;
                    if (same && desk.Translate([(now, now.Original)], TranslatedModules(desk)).Values.FirstOrDefault() is { } refused)
                    {
                        launcher.Say($"Not saved: {refused}");
                        return;
                    }
                    desk.Reviewed([now], same);
                    session.Typed.Remove(row.Key);
                    Reload();
                }), ButtonVariant.Ghost) { AccessibilityName = $"{label}, {row.Label}: {Short(row.Original)}" }));
            }
        }
        return new Column(new Column { Height = 1, BackgroundColor = LineColor, FlexShrink = 0 },
            Sides($"sides-{row.Key}", new Column([.. left]) { Gap = 6 }, new Column([.. right]) { Gap = 8 }))
            { Key = $"row-{row.Key}", Gap = 14, FlexShrink = 0 };
    }

    private static string Short(string text) => text.ReplaceLineEndings(" ") is var line && line.Length > 60 ? line[..60] + "…" : line;

    private void Exchanged(List<Blob> column, Desk desk)
    {
        var rows = new List<Blob>
        {
            Heading("Send to a translator"),
            Hint("This course's texts go out as an XLIFF 1.2 file and come back by their place in the course. Work in the translated copy, so that the original is kept."),
            Buttons("xliff",
                new ActionButton("Export XLIFF…", () => Run(async () =>
                {
                    if (await launcher.ChooseSaveAsync("Save the texts", $"{desk.Name} {translateTo}.xlf") is not { } path) return;
                    WriteTranslations();
                    var (document, count) = Xliff.Export(desk.Course, translateFrom, translateTo);
                    File.WriteAllText(path, document);
                    translationReport = $"{count} texts written to {Path.GetFileName(path)}.";
                }), ButtonVariant.Outline),
                new ActionButton("Import a translation…", () => Run(async () =>
                {
                    if (desk.ReadOnly || await launcher.ChooseFileAsync("Choose the translation", "XLIFF", "xlf") is not { } path) return;
                    WriteTranslations();
                    var (applied, problems) = desk.ImportTranslation(await File.ReadAllTextAsync(path));
                    translationReport = $"{applied} texts translated. {string.Join(" ", problems.Take(8))}";
                    translating?.Typed.Clear();
                    translating?.Pending.Clear();
                    Reload();
                }), ButtonVariant.Outline)),
            Hint("Pictures, sound and video are not translated. Replace them in the copy."),
        };
        column.Add(Panel(rows));
    }
}
