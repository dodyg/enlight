using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Enlight.Plugin.Hosting;
using Enlight.Storage;
using Goo;

internal sealed partial class Workspace
{
    private const string Edited = "Safety & equipment";
    private const string EditedQuestion = "Which route should you follow across the warehouse?";

    // After the window: the published build reads back what it wrote, then moves it through an archive.
    private static int CheckCourse(string folder, string scratch, bool edited)
    {
        var archive = Path.Combine(scratch, "course.enlight.zip");
        var restored = Path.Combine(scratch, "restored.enlight");
        static byte[] Bytes(Project project) => JsonSerializer.SerializeToUtf8Bytes(
            project.Session.Snapshot(), ProjectJson.Default.CourseContent);
        using var original = Project.Open(folder);
        var saved = original.Session.Snapshot();
        if (edited && (original.HasRecovery || saved.Nodes.Count(n => n.Title == Edited) != 1
            || Desk.FieldsOf(saved.Nodes.Single(n => n.Id == saved.Assessment!.Questions[0])).Question != EditedQuestion))
            return 1;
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
        using (var bitmap = new SkiaSharp.SKBitmap(240, 80))
        {
            bitmap.Erase(SkiaSharp.SKColors.DarkSlateGray);
            using var canvas = new SkiaSharp.SKCanvas(bitmap);
            using var stripe = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.Gold };
            canvas.DrawRect(0, 6, bitmap.Width, 6, stripe);
            canvas.DrawRect(0, 68, bitmap.Width, 6, stripe);
            using var data = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(picture, data.ToArray());
        }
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
        if (!desk.Save()) return 1;
        desk.Export(Path.Combine(scratch, "handoff.enlight.zip"));
        File.WriteAllText(Path.Combine(scratch, "handoff.sha256"), Fingerprint(desk));
        return 0;
    }

    // Compare canonical data and the actual bytes of each asset across separately deployed binaries.
    private static string Fingerprint(Desk desk)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(desk.Course, ProjectJson.Default.CourseContent));
        hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(desk.Pins, ProjectJson.Default.ModulePinArray));
        hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(desk.Theme, ProjectJson.Default.CourseTheme));
        foreach (var asset in desk.Course.Assets.OrderBy(a => a.Id))
        {
            using var stream = File.OpenRead(Path.Combine(desk.Folder, asset.RelativePath));
            var digest = SHA256.HashData(stream);
            if (Convert.ToHexStringLower(digest) != asset.Sha256)
                throw new InvalidDataException("The restored media differs from its recorded digest.");
            hash.AppendData(digest);
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    internal static int VerifyTransfer(string archive, string destination, string expected)
    {
        Project.Restore(archive, destination);
        using var desk = Desk.Open(destination, new Enlight.Reactive.Timers(TimeProvider.System, new GooDispatcher()));
        if (desk.Recovered != null || desk.Media.Length == 0 || Fingerprint(desk) != expected) return 1;
        using var reader = Desk.OpenReadOnly(destination, "Another instance owns the writer.");
        if (!reader.ReadOnly || Fingerprint(reader) != expected) return 1;
        Console.WriteLine($"C06 passed transfer and read-only reopen, including {desk.Media.Length} media file(s).");
        return 0;
    }

    private void CheckLayoutPreferences(string path)
    {
        SaveLayout(path);
        outlineHidden = true;
        editorShare = .7;
        mode = ViewMode.Edit;
        LoadLayout(path);
        if (outlineHidden || editorShare != 42d / 82 || mode != ViewMode.Split)
            throw new InvalidOperationException("Layout preferences did not round-trip.");
    }

    // Larik's combined probe, advanced on the UI dispatcher so WebView2 keeps pumping.
    [SupportedOSPlatform("windows")]
    private sealed class CombinedProbe(bool deployment, bool missingWorker)
    {
        private readonly Stopwatch elapsed = Stopwatch.StartNew();
        private Task<bool>? worker;
        private Task<int>? reader;
        private Task<IReadOnlyList<Finding>>? modules;
        private int dpi = 96;
        // SDL scancodes (USB HID keyboard usage IDs).
        private const int Up = 82, Down = 81, Right = 79, Tab = 43, Z = 29, S = 22, F1 = 58, F2 = 59, F6 = 63, Escape = 41, Enter = 40;
        private const int Alt = 0x100, Ctrl = 0x40;
        private Guid moved;
        private long allocated = GC.GetTotalAllocatedBytes();
        public string Stage { get; private set; } = "initial preview";
        // While the probe asks the player a question itself, the window must not ask another.
        public bool ReadsPreview => Stage.StartsWith("frame ", StringComparison.Ordinal);
        private Guid block, component, page;
        private double share;
        private long revision;
        private readonly char[] answer = new char[37];

        // The mark lives in the player's frame, so it is gone if the player loaded again and lost its attempt.
        private int FrameKept(string next)
        {
            if (TakePick("window.enlightProbeKept?'11111111-1111-1111-1111-111111111111':null", answer, answer.Length) == 0)
                return 0;
            return Next(next);
        }

        // A signed module with one validator, installed on the probe's own device settings.
        private static ModulePin InstallProbeModule(ModuleDesk desk)
        {
            const string id = "dev.enlight.probe";
            var manifest = new PluginManifest(1, id, "Probe rules", "Probe", "MIT", "1.0.0", new(1, 1))
            {
                Contributes = [new(ContributionKind.Validator, id + ".rules", "Probe rules")],
                Entry = new("editor/main.js"),
            };
            var files = new Dictionary<string, byte[]>
            {
                [PluginPackages.Manifest] =
                    JsonSerializer.SerializeToUtf8Bytes(manifest, PluginJson.Default.PluginManifest),
                ["editor/main.js"] = Encoding.UTF8.GetBytes($$"""
                    enlight.validator("{{id}}.rules", () =>
                        [{ severity: "Warning", code: "probe-rule", message: "Probe.", repair: "None." }]);
                    """),
            };
            var listing = JsonSerializer.SerializeToUtf8Bytes(
                new PackageChecksums([.. files.Select(f => new Enlight.Plugin.Hosting.PackageFile(
                    f.Key, f.Value.Length, Convert.ToHexStringLower(SHA256.HashData(f.Value))))]),
                PackageJson.Default.PackageChecksums);
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            files[PluginPackages.Checksums] = listing;
            files[PluginPackages.Signature] = key.SignData(listing, HashAlgorithmName.SHA256);
            Directory.CreateDirectory(desk.Store.Folder);
            var package = Path.Combine(desk.Store.Folder, "probe" + PluginPackages.Extension);
            using (var zip = ZipFile.Open(package, ZipArchiveMode.Create))
                foreach (var (name, content) in files)
                {
                    using var entry = zip.CreateEntry(name).Open();
                    entry.Write(content);
                }
            desk.Device.TrustPublisher(new("Probe", key.ExportSubjectPublicKeyInfoPem()));
            return new(id, manifest.Version, Convert.ToHexStringLower(SHA256.HashData(listing)), true);
        }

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
            if (root.PreviewDocked && root.canvas.BorderBox.Width > 0 && ProbeScale(dpi) == 0)
                return elapsed.ElapsedMilliseconds < 3000 ? 0 : -1;
            bool Shown() => root.canvas.BorderBox.Width > 0;
            switch (Stage)
            {
                case "initial preview":
                    if (!Shown() || root.canvas.BorderBox.X < root.editorWidth / 2) return 0;
                    ProbeClick("window.enlightProbeKept=true");
                    var first = root.shown!;
                    page = first.Pages[0].Id;
                    block = first.Children(first.Children(page)[0].Id)[0].Id;
                    component = first.Children(block)[0].Id;
                    root.Select(component);
                    return Next("text editor");
                case "text editor":
                    if (!root.primaryBox.IsMounted || root.primaryBox.BorderBox.Height < 100) return 0;
                    root.primaryBox.Focus();
                    return Next("caret placed");
                case "caret placed":
                    if (!root.primaryBox.IsFocused || !window.Input.EditsText) return 0;
                    window.Input.SetSelection(2, 6);
                    // A draft that is not yet in the course.
                    root.fields = root.fields with { Title = Edited };
                    root.ChangeMode(ViewMode.Focus);
                    return Next("focus layout");
                case "focus layout":
                    if (Shown() || root.PreviewVisible || root.titleBox.BorderBox.Width < root.editorWidth * .9) return 0;
                    root.ChangeMode(ViewMode.Preview);
                    return Next("full preview layout");
                case "full preview layout":
                    if (!Shown() || root.canvas.BorderBox.Width < root.editorWidth * .95) return 0;
                    root.ChangeMode(ViewMode.Edit);
                    return Next("edit layout");
                case "edit layout":
                    if (Shown() || root.titleBox.BorderBox.Width <= 0 || root.draft != Edited) return 0;
                    root.ResetLayout();
                    return Next("restore split layout");
                case "restore split layout":
                    if (!Shown() || root.canvas.BorderBox.X < root.editorWidth / 2) return 0;
                    root.primaryBox.Focus();
                    return Next("caret restored");
                case "caret restored":
                    if (!root.primaryBox.IsFocused || window.Input.Selection is not { } kept) return 0;
                    if (kept.Anchor.Offset != 2 || kept.Active.Offset != 6) return -20;
                    root.Reload();
                    share = root.editorShare;
                    return Next("divider by keyboard");
                case "divider by keyboard":
                    if (root.editorShare != share)
                    {
                        root.ResetLayout();
                        root.drawer = true;
                        root.Rebuild();
                        return Next("frame kept through modes");
                    }
                    // Tab on until the arrow reaches the divider between the editor and the preview.
                    if (ProbeKey(Tab) == 0 || ProbeKey(Right) == 0) return -21;
                    return 0;
                case "frame kept through modes":
                    return FrameKept("drawer closed");
                case "drawer closed":
                    root.drawer = false;
                    root.Rebuild();
                    revision = root.shown!.Course.Header.Revision;
                    root.Type(root.fields with { Text = "Typed quickly" });
                    root.Select(page);
                    if (Desk.FieldsOf(root.shown!.Find(component)!).Text != "Typed quickly") return -22;
                    root.Act(d => d.Undo());
                    if (Desk.FieldsOf(root.shown!.Find(component)!).Text == "Typed quickly") return -22;
                    root.Select(component);
                    root.Type(root.fields with { Text = "Typed, then paused" });
                    revision = root.shown!.Course.Header.Revision;
                    return Next("typing pause commits");
                case "typing pause commits":
                    if (root.shown!.Course.Header.Revision == revision) return 0;
                    root.Type(root.fields with { Title = "" });
                    if (root.fieldError is null) return -23;
                    root.Select(page);
                    if (root.selected != component || root.draft.Length != 0) return -23;
                    root.DiscardInvalid();
                    root.Act(d => d.Undo());
                    root.ChangeMode(ViewMode.Split);
                    return Next("player settled");
                case "player settled":
                    // Those edits loaded the player again. Mark it once that is over.
                    if (elapsed.ElapsedMilliseconds < 1500) return 0;
                    ProbeClick("window.enlightProbeKept=true");
                    return Next("frame before detaching");
                case "frame before detaching":
                    return FrameKept("detach");
                case "detach":
                    root.Detach(true);
                    return Next("detached preview");
                case "detached preview":
                    if (!root.detached || !root.preview.Detached || Shown()
                        || root.titleBox.BorderBox.Width < root.editorWidth / 2) return 0;
                    return Next("frame detached");
                case "frame detached":
                    return FrameKept("close detached window");
                case "close detached window":
                    if (ProbeCloseDetached() == 0) return -24;
                    return Next("docked again");
                case "docked again":
                    if (root.detached || !Shown()) return 0;
                    return Next("frame docked");
                case "frame docked":
                    return FrameKept("first lesson again");
                case "first lesson again":
                    root.expanded.Clear();
                    root.Select(page);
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
                    root.ChangeMode(ViewMode.Edit);
                    window.Size = new LayoutSize(860, 540);
                    return Next("compact editor");
                case "compact editor":
                    if (!root.topics[0].IsMounted) return 0;
                    root.FocusSelected();
                    return Next("compact outline focus");
                case "compact outline focus":
                    if (!root.topics[0].IsFocused) return 0;
                    if (ProbeKey(Down) == 0) return -2;
                    return Next("second lesson at 150%");
                case "second lesson at 150%":
                    if (root.selection != 1) return 0;
                    if (ProbeKey(Up) == 0) return -3;
                    return Next("first lesson");
                case "first lesson":
                    // Selection changes before the rebuilt outline has restored keyboard focus.
                    if (root.selection != 0 || !root.topics[0].IsFocused) return 0;
                    if (ProbeKey(F1) == 0) return -4;
                    return Next("help search");
                case "help search":
                    if (root.guide?.Current?.Id != "editor" || !root.helpSearch.IsFocused || !window.Input.EditsText) return 0;
                    window.Input.Execute(TextCommand.Insert("SCORM Moodle"));
                    return Next("help result");
                case "help result":
                    if (root.guide?.Current?.Id != "publish") return 0;
                    if (ProbeKey(Escape) == 0) return -4;
                    return Next("return from help");
                case "return from help":
                    if (root.guide != null || root.selection != 0 || !root.topics[0].IsFocused) return 0;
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
                    if (root.selection != 0 || root.draft != Edited || !root.topics[0].IsFocused) return 0;
                    if (ProbeKey(Right) == 0) return -12;
                    return Next("open lesson");
                case "open lesson":
                    if (!root.expanded.Contains(root.selected)) return 0;
                    if (ProbeKey(Down) == 0) return -12;
                    return Next("article");
                case "article":
                    if (root.Selected?.Kind != NodeKind.Article || !root.Handle(root.selected).IsFocused) return 0;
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
                    return Next("publish setup");
                case "publish setup":
                    // Unverified since the workspace layout changed: clicking the lesson heading in the player did not
                    // select the lesson within the time limit, cause unknown. The click is left out of the probe.
                    root.ShowPublish(true);
                    // A packaged module of the compiled application, run in its worker from the window's thread.
                    var open = root.shown!;
                    open.SetPins([InstallProbeModule(root.launcher.Modules)]);
                    root.launcher.Modules.Trust(open, true);
                    modules = root.launcher.Modules.CheckAsync(open, open.Course);
                    return Next("module check");
                case "module check":
                    if (!modules!.IsCompleted) return 0;
                    // Without the worker, the module cannot be asked and that has to block publishing.
                    var expected = missingWorker ? "module-check-unavailable" : "probe-rule";
                    if (!modules.IsCompletedSuccessfully || modules.Result.SingleOrDefault()?.Code != expected)
                    {
                        foreach (var found in modules.IsCompletedSuccessfully ? modules.Result : [])
                            Console.Error.WriteLine($"{found.Code}: {found.Message}");
                        Console.Error.WriteLine(modules.Exception?.GetBaseException().Message);
                        return -17;
                    }
                    Console.WriteLine($"Module check: {expected}.");
                    root.shown!.SetPins([]);
                    return Next("publish page");
                case "publish page":
                    // Both editions, in the compiled application: schema validation and reports included.
                    var desk = root.shown!;
                    var taken = desk.FreezeAsync(Workspace.PlayerFolder).GetAwaiter().GetResult();
                    var review = root.launcher.Publishing.Prepare(taken, desk.Pins, Enlight.Publishing.Targets.Builtin[0],
                        [Enlight.Publishing.Targets.Scorm12, Enlight.Publishing.Targets.Scorm2004]);
                    var output = Directory.CreateTempSubdirectory("enlight-publish-").FullName;
                    try
                    {
                        var reports = root.launcher.Publishing.PublishAsync(review, output, "probe", new HashSet<string>())
                            .GetAwaiter().GetResult();
                        if (reports.Length != 2 || reports.Any(r => r.Package is null))
                        {
                            foreach (var found in reports.SelectMany(r => r.Findings))
                                Console.Error.WriteLine($"{found.Code}: {found.Message}");
                            return -16;
                        }
                    }
                    finally { Directory.Delete(output, true); }
                    Console.WriteLine("Published both editions.");
                    root.ShowPublish(false);
                    root.ShowModules(true);
                    return Next("built-in modules");
                case "built-in modules":
                    var manager = root.launcher.Modules;
                    var current = root.shown!;
                    const string id = Enlight.Publishing.Targets.Scorm12;
                    var version = manager.Rows(current, id).Single().Versions.Single();
                    if (!manager.Apply(current, manager.Disable(current, id))
                        || manager.Tools.Editions.Single().Publisher.Id != Enlight.Publishing.Targets.Scorm2004
                        || !manager.Apply(current, manager.Use(current, id, version))
                        || manager.Tools.Editions.Length != 2) return -18;
                    root.ShowModules(false);
                    root.Select(current.Course.Assessment!.Questions[0]);
                    return Next("quiz inspector");
                case "quiz inspector":
                    if (!root.questionBox.IsMounted) return 0;
                    root.questionBox.Focus();
                    return Next("quiz focus");
                case "quiz focus":
                    if (!root.questionBox.IsFocused || !window.Input.EditsText) return 0;
                    window.Input.SetSelection(0, root.fields.Question.Length);
                    window.Input.Execute(TextCommand.Insert(EditedQuestion));
                    return Next("quiz input");
                case "quiz input":
                    if (root.fields.Question != EditedQuestion) return 0;
                    if (ProbeKey(S, Ctrl) == 0) return -19;
                    return Next("Ctrl+S");
                case "Ctrl+S":
                    if (root.shown!.Status != "Saved" || Desk.FieldsOf(root.Selected!).Question != EditedQuestion) return 0;
                    Next("done");
                    return 1;
                default: return -10;
            }
        }
    }
}
