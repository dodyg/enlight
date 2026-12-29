using System.Runtime.InteropServices;
using Goo;
using Goo.Widgets;

internal sealed partial class Workspace : Cell
{
    private int selection;
    private string status = "Starting local preview…";
    private static readonly string[] Topics = ["Safety equipment", "Marked walkways"];

    [LibraryImport("Enlight.Preview", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int OpenPreview(nint parent, string directory);
    [LibraryImport("Enlight.Preview")]
    private static partial int PreviewStatus();
    [LibraryImport("Enlight.Preview")]
    private static partial void SelectPage(int page);
    [LibraryImport("Enlight.Preview")]
    private static partial void FocusPreview();
    [LibraryImport("Enlight.Preview")]
    private static partial void ClosePreview();

    protected override Blob Build()
    {
        Blob Topic(int index) => new ActionButton(Topics[index], () =>
        {
            selection = index;
            if (PreviewStatus() >= 0) SelectPage(index);
            Rebuild();
        }, selection == index ? ButtonVariant.Primary : ButtonVariant.Outline);
        return new Row(
            new Column(
                new Text("Enlight") { FontSize = 25 },
                new Text("Warehouse induction") { FontSize = 17 },
                new Text("COURSE OUTLINE") { FontSize = 12 },
                Topic(0), Topic(1),
                new Column { FlexGrow = 1 },
                new Text(status) { FontSize = 13 },
                new ActionButton("Focus preview", () => FocusPreview(), ButtonVariant.Outline)
            ) { Padding = 20, Gap = 16, Width = 280 },
            new Column { FlexGrow = 1 }
        ) { FlexGrow = 1 };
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
        bool secondPage = false;
        window.Open();
        var profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Enlight", "Preview");
        Directory.CreateDirectory(profile);
        int started = OpenPreview(window.NativeHandle.Handle, profile);
        if (!probe) window.Show(true);
        var deadline = Environment.TickCount64 + 20000;
        using var timer = new Timer(_ => Goo.Application.Post(() =>
        {
            if (!window.IsOpen) return;
            int state = started < 0 ? started : PreviewStatus();
            if (state == 0 && Environment.TickCount64 < deadline) return;
            if (root.status != "Starting local preview…") return;
            if (probe && state == 1 && !secondPage)
            {
                secondPage = true;
                SelectPage(1);
                return;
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
