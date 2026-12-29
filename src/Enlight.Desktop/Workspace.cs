using System.Runtime.InteropServices;
using Goo;
using Goo.Widgets;

internal sealed partial class Workspace : Cell
{
    private int selection;
    private readonly ElementHandle[] topics = [new(), new()];
    private string status = "Starting local preview…";
    private static readonly string[] Topics = ["Safety equipment", "Marked walkways"];

    [LibraryImport("Enlight.Preview", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int OpenPreview(nint parent, string directory, int probe);
    [LibraryImport("Enlight.Preview")]
    private static partial int PreviewStatus();
    [LibraryImport("Enlight.Preview")]
    private static partial void SelectPage(int page);
    [LibraryImport("Enlight.Preview")]
    private static partial void FocusPreview();
    [LibraryImport("Enlight.Preview")]
    private static partial int TakeFocusReturn();
    [LibraryImport("Enlight.Preview")]
    private static partial int ProbeScale(double scale, int expectedLeft);
    [LibraryImport("Enlight.Preview")]
    private static partial void ClosePreview();

    private void Choose(int index)
    {
        selection = index;
        if (PreviewStatus() >= 0) SelectPage(index);
        Rebuild();
        topics[index].Focus();
    }

    private bool Navigate(Goo.Key key)
    {
        switch (key)
        {
            case Goo.Key.Up: Choose(Math.Max(0, selection - 1)); return true;
            case Goo.Key.Down: Choose(Math.Min(Topics.Length - 1, selection + 1)); return true;
            case Goo.Key.F6: FocusPreview(); return true;
            default: return false;
        }
    }

    protected override Blob Build()
    {
        Blob Topic(int index) => new ActionButton(Topics[index], () => Choose(index),
            selection == index ? ButtonVariant.Primary : ButtonVariant.Outline)
        {
            Handle = topics[index], Pressed = selection == index,
            AccessibilityName = $"Lesson {index + 1}, {Topics[index]}"
        };
        return new Row(
            new Column(
                new Text("Enlight") { FontSize = 25 },
                new Text("Warehouse induction") { FontSize = 17 },
                new Text("COURSE OUTLINE") { FontSize = 12 },
                Topic(0), Topic(1),
                new Column { FlexGrow = 1 },
                new Text(status) { FontSize = 13 },
                new ActionButton("Focus preview (F6)", FocusPreview, ButtonVariant.Outline)
            ) { Padding = 20, Gap = 16, Width = 280 },
            new Column { FlexGrow = 1 }
        ) { FlexGrow = 1, OnKeyDown = key => !key.IsComposing && Navigate(key.Key) };
    }

    internal static int Run(bool probe)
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
        int phase = 0;
        window.Open();
        root.topics[0].Focus();
        var profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Enlight", "Preview");
        Directory.CreateDirectory(profile);
        int started = OpenPreview(window.NativeHandle.Handle, profile, probe ? 1 : 0);
        if (!probe) window.Show(true);
        var deadline = Environment.TickCount64 + 20000;
        using var timer = new Timer(_ => Goo.Application.Post(() =>
        {
            if (!window.IsOpen) return;
            if (TakeFocusReturn() != 0) root.topics[root.selection].Focus();
            if (root.status != "Starting local preview…") return;
            int state = started < 0 ? started : PreviewStatus();
            if (state == 0 && Environment.TickCount64 < deadline) return;
            if (probe && state == 1)
            {
                if (ProbeScale(window.UiScale, (int)Math.Round(window.PixelScale * 280)) == 0)
                    state = -1;
                else if (phase == 0)
                {
                    window.UiScale = 1.5;
                    window.Size = new LayoutSize(860, 540);
                    root.Navigate(Goo.Key.Down);
                    phase++;
                    return;
                }
                else if (phase == 1 && root.selection == 1)
                {
                    root.Navigate(Goo.Key.Up);
                    phase++;
                    return;
                }
                else if (phase != 2 || root.selection != 0) state = -2;
                else Console.WriteLine("Offline browser, accessible headings and disclosures, outline selection and bounds at 100% and 150% UI scale passed");
            }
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
