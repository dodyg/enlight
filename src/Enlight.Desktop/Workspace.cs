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
    private string previewState = Starting;
    private string shownStatus = "";
    private readonly ElementHandle titleBox = new();
    private readonly ElementHandle questionBox = new();
    private int focusReturns;
    private int? lastFocusResult;
    private Goo.Key? lastEditorKey;
    private bool busy;

    private Workspace(Launcher launcher)
    {
        this.launcher = launcher;
        launcher.Changed += Sync;
        launcher.Modules.Tools.Requested += RunTool;
    }

    [LibraryImport("Enlight.Preview", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int OpenPreview(nint parent, string directory, string player, int probe);
    [LibraryImport("Enlight.Preview")]
    private static partial int PreviewStatus();
    [LibraryImport("Enlight.Preview", StringMarshalling = StringMarshalling.Utf16)]
    private static partial void ShowCourse(string assets, string modules, string code);
    [LibraryImport("Enlight.Preview", EntryPoint = "ShowPreview")]
    private static partial void SetPreviewVisible(int visible);
    [LibraryImport("Enlight.Preview", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int TakePick(string code, [Out] char[] id, int length);
    [LibraryImport("Enlight.Preview", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int ProbeClick(string code);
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
    private static partial int ProbeScale(int dpi);
    [LibraryImport("Enlight.Preview")]
    private static partial void SetPane(int left, int top, int width, int height);
    [LibraryImport("Enlight.Preview")]
    private static partial int ProbeKey(int key, int modifiers = 0);
    [LibraryImport("Enlight.Preview")]
    private static partial void ClosePreview();
    [LibraryImport("Enlight.Preview")]
    private static partial int DetachPreview(int detach);
    [LibraryImport("Enlight.Preview")]
    private static partial int PreviewDetached();
    [LibraryImport("Enlight.Preview")]
    private static partial int ProbeCloseDetached();

    // Brings the window up to date after the launcher or the open course changed.
    private void Sync()
    {
        if (launcher.Desk != shown)
        {
            guide = null;
            shown = launcher.Desk;
            reviewOrder = false;
            Forget();
            (managing, browsing, settling, publishing, asked) = (false, false, false, false, null);
            if (detached && shown is null) detached = DetachPreview(0) != 0;
            ShowPreview(shown is null ? 0 : 1);
            Render();
        }
        Rebuild();
    }

    private void Save()
    {
        if (shown is null || !Apply()) { Rebuild(); return; }
        shown.Save();
        Rebuild();
    }

    private void ReturnToLastSave()
    {
        if (shown?.ReturnToLastSave() == true)
        {
            Reload();
            Render();
        }
        Rebuild();
    }

    private void Close()
    {
        // Launcher owns the flush and the second-close decision after a failed write.
        if (ValidDraft()) launcher.Close();
    }

    private bool ValidDraft()
    {
        if (fieldError is null) return true;
        titleBox.Focus();
        return false;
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
        if (!detached && !PreviewVisible)
        {
            modeBeforeTransfer = mode;
            ChangeMode(editorWidth >= SplitMinimum ? ViewMode.Split : ViewMode.Preview);
            pendingPreviewFocus = true;
            return;
        }
        lastFocusResult = FocusPreview();
        if (lastFocusResult >= 0) previewTransfers++;
    }

    private readonly Theme StudioTheme = new Theme { Color = Ink, FontFamily = "Segoe UI", FontSize = 14 }
        .SetColor("accent", Blue).SetColor("on-accent", White).SetColor("border", LineColor)
        .SetColor("hover", Mist).SetColor("text", Ink);

    protected override Blob Build() => Theme.Scope(StudioTheme, Screen, null!, "studio");

    private Blob Screen() => guide is { } book ? HelpPage(book) : managing ? ModulesPage()
        : shown is { } desk ? publishing ? PublishPage(desk) : settling ? CoursePage(desk) : browsing ? LibraryPage(desk) : Editor(desk) : Start();

    private Blob Start()
    {
        var recent = new List<Blob> { Section(Icon.Shelf, "Recent courses") };
        if (launcher.Recent.Projects.Count == 0)
            recent.Add(Hint("Courses you create or open on this device will appear here."));
        foreach (var project in launcher.Recent.Projects)
        {
            var folder = Path.GetDirectoryName(project.Folder);
            recent.Add(new Row(
                new Button(() => launcher.OpenRecent(project),
                    new Row(Draw(Icon.Book, Blue, 22), new Column(Heading(project.Name, 16), Hint($"{launcher.Recent.When(project)} · {folder}"))
                        { FlexBasis = 0, FlexGrow = 1, MinWidth = 0, Gap = 3 }) { Gap = 12, AlignItems = AlignItems.Center })
                {
                    AlignItems = AlignItems.Stretch, FlexGrow = 1, MinWidth = 0, FlexBasis = 0,
                    AccessibilityName = $"Open {project.Name} in {folder}", Padding = 12,
                    BorderRadius = 8, BackgroundColor = Paper, HoverStyle = new Style { BackgroundColor = Mist }
                },
                new Tooltip("Remove from recent courses", new IconButton(Draw(Icon.Close),
                    $"Take {project.Name} off this list", () => launcher.Forget(project))))
                { Key = project.Folder, Gap = 6, FlexShrink = 0, AlignItems = AlignItems.Center });
        }
        var create = Panel(Section(Icon.NewDocument, "New course"),
            new TextField(launcher.Name, text => launcher.Name = text, "Course name")
                { Label = "Course name", AccessibilityName = "New course name" },
            Buttons("create",
                new ActionButton("Create blank course", () => Run(() => launcher.CreateAsync(Templates.Blank)),
                    ButtonVariant.Primary) { Leading = Draw(Icon.Plus, White) },
                new ActionButton("Use starter course", () => Run(() => launcher.CreateAsync(Templates.Starter)),
                    ButtonVariant.Outline) { Leading = Draw(Icon.Book) }),
            Hint("The starter includes two sample lessons and a graded question."));
        var open = Panel(Section(Icon.Folder, "Open a course"),
            Buttons("open",
                new ActionButton("Open course folder", () => Run(launcher.OpenAsync), ButtonVariant.Outline)
                    { Leading = Draw(Icon.Folder) },
                new ActionButton("Import archive", () => Run(launcher.ImportAsync), ButtonVariant.Outline)
                    { Leading = Draw(Icon.Fetch) }),
            Hint("Open an .enlight folder or restore a ZIP archive into a new folder."),
            new Checkbox(launcher.Modules.SafeMode, on =>
            {
                launcher.Modules.SafeMode = on;
                Rebuild();
            }, "Safe mode for this session"),
            Hint("If a course fails to open, try again with optional modules paused. Course settings stay unchanged."));
        var body = new List<Blob>();
        if (launcher.Message.Length > 0) body.Add(new Banner(launcher.Message, Tone.Info));
        body.Add(Pair(new Column(create, open) { Gap = 20 }, Panel(recent)));
        return Page("Courses", null, body);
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
        var layoutFile = Path.Combine(scratch ?? local, "workspace.layout");
        if (probe) root.CheckLayoutPreferences(layoutFile);
        else root.LoadLayout(layoutFile);
        var window = new Window
        {
            Title = "Enlight",
            Root = root, Size = new LayoutSize(1280, 800), MinSize = new LayoutSize(720, 480),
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
        int started = OpenPreview(window.NativeHandle.Handle, profile,
            Path.Combine(AppContext.BaseDirectory, "player"), probe ? 1 : 0);
        var course = scratch is null ? null : Path.Combine(scratch, "Warehouse induction.enlight");
        if (course != null)
        {
            Project.Create(course, Templates.Starter("Warehouse induction")).Dispose();
            launcher.Open(course);
            root.FocusSelected();
        }
        if (!probe) window.Show(true);
        else
        {
            // UI Automation needs a mapped native window. Keep it offscreen and do not request activation.
            if (SetWindowPos(window.NativeHandle.Handle, 0, -24000, -24000, 0, 0, 0x15) == 0)
                throw new InvalidOperationException("Could not place the offscreen test window.");
            window.Show(false);
        }
        var deadline = Environment.TickCount64 + 60000;
        var picked = new char[37];
        using var timer = new Timer(_ => Goo.Application.Post(() =>
        {
            if (!window.IsOpen) return;
            root.Resize();
            root.FollowDetached();
            root.Settle();
            root.GiveFocus();
            root.Place(window.PixelScale);
            if (root.pendingPreviewFocus && root.canvas.IsMounted && root.PreviewVisible)
            {
                root.pendingPreviewFocus = false;
                root.EnterPreview();
            }
            var transfer = TakeFocusReturn();
            if (transfer != 0 && root.guide is null && root.HelpFromEditor)
            {
                root.focusReturns++;
                if (transfer == 2) root.OpenHelp("preview");
                else root.ReturnFromPreview();
            }
            // The recovery timer writes on its own, so the status can change without a key press.
            if (root.shown is { } desk && desk.Status != root.shownStatus) root.Rebuild();
            root.Follow();
            // The preview cannot call the editor, so the editor asks it what was clicked.
            if (root.guide is null && checks?.ReadsPreview != true && root.shown is not null && !(root.palette || root.browsing || root.managing || root.settling || root.publishing)
                && TakePick(PreviewScript.Mark(root.Testing ? null : root.selected)
                    + (root.reviewOrder ? PreviewScript.Review : PreviewScript.Normal), picked, picked.Length) != 0
                && !root.Testing && checks is null
                && Guid.TryParse(new string(picked).TrimEnd('\0'), out var part))
                root.Pick(part);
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
            if (state != 1)
            {
                Console.Error.WriteLine($"Failed during {checks.Stage}. Last editor key {root.lastEditorKey}, " +
                    $"help open {root.guide != null}, outline focus {root.Handle(root.selected).IsFocused}, text input {window.Input.EditsText}, " +
                    $"preview focus HRESULT {root.lastFocusResult?.ToString("X8") ?? "not requested"}, " +
                    $"transfers {root.previewTransfers}, returns {root.focusReturns}.");
            }
            outcome = state == 1 ? 0 : 1;
            root.previewState = outcome == 0 ? "Local preview ready" : $"Preview failed ({state:X8})";
            Console.WriteLine(root.previewState);
            window.Close();
        }), null, 100, 200);
        window.OnClosing = () =>
        {
            if ((!probe && !root.ValidDraft()) || !launcher.MayLeave()) return false;
            if (!probe) root.SaveLayout(layoutFile);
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
