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

    private readonly IPreview preview;

    internal Workspace(Launcher launcher, IPreview preview)
    {
        this.launcher = launcher;
        this.preview = preview;
        preview.Picked += id =>
        {
            if (Previewing && !Testing) Pick(id);
        };
        preview.Left += help =>
        {
            if (guide is not null || !HelpFromEditor) return;
            focusReturns++;
            if (help) OpenHelp("preview");
            else ReturnFromPreview();
        };
        launcher.Changed += Sync;
        launcher.Modules.Tools.Requested += RunTool;
    }

    [LibraryImport("Enlight.Probe")]
    private static partial int ProbeKey(int key, int modifiers = 0);
    [LibraryImport("Enlight.Probe")]
    private static partial int ProbeAccessibility(nint window);
    [LibraryImport("user32.dll")]
    private static partial int SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    private int previewTransfers;

    /// <summary>The book on its blue tile, for every window.</summary>
    internal static ImageSource AppIcon => icon ??= LoadIcon();
    private static ImageSource? icon;

    private static ImageSource LoadIcon()
    {
        using var stream = typeof(Workspace).Assembly.GetManifestResourceStream("Enlight.png")!;
        return ImageSource.FromStream(stream);
    }

    // Brings the window up to date after the launcher or the open course changed.
    private void Sync()
    {
        if (launcher.Desk != shown)
        {
            guide = null;
            shown = launcher.Desk;
            reviewOrder = false;
            Forget();
            (managing, browsing, settling, publishing, searching, examining, dating, banking, reviewing, counting) =
            (false, false, false, false, false, false, false, false, false, false);
        (importing, asked) = (null, null);
            CloseTool(rebuild: false);
            if (detached && shown is null) detached = preview.Detach(false);
            ShowPreview(shown is null ? 0 : 1);
            Render();
        }
        Rebuild();
    }

    /// <summary>What has to be looked at between key presses. The window calls it on a timer.</summary>
    internal void Tick(double scale)
    {
        Resize();
        FollowDetached();
        Settle();
        SettleTranslation();
        GiveFocus();
        preview.Fit(scale);
        foreach (var other in comparing)
        {
            other.Fit(scale);
            other.Mark(PreviewScript.Overflow);
        }
        // The preview cannot call the editor, so the editor keeps telling it what to mark and to report.
        if (Previewing)
            preview.Mark(PreviewScript.Mark(Testing ? null : selected)
                + (reviewOrder ? PreviewScript.Review : PreviewScript.Normal));
        if (pendingPreviewFocus && canvas.IsMounted && PreviewVisible)
        {
            pendingPreviewFocus = false;
            EnterPreview();
        }
        // The recovery timer writes on its own, so the status can change without a key press.
        if (shown is { } desk && desk.Status != shownStatus) Rebuild();
        Follow();
    }

    // Whether the editor is in front, so that what the preview reports belongs to what the author sees.
    private bool Previewing => guide is null && shown is not null && !(palette || browsing || managing || settling
        || publishing || searching || examining || dating || banking || reviewing || counting || importing is not null || tool is not null);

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
        lastFocusResult = preview.Focus();
        if (lastFocusResult >= 0) previewTransfers++;
    }

    private readonly Theme StudioTheme = new Theme { Color = Ink, FontFamily = "Segoe UI", FontSize = 14 }
        .SetColor("accent", Blue).SetColor("on-accent", White).SetColor("border", LineColor)
        .SetColor("hover", Mist).SetColor("text", Ink);

    protected override Blob Build() => Theme.Scope(StudioTheme, Screen, null!, "studio");

    private Blob Screen() => guide is { } book ? HelpPage(book) : managing ? ModulesPage()
        : shown is { } desk ? tool is { } open ? ToolPage(desk, open) : searching ? SearchPage(desk) : examining ? HealthPage(desk) : reviewing ? ReviewPage(desk) : counting ? StatisticsPage(desk) : dating ? VersionsPage(desk) : banking ? BanksPage(desk) : importing is { } plan ? ImportPage(plan) : publishing ? PublishPage(desk) : settling ? CoursePage(desk) : browsing ? LibraryPage(desk) : Editor(desk) : cataloguing && CatalogAllowed ? CatalogPage() : Start();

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
            Hint("The starter includes two sample lessons and a graded question."),
            new Column(CourseTemplateList()) { Gap = 10, FlexShrink = 0 });
        var open = Panel(Section(Icon.Folder, "Open a course"),
            Buttons("open",
                new ActionButton("Open course folder", () => Run(launcher.OpenAsync), ButtonVariant.Outline)
                    { Leading = Draw(Icon.Folder) },
                new ActionButton("Import archive", () => Run(launcher.ImportAsync), ButtonVariant.Outline)
                    { Leading = Draw(Icon.Fetch) }),
            Hint("Open an .enlight folder or restore a ZIP archive into a new folder."),
            CatalogAllowed ? Buttons("catalog", new ActionButton("Course catalog", () => Do(() => ShowCatalog(true)), ButtonVariant.Outline)
                { Leading = Draw(Icon.Shelf) }) : new Column(),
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
        if (probe && !File.Exists(Path.Combine(AppContext.BaseDirectory, "Enlight.Probe.dll")))
        {
            Console.Error.WriteLine("Run tools/Publish-Native.ps1 from the Windows developer shell to build the probes.");
            return 2;
        }
        Goo.Application.Configure("Enlight", "0.1.0", "dev.enlight.prototype");
        var local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Enlight");
        // A probe works on its own course and device settings, never the author's.
        var scratch = probe ? deployment ?? Directory.CreateTempSubdirectory("enlight-probe-").FullName : null;
        var picker = new WindowPicker();
        using var launcher = new Launcher(scratch is null ? local : Path.Combine(scratch, "device"), picker,
            new Timers(TimeProvider.System, new GooDispatcher()), TimeProvider.System);
        using var preview = new StarlingPreview();
        var root = new Workspace(launcher, preview);
        var layoutFile = Path.Combine(scratch ?? local, "workspace.layout");
        if (probe) root.CheckLayoutPreferences(layoutFile);
        else root.LoadLayout(layoutFile);
        var window = new Window
        {
            Title = "Enlight", Icon = AppIcon,
            Root = root, Size = new LayoutSize(1280, 800), MinSize = new LayoutSize(720, 480),
            InitiallyVisible = false
        };
        int outcome = probe ? 1 : 0;
        var checks = probe ? new CombinedProbe(deployment != null, missingWorker) : null;
        if (probe) Console.WriteLine($"AccessKit available: {Goo.Application.IsAccessibilityAvailable}");
        window.Open();
        picker.Window = window;
        if (probe) window.UiScale = 1 / window.PixelScale;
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
        using var timer = new Timer(_ => Goo.Application.Post(() =>
        {
            if (!window.IsOpen) return;
            root.Tick(window.PixelScale);
            var state = root.preview.Status();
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
            if ((!probe && (!root.ValidDraft() || !root.LeaveTranslation())) || !launcher.MayLeave()) return false;
            if (!probe) root.SaveLayout(layoutFile);
            return true;
        };
        Goo.Application.Run(window);
        launcher.Dispose();
        if (course != null && outcome == 0) outcome = CheckCourse(course, scratch!, deployment != null);
        if (scratch != null && deployment == null) Directory.Delete(scratch, true);
        return outcome;
    }
}
