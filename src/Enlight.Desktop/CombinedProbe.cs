using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.Json;
using Enlight.Contracts;
using Enlight.Storage;
using Goo;

internal sealed partial class Workspace
{
    private const string Edited = "Safety & equipment";

    // After the window: the published build reads back what it wrote, then moves it through an archive.
    private static int CheckCourse(string folder, string scratch, bool edited)
    {
        var archive = Path.Combine(scratch, "course.enlight.zip");
        var restored = Path.Combine(scratch, "restored.enlight");
        static byte[] Bytes(Project project) => JsonSerializer.SerializeToUtf8Bytes(
            project.Session.Snapshot(), ProjectJson.Default.CourseContent);
        using var original = Project.Open(folder);
        if (edited && original.Session.Snapshot().Nodes.Count(n => n.Title == Edited) != 1) return 1;
        original.Archive(archive);
        Project.Restore(archive, restored);
        using var copy = Project.Open(restored);
        if (!Bytes(copy).SequenceEqual(Bytes(original))) return 1;
        Console.WriteLine("passed reopen and archive restore");
        return CheckLibrary(archive, scratch);
    }

    // The image decoder is a native library and templates are read back from JSON, so the published build proves both.
    private static int CheckLibrary(string archive, string scratch)
    {
        var folder = Path.Combine(scratch, "library.enlight");
        Project.Restore(archive, folder);
        var picture = Path.Combine(scratch, "picture.png");
        using (var bitmap = new SkiaSharp.SKBitmap(4, 4))
        using (var data = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100))
            File.WriteAllBytes(picture, data.ToArray());
        using var desk = Desk.Open(folder, new Enlight.Reactive.Timers(TimeProvider.System, new GooDispatcher()));
        var page = desk.Pages[0].Id;
        var block = desk.Children(desk.Children(page)[0].Id)[0].Id;
        if (desk.Import(picture).Node is not { } asset || desk.InsertMedia(asset, block, "Picture").Node is null) return 1;
        var store = new TemplateStore(Path.Combine(scratch, "templates"));
        store.Save(desk, block, "Probe");
        if (store.Insert(desk, store.List().Single(), page).Problem is not null || desk.Media.Single().Uses.Length != 2) return 1;
        Console.WriteLine("passed media and block template");
        var quiz = desk.Course.Assessment!.Questions[0];
        if (desk.SetGraded(quiz, false).Problem is not null || desk.Course.Assessment is not null
            || desk.SetGraded(quiz, true).Problem is not null || desk.Findings.Length != 0
            || desk.SetTheme(new("dark")).Problem is not null || desk.Theme.Preset != "dark") return 1;
        Console.WriteLine("passed course rules and theme");
        return 0;
    }

    // Larik's combined probe, advanced on the UI dispatcher so WebView2 keeps pumping.
    [SupportedOSPlatform("windows")]
    private sealed class CombinedProbe(bool deployment, bool missingWorker)
    {
        private readonly Stopwatch elapsed = Stopwatch.StartNew();
        private Task<bool>? worker;
        private Task<int>? reader;
        private int dpi = 96;
        // SDL scancodes (USB HID keyboard usage IDs).
        private const int Up = 82, Down = 81, Right = 79, Z = 29, F2 = 59, F6 = 63, Enter = 40;
        private const int Alt = 0x100, Ctrl = 0x40;
        private Guid moved;
        private long allocated = GC.GetTotalAllocatedBytes();
        public string Stage { get; private set; } = "initial preview";

        private int Next(string stage)
        {
            var now = GC.GetTotalAllocatedBytes();
            Console.WriteLine($"passed {Stage} ms={elapsed.ElapsedMilliseconds} allocated={now - allocated}");
            allocated = now;
            elapsed.Restart();
            Stage = stage;
            return 0;
        }

        // A key is queued for Goo and the preview may still be reloading, so each stage waits for its effect.
        internal int Advance(Window window, Workspace root)
        {
            if (ProbeScale(dpi) == 0) return elapsed.ElapsedMilliseconds < 3000 ? 0 : -1;
            switch (Stage)
            {
                case "initial preview":
                    return Next("Windows UI Automation");
                case "Windows UI Automation":
                    if (reader == null)
                    {
                        var handle = window.NativeHandle.Handle;
                        reader = Task.Run(() => ProbeAccessibility(handle));
                        return 0;
                    }
                    if (!reader.IsCompleted) return 0;
                    if (reader.Result != 63)
                    {
                        if (elapsed.ElapsedMilliseconds < 3000) { reader = null; return 0; }
                        Console.WriteLine($"UIA control mask {reader.Result}, expected 63");
                        return -11;
                    }
                    dpi = 144;
                    window.UiScale *= 1.5;
                    window.Size = new LayoutSize(860, 540);
                    if (ProbeKey(Down) == 0) return -2;
                    return Next("second lesson at 150%");
                case "second lesson at 150%":
                    if (root.selection != 1) return 0;
                    if (ProbeKey(Up) == 0) return -3;
                    return Next("first lesson");
                case "first lesson":
                    if (root.selection != 0) return 0;
                    if (ProbeKey(F6) == 0) return -4;
                    return Next("preview focus");
                case "preview focus":
                    if (root.previewTransfers == 0) return 0;
                    return Next("tab to outline");
                case "tab to outline":
                    // One Tab a tick, through the preview's and the course's controls, until focus leaves them.
                    if (root.focusReturns == 0) return ProbeTab() < 0 ? -4 : 0;
                    if (!root.topics[0].IsFocused) return 0;
                    if (!deployment) { Next("done"); return 1; }
                    if (ProbeKey(F2) == 0) return -5;
                    return Next("editor focus");
                case "editor focus":
                    if (!root.titleBox.IsFocused || !window.Input.EditsText) return 0;
                    window.Input.SetSelection(0, root.draft.Length);
                    window.Input.Execute(TextCommand.Insert(Edited));
                    return Next("text input");
                case "text input":
                    if (root.draft != Edited) return 0;
                    if (ProbeKey(Enter) == 0) return -6;
                    return Next("edited preview");
                case "edited preview":
                    if (root.shown!.Pages[0].Title != Edited) return 0;
                    worker = Task.Run(() => WorkerProbe.CheckRecovery(missingWorker));
                    return Next(missingWorker ? "worker unavailable" : "worker timeout and restart");
                case "worker unavailable":
                case "worker timeout and restart":
                    if (!worker!.IsCompleted) return 0;
                    if (!worker.IsCompletedSuccessfully || !worker.Result)
                    {
                        Console.Error.WriteLine(worker.Exception?.GetBaseException().GetType().Name);
                        return -7;
                    }
                    if (ProbeKey(Down) == 0) return -8;
                    return Next("navigation after worker failure");
                case "navigation after worker failure":
                    if (root.selection != 1) return 0;
                    if (ProbeKey(Up) == 0) return -9;
                    return Next("retained edit after worker failure");
                case "retained edit after worker failure":
                    if (root.selection != 0 || root.draft != Edited) return 0;
                    if (ProbeKey(Right) == 0) return -12;
                    return Next("open lesson");
                case "open lesson":
                    if (!root.expanded.Contains(root.selected)) return 0;
                    if (ProbeKey(Down) == 0) return -12;
                    return Next("article");
                case "article":
                    if (root.Selected?.Kind != NodeKind.Article) return 0;
                    if (ProbeKey(Right) == 0) return -12;
                    return Next("open article");
                case "open article":
                    if (!root.expanded.Contains(root.selected)) return 0;
                    if (ProbeKey(Down) == 0) return -12;
                    return Next("block");
                case "block":
                    if (root.Selected?.Kind != NodeKind.Block) return 0;
                    moved = root.selected;
                    if (ProbeKey(Down, Alt) == 0) return -13;
                    return Next("block moved to the next lesson");
                case "block moved to the next lesson":
                    if (root.selected != moved || root.selection != 1 || !root.Handle(moved).IsFocused) return 0;
                    if (ProbeKey(Z, Ctrl) == 0) return -14;
                    return Next("block restored");
                case "block restored":
                    if (root.selected != moved || root.selection != 0 || !root.Handle(moved).IsFocused) return 0;
                    return Next("part picked from preview");
                case "part picked from preview":
                    // The first question only starts the listening, so the click is repeated until it is heard.
                    if (root.selected != root.shown!.Pages[0].Id)
                        return ProbeClick("document.querySelector('.enl-main h2').click()") == 0 ? -15 : 0;
                    Next("done");
                    return 1;
                default: return -10;
            }
        }
    }
}
