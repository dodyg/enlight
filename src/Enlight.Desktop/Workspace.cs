using System.Globalization;
using System.Runtime.InteropServices;
using Enlight.Contracts;
using Enlight.Reactive;
using Enlight.Storage;
using Goo;
using Goo.Widgets;

internal sealed partial class Workspace : Cell
{
    private const string Starting = "Starting local preview…";
    private readonly Launcher launcher;
    private Desk? shown;
    private int selection;
    private ElementHandle[] topics = [];
    private string previewState = Starting;
    private string shownStatus = "";
    private string draft = "";
    private string? titleError;
    private readonly ElementHandle titleBox = new();
    private int focusReturns;
    private bool busy;

    private Workspace(Launcher launcher)
    {
        this.launcher = launcher;
        launcher.Changed += Sync;
    }

    [LibraryImport("Enlight.Preview", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int OpenPreview(nint parent, string directory, int probe);
    [LibraryImport("Enlight.Preview")]
    private static partial int PreviewStatus();
    [LibraryImport("Enlight.Preview", StringMarshalling = StringMarshalling.Utf16)]
    private static partial void SelectPage(string label, string title, string text, string question, string answer);
    [LibraryImport("Enlight.Preview")]
    private static partial void ShowPreview(int visible);
    [LibraryImport("Enlight.Preview")]
    private static partial int ProbeTab();
    [LibraryImport("Enlight.Preview")]
    private static partial int ProbeAccessibility(nint window);
    [LibraryImport("user32.dll")]
    private static partial int SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [LibraryImport("Enlight.Preview")]
    private static partial int FocusPreview();
    private int previewTransfers;
    [LibraryImport("Enlight.Preview")]
    private static partial int TakeFocusReturn();
    [LibraryImport("Enlight.Preview")]
    private static partial int ProbeScale(int dpi, int expectedLeft);
    [LibraryImport("Enlight.Preview")]
    private static partial int ProbeKey(int key);
    [LibraryImport("Enlight.Preview")]
    private static partial void ClosePreview();

    private CourseNode? Page => shown is { } desk && selection < desk.Pages.Length ? desk.Pages[selection] : null;

    // Brings the window up to date after the launcher or the open course changed.
    private void Sync()
    {
        if (launcher.Desk != shown)
        {
            shown = launcher.Desk;
            selection = 0;
            topics = [.. (shown?.Pages ?? []).Select(_ => new ElementHandle())];
            draft = Page?.Title ?? "";
            titleError = null;
            (managing, asked) = (false, null);
            ShowPreview(shown is null ? 0 : 1);
            Render();
        }
        Rebuild();
    }

    private void Render()
    {
        if (shown is not { } desk || Page is not { } page || PreviewStatus() < 0) return;
        var lesson = desk.Lesson(page.Id);
        SelectPage(string.Create(CultureInfo.InvariantCulture, $"LESSON {selection + 1:00} / {desk.Pages.Length:00}"),
            page.Title, lesson.Text, lesson.Summary, lesson.Detail);
    }

    private void Choose(int index)
    {
        if (shown is null || !ApplyTitle()) return;
        selection = index;
        draft = Page?.Title ?? "";
        titleError = null;
        Render();
        Rebuild();
        if (index < topics.Length) topics[index].Focus();
    }

    // False keeps the lesson selected: the title is unusable, or it could not be written and would be lost.
    private bool ApplyTitle()
    {
        if (shown is not { ReadOnly: false } desk || Page is not { } page) return true;
        if (!Desk.UsableTitle(draft))
        {
            titleError = "Enter a lesson title.";
            Rebuild();
            titleBox.Focus();
            return false;
        }
        desk.TypeTitle(page.Id, draft);
        var written = desk.Flush();
        Rebuild();
        return written;
    }

    private void SubmitTitle() => Choose(selection);

    private void Type(string text)
    {
        draft = text;
        if (Page is { } page) shown!.TypeTitle(page.Id, text);
    }

    private void Save()
    {
        if (shown is null || !ApplyTitle()) { Rebuild(); return; }
        shown.Save();
        Rebuild();
    }

    private void ReturnToLastSave()
    {
        if (shown?.ReturnToLastSave() == true)
        {
            draft = Page?.Title ?? "";
            Render();
        }
        Rebuild();
    }

    private void Close()
    {
        if (ApplyTitle()) launcher.Close();
    }

    // One chooser at a time. A failed action says so and leaves the window open.
    private async void Run(Func<Task> action)
    {
        if (busy) return;
        busy = true;
        try { await action(); }
        catch (Exception error) { launcher.Say($"Not done: {error.Message}"); }
        finally
        {
            busy = false;
            Rebuild();
        }
    }

    private void EnterPreview()
    {
        if (FocusPreview() >= 0) previewTransfers++;
    }

    private bool Navigate(Goo.KeyEvent key)
    {
        if (key.IsComposing || shown is null) return false;
        if (key.Modifiers.HasPrimary)
        {
            if (key.Key != Goo.Key.S) return false;
            Save();
            return true;
        }
        if (titleBox.IsFocused && key.Key is Goo.Key.Down or Goo.Key.Up) return false;
        switch (key.Key)
        {
            case Goo.Key.Up: Choose(Math.Max(0, selection - 1)); return true;
            case Goo.Key.Down: Choose(Math.Min(topics.Length - 1, selection + 1)); return true;
            case Goo.Key.F2: titleBox.Focus(); return true;
            case Goo.Key.F6: EnterPreview(); return true;
            default: return false;
        }
    }

    protected override Blob Build() => managing ? ModulesPage() : shown is { } desk ? Editor(desk) : Start();

    private Blob Editor(Desk desk)
    {
        Blob Topic(CourseNode page, int index) => new ActionButton(page.Title, () => Choose(index),
            selection == index ? ButtonVariant.Primary : ButtonVariant.Outline)
        {
            Handle = topics[index], Pressed = selection == index,
            AccessibilityName = $"Lesson {index + 1}, {page.Title}"
        };
        var rows = new List<Blob>
        {
            new Text("Enlight") { FontSize = 25 },
            new Text(desk.Name) { FontSize = 17 }
        };
        if (desk.Recovered is { } when)
        {
            rows.Add(new Banner($"Recovered changes made after the last Save, up to {when.ToLocalTime():g}.", Tone.Warning));
            rows.Add(new Row(
                new ActionButton("Keep them", () => { desk.KeepRecovered(); Rebuild(); }, ButtonVariant.Outline),
                new ActionButton("Use last save", ReturnToLastSave, ButtonVariant.Outline)) { Gap = 8, FlexShrink = 0 });
        }
        if (launcher.Message.Length > 0) rows.Add(new Banner(launcher.Message, Tone.Info));
        rows.Add(new Text("COURSE OUTLINE") { FontSize = 12 });
        rows.AddRange(desk.Pages.Select(Topic));
        if (!desk.ReadOnly && Page != null)
        {
            rows.Add(new TextField(draft, Type, "Enter a title")
            {
                Key = $"title-{selection}", Handle = titleBox, Label = "Lesson title (F2)",
                AccessibilityName = "Lesson title", MaxLength = 80,
                OnSubmit = _ => SubmitTitle(), Invalid = titleError != null, Error = titleError
            });
            rows.Add(new ActionButton("Apply title", SubmitTitle, ButtonVariant.Outline));
        }
        rows.Add(new Row(
            desk.ReadOnly
                ? new ActionButton("Save a copy", () => Run(launcher.SaveAsAsync), ButtonVariant.Primary)
                : new ActionButton("Save", Save, ButtonVariant.Primary),
            new ActionButton("Save As", () => Run(launcher.SaveAsAsync), ButtonVariant.Outline)) { Gap = 8, FlexShrink = 0 });
        rows.Add(new Row(
            new ActionButton("Export", () => Run(launcher.ExportAsync), ButtonVariant.Outline),
            new ActionButton("Close course", Close, ButtonVariant.Outline)) { Gap = 8, FlexShrink = 0 });
        rows.Add(new ActionButton("Modules", () => { if (ApplyTitle()) ShowModules(true); }, ButtonVariant.Outline));
        rows.Add(new Column { FlexGrow = 1 });
        rows.Add(new Text(shownStatus = desk.Status) { FontSize = 13 });
        rows.Add(new Text(previewState) { FontSize = 12 });
        rows.Add(new ActionButton("Focus preview (F6)", EnterPreview, ButtonVariant.Outline));
        return new Row(
            new Column([.. rows]) { Padding = 16, Gap = 10, Width = 280, OverflowY = Overflow.Scroll },
            new Column { FlexGrow = 1 }
        ) { FlexGrow = 1, OnKeyDown = Navigate };
    }

    private Blob Start()
    {
        var rows = new List<Blob>
        {
            new Text("Enlight") { FontSize = 28 },
            new TextField(launcher.Name, text => launcher.Name = text, "Course name")
                { Label = "New course name", AccessibilityName = "New course name" },
            new ActionButton("Create starter course", () => Run(() => launcher.CreateAsync(Templates.Starter)),
                ButtonVariant.Primary),
            new ActionButton("Create blank course", () => Run(() => launcher.CreateAsync(Templates.Blank)),
                ButtonVariant.Outline),
            new ActionButton("Open a course folder", () => Run(launcher.OpenAsync), ButtonVariant.Outline),
            new ActionButton("Import an archive", () => Run(launcher.ImportAsync), ButtonVariant.Outline),
            new ActionButton("Modules", () => ShowModules(true), ButtonVariant.Outline)
        };
        if (launcher.Message.Length > 0) rows.Add(new Banner(launcher.Message, Tone.Info));
        if (launcher.Recent.Projects.Count > 0) rows.Add(new Text("Recent courses") { FontSize = 15 });
        rows.AddRange(launcher.Recent.Projects.Select(project => new Row(
            new ActionButton($"{project.Name} · {launcher.Recent.When(project)}", () => launcher.OpenRecent(project),
                ButtonVariant.Outline) { AccessibilityName = $"Open {project.Name} in {Path.GetDirectoryName(project.Folder)}" },
            new ActionButton("Remove", () => launcher.Forget(project), ButtonVariant.Ghost)
                { AccessibilityName = $"Take {project.Name} off this list" })
            { Key = project.Folder, Gap = 8, FlexShrink = 0 }));
        return new Column(new Column([.. rows]) { Gap = 12, Padding = 24, Width = 440, FlexShrink = 0 })
        {
            FlexGrow = 1, OverflowY = Overflow.Scroll, AlignItems = AlignItems.Center
        };
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    internal static int Run(bool probe, string? deployment = null, bool missingWorker = false)
    {
        if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "Enlight.Preview.dll")))
        {
            Console.Error.WriteLine("Run tools/Publish-Native.ps1 from the Windows developer shell to build the preview host.");
            return 2;
        }
        Goo.Application.Configure("Enlight", "0.1.0", "dev.enlight.prototype");
        var local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Enlight");
        // A probe works on its own course and device settings, never the author's.
        var scratch = probe ? deployment ?? Directory.CreateTempSubdirectory("enlight-probe-").FullName : null;
        var picker = new WindowPicker();
        using var launcher = new Launcher(scratch is null ? local : Path.Combine(scratch, "device"), picker,
            new Timers(TimeProvider.System, new GooDispatcher()), TimeProvider.System);
        var root = new Workspace(launcher);
        var window = new Window
        {
            Title = "Enlight",
            Root = root, Size = new LayoutSize(1050, 680), MinSize = new LayoutSize(720, 480),
            InitiallyVisible = false
        };
        int outcome = probe ? 1 : 0;
        var checks = probe ? new CombinedProbe(deployment != null, missingWorker) : null;
        if (probe) Console.WriteLine($"AccessKit available: {Goo.Application.IsAccessibilityAvailable}");
        window.Open();
        picker.Window = window;
        if (probe) window.UiScale = 1 / window.PixelScale;
        var profile = deployment == null ? Path.Combine(local, "Preview") : Path.Combine(deployment, "Preview");
        Directory.CreateDirectory(profile);
        int started = OpenPreview(window.NativeHandle.Handle, profile, probe ? 1 : 0);
        var course = scratch is null ? null : Path.Combine(scratch, "Warehouse induction.enlight");
        if (course != null)
        {
            Project.Create(course, Templates.Starter("Warehouse induction")).Dispose();
            launcher.Open(course);
            if (root.topics.Length > 0) root.topics[0].Focus();
        }
        if (!probe) window.Show(true);
        else
        {
            // UI Automation needs a mapped native window. Keep it offscreen and do not request activation.
            if (SetWindowPos(window.NativeHandle.Handle, 0, -24000, -24000, 0, 0, 0x15) == 0)
                throw new InvalidOperationException("Could not place the offscreen test window.");
            window.Show(false);
        }
        var deadline = Environment.TickCount64 + 30000;
        using var timer = new Timer(_ => Goo.Application.Post(() =>
        {
            if (!window.IsOpen) return;
            if (TakeFocusReturn() != 0 && root.selection < root.topics.Length)
            {
                root.focusReturns++;
                root.topics[root.selection].Focus();
            }
            // The recovery timer writes on its own, so the status can change without a key press.
            if (root.shown is { } desk && desk.Status != root.shownStatus) root.Rebuild();
            var state = started < 0 ? started : PreviewStatus();
            if (checks == null)
            {
                if (root.previewState != Starting || state == 0) return;
                root.previewState = state == 1 ? "Local preview ready" : $"Preview failed ({state:X8})";
                root.Rebuild();
                return;
            }
            if (root.previewState != Starting) return;
            if (state == 0 && Environment.TickCount64 < deadline) return;
            if (state == 1)
            {
                state = checks.Advance(window, root);
                if (state == 0 && Environment.TickCount64 < deadline) return;
            }
            if (state != 1) Console.Error.WriteLine($"Failed during {checks.Stage}");
            outcome = state == 1 ? 0 : 1;
            root.previewState = outcome == 0 ? "Local preview ready" : $"Preview failed ({state:X8})";
            Console.WriteLine(root.previewState);
            window.Close();
        }), null, 100, 200);
        window.OnClosing = () =>
        {
            if (!launcher.MayLeave()) return false;
            ClosePreview();
            return true;
        };
        Goo.Application.Run(window);
        launcher.Dispose();
        if (course != null && outcome == 0) outcome = CheckCourse(course, scratch!, deployment != null);
        if (scratch != null && deployment == null) Directory.Delete(scratch, true);
        return outcome;
    }
}
