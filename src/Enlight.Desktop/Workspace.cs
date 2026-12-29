using System.Runtime.InteropServices;
using Goo;
using Goo.Widgets;

internal sealed partial class Workspace : Cell
{
    private int selection;
    private readonly ElementHandle[] topics = [new(), new()];
    private string status = "Starting local preview…";
    private readonly string[] titles = ["Safety equipment", "Marked walkways"];
    private readonly ElementHandle titleBox = new();
    private string draft = "Safety equipment";
    private string? titleError;
    private int focusReturns;

    [LibraryImport("Enlight.Preview", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int OpenPreview(nint parent, string directory, int probe);
    [LibraryImport("Enlight.Preview")]
    private static partial int PreviewStatus();
    [LibraryImport("Enlight.Preview", StringMarshalling = StringMarshalling.Utf16)]
    private static partial void SelectPage(int page, string title);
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

    private void Choose(int index)
    {
        if (!ApplyTitle()) return;
        selection = index;
        draft = titles[index];
        titleError = null;
        if (PreviewStatus() >= 0) SelectPage(index, draft);
        Rebuild();
        topics[index].Focus();
    }

    private bool ApplyTitle()
    {
        var value = draft.Trim();
        if (value.Length == 0 || value.Any(char.IsControl))
        {
            titleError = "Enter a lesson title.";
            Rebuild();
            titleBox.Focus();
            return false;
        }
        titles[selection] = value;
        return true;
    }

    private void SubmitTitle() => Choose(selection);

    private void EnterPreview()
    {
        if (FocusPreview() >= 0) previewTransfers++;
    }

    private bool Navigate(Goo.Key key)
    {
        if (titleBox.IsFocused && key is Goo.Key.Down or Goo.Key.Up) return false;
        switch (key)
        {
            case Goo.Key.Up: Choose(Math.Max(0, selection - 1)); return true;
            case Goo.Key.Down: Choose(Math.Min(titles.Length - 1, selection + 1)); return true;
            case Goo.Key.F2: titleBox.Focus(); return true;
            case Goo.Key.F6: EnterPreview(); return true;
            default: return false;
        }
    }

    protected override Blob Build()
    {
        Blob Topic(int index) => new ActionButton(titles[index], () => Choose(index),
            selection == index ? ButtonVariant.Primary : ButtonVariant.Outline)
        {
            Handle = topics[index], Pressed = selection == index,
            AccessibilityName = $"Lesson {index + 1}, {titles[index]}"
        };
        return new Row(
            new Column(
                new Text("Enlight") { FontSize = 25 },
                new Text("Warehouse induction") { FontSize = 17 },
                new Text("COURSE OUTLINE") { FontSize = 12 },
                Topic(0), Topic(1),
                new TextField(draft, text => draft = text, "Enter a title")
                {
                    Key = $"title-{selection}", Handle = titleBox, Label = "Lesson title (F2)",
                    AccessibilityName = "Lesson title", MaxLength = 80,
                    OnSubmit = _ => SubmitTitle(), Invalid = titleError != null,
                    Error = titleError ?? ""
                },
                new ActionButton("Apply title", SubmitTitle, ButtonVariant.Outline),
                new Text("Preview only · edits are temporary") { FontSize = 12 },
                new Column { FlexGrow = 1 },
                new Text(status) { FontSize = 13 },
                new ActionButton("Focus preview (F6)", EnterPreview, ButtonVariant.Outline)
            ) { Padding = 20, Gap = 16, Width = 280 },
            new Column { FlexGrow = 1 }
        ) { FlexGrow = 1, OnKeyDown = key => !key.IsComposing && Navigate(key.Key) };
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
        var root = new Workspace();
        var window = new Window
        {
            Title = "Enlight · Warehouse induction",
            Root = root, Size = new LayoutSize(1050, 680), MinSize = new LayoutSize(720, 480),
            InitiallyVisible = false
        };
        int outcome = 1;
        var checks = probe ? new CombinedProbe(deployment != null, missingWorker) : null;
        if (probe) Console.WriteLine($"AccessKit available: {Goo.Application.IsAccessibilityAvailable}");
        window.Open();
        if (probe) window.UiScale = 1 / window.PixelScale;
        root.topics[0].Focus();
        var profile = deployment == null
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Enlight", "Preview")
            : Path.Combine(deployment, "Preview");
        Directory.CreateDirectory(profile);
        int started = OpenPreview(window.NativeHandle.Handle, profile, probe ? 1 : 0);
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
            if (TakeFocusReturn() != 0)
            {
                root.focusReturns++;
                root.topics[root.selection].Focus();
            }
            if (root.status != "Starting local preview…") return;
            int state = started < 0 ? started : PreviewStatus();
            if (state == 0 && Environment.TickCount64 < deadline) return;
            if (checks != null && state == 1)
            {
                state = checks.Advance(window, root);
                if (state == 0 && Environment.TickCount64 < deadline) return;
            }
            if (state != 1) Console.Error.WriteLine($"Failed during {checks?.Stage ?? "startup"}");
            outcome = state == 1 ? 0 : 1;
            root.status = outcome == 0 ? "Local preview ready" : $"Preview failed ({state:X8})";
            Console.WriteLine(root.status);
            root.Rebuild();
            if (probe) window.Close();
        }), null, 100, 200);
        window.OnClosing = () => { ClosePreview(); return true; };
        Goo.Application.Run(window);
        return outcome;
    }
}
