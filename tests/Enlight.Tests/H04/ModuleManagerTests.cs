using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Enlight.Plugin.Hosting;
using Enlight.Storage;
using Microsoft.Extensions.Time.Testing;

namespace Enlight.Tests.H04;

// Drives the module manager behind the window, with the sample module of the SDK. No window or chooser.
public sealed class ModuleManagerTests : IDisposable
{
    private const string Sample = "dev.enlight.sample.checklist";
    private const string Extra = "dev.enlight.sample.extra";
    private const string Payload = """{ "items": ["Helmet", "Gloves",   "Helmet"], "unknown": "kept é" }""";

    private readonly string root = Directory.CreateTempSubdirectory("enlight-h04-").FullName;
    private readonly ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly Picker picker = new();
    private readonly FakeTimeProvider clock = new();

    public void Dispose()
    {
        key.Dispose();
        Directory.Delete(root, true);
    }

    private sealed class Immediate : IUiDispatcher
    {
        public void Post(Action action) => action();
    }

    private sealed class Picker : IPicker
    {
        public Queue<string?> Answers { get; } = new();
        private Task<string?> Next() => Task.FromResult(Answers.Dequeue());
        public Task<string?> FolderAsync(string title) => Next();
        public Task<string?> OpenFileAsync(string title, string label, string extensions, string? folder = null) => Next();
        public Task<string?> SaveFileAsync(string title, string suggestedName) => Next();
    }

    private string At(params string[] parts) => Path.Combine([root, .. parts]);

    /// <summary>A package of the sample, or of a module without code that needs it.</summary>
    private string Package(string id, string version, int schema = 1, string? needs = null)
    {
        var source = At("source", $"{id}-{version}");
        Directory.CreateDirectory(Path.Combine(source, "editor"));
        var sample = Path.Combine(AppContext.BaseDirectory, "sdk", "checklist");
        var manifest = JsonNode.Parse(File.ReadAllText(Path.Combine(sample, "manifest.json")))!.AsObject();
        manifest["version"] = version;
        if (id == Sample)
        {
            manifest["contributes"]![0]!["activity"]!["schemaVersion"] = schema;
            if (schema == 2)
            {
                manifest["dataSchemaVersion"] = 2;
                manifest["migrations"] = new JsonArray(new JsonObject { ["from"] = 1, ["to"] = 2 });
            }
            File.Copy(Path.Combine(sample, "editor", "main.js"), Path.Combine(source, "editor", "main.js"), true);
            Directory.CreateDirectory(Path.Combine(source, "player"));
            File.Copy(Path.Combine(sample, "player", "main.js"), Path.Combine(source, "player", "main.js"), true);
        }
        else
        {
            manifest["id"] = id;
            manifest["name"] = "Extra";
            manifest["contributes"] = new JsonArray();
            manifest.Remove("entry");
            manifest.Remove("permissions");
            manifest["dependencies"] = new JsonArray(new JsonObject { ["id"] = Sample, ["version"] = needs });
        }

        File.WriteAllText(Path.Combine(source, "manifest.json"), manifest.ToJsonString());
        var file = At($"{id}-{version}.enlplugin");
        ModuleStore.Pack(source, file, listing => key.SignData(listing, HashAlgorithmName.SHA256));
        return file;
    }

    private Launcher Device() =>
        new(At("device"), picker, new Reactive.Timers(clock, new Immediate()), clock);

    private static CourseContent Course(string name)
    {
        var (course, page, article, block) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        return new(new(course, 0, name),
        [
            new(page, course, NodeKind.Page, "Safety", 0, [], [], [], null),
            new(article, page, NodeKind.Article, "Article", 0, [], [], [], null),
            new(block, article, NodeKind.Block, "Block", 0, [], [], [], null),
            new(Guid.NewGuid(), block, NodeKind.Component, "Before you start", 0, [], [], [],
                new(Sample, 1, true, "completed", System.Text.Encoding.UTF8.GetBytes(Payload))),
        ], [], null);
    }

    private static CourseNode Checklist(CourseContent course) => course.Nodes.Single(n => n.Activity is not null);

    private async Task<Desk> NewCourse(Launcher launcher)
    {
        launcher.Modules.Device.TrustPublisher(new("Sample", key.ExportSubjectPublicKeyInfoPem()));
        picker.Answers.Enqueue(root);
        launcher.Name = "Induction";
        await launcher.CreateAsync(Course);
        return launcher.Desk!;
    }

    private async Task Install(Launcher launcher, string file)
    {
        picker.Answers.Enqueue(file);
        await launcher.InstallModuleAsync();
        await Assert.That(launcher.Message).StartsWith("Installed");
    }

    private static void Apply(ModuleDesk modules, Desk desk, ModuleChange change)
    {
        if (!modules.Apply(desk, change))
        {
            throw new InvalidOperationException(change.Blocked ?? "The change was not applied.");
        }
    }

    private static string Lock(Desk desk) => string.Join(' ', desk.Pins.Select(p =>
        $"{p.ModuleId[(p.ModuleId.LastIndexOf('.') + 1)..]}:{p.Version}:{(p.Enabled ? "on" : "off")}"));

    [Test]
    public async Task New_course_defaults_survive_restart_and_do_not_change_existing_or_imported_courses()
    {
        using var first = Device();
        picker.Answers.Enqueue(root);
        await first.CreateAsync(Templates.Blank);
        var original = first.Desk!.Folder;
        first.Modules.Device.SetNewCourseDefault(DesktopModules.Media, false);
        await Assert.That(first.Modules.Tools.Active(DesktopModules.Media)).IsTrue();
        first.Close();

        using var launcher = Device();
        var modules = launcher.Modules;
        await Assert.That(modules.NewCoursePins().Single().ModuleId).IsEqualTo(DesktopModules.Media);
        var publisher = modules.Tools.Registry.First(p => p.Manifest.Targets.Length > 0).Manifest.Id;
        modules.Device.SetNewCourseDefault(publisher, false);
        modules.Device.SetNewCourseDefault(DesktopModules.Media, true);
        modules.Device.Deny(DesktopModules.Appearance);
        foreach (var starter in new[] { false, true })
        {
            launcher.Name = starter ? "Starter" : "Blank";
            picker.Answers.Enqueue(root);
            await launcher.CreateAsync(starter ? Templates.Starter : Templates.Blank);
            var desk = launcher.Desk!;
            var pin = desk.Pins.Single();
            await Assert.That(pin.ModuleId).IsEqualTo(publisher);
            await Assert.That(pin.Enabled).IsFalse();
            await Assert.That(modules.Tools.Active(DesktopModules.Media)).IsTrue();
            await Assert.That(modules.Tools.Active(DesktopModules.Appearance)).IsFalse();
            await Assert.That(launcher.Publishing.Editions.Count).IsEqualTo(Desk.Editions().Length - 1);
            if (starter) desk.Export(At("copy.enlight.zip"));
            launcher.Close();
        }

        modules.Device.ResetNewCourseDefaults();
        await Assert.That(modules.NewCoursePins()).IsEmpty();
        await Assert.That(modules.Device.Rules.Denied).Contains(DesktopModules.Appearance);
        modules.SetBlocked(null, DesktopModules.Appearance, false);
        picker.Answers.Enqueue(At("copy.enlight.zip"));
        picker.Answers.Enqueue(root);
        await launcher.ImportAsync();
        await Assert.That(modules.Tools.Active(publisher)).IsFalse();
        await Assert.That(modules.Tools.Active(DesktopModules.Appearance)).IsTrue();
        launcher.Close();
        modules.Device.SetNewCourseDefault(DesktopModules.Media, false);
        launcher.Open(original);
        await Assert.That(launcher.Desk!.Pins).IsEmpty();
        await Assert.That(modules.Tools.Active(DesktopModules.Media)).IsTrue();
    }

    [Test]
    public async Task Built_in_tools_can_all_be_disabled_and_restored_without_changing_content()
    {
        using var launcher = Device();
        var modules = launcher.Modules;
        var tools = modules.Tools;
        picker.Answers.Enqueue(root);
        await launcher.CreateAsync(Templates.Starter);
        var desk = launcher.Desk!;
        var folder = desk.Folder;
        var before = JsonSerializer.Serialize(desk.Course, ProjectJson.Default.CourseContent);
        var builtins = modules.Rows(desk);
        await Assert.That(builtins.Length).IsEqualTo(tools.Registry.Length);
        var commands = tools.Commands.Count;
        await Assert.That(builtins.All(row => tools.Active(row.Id))).IsTrue();
        await Assert.That(desk.Pins).IsEmpty();
        await Assert.That(launcher.Publishing.Editions.Count).IsEqualTo(Desk.Editions().Length);
        string? requested = null;
        tools.Requested += id => requested = id;
        tools.Commands.Single(c => c.Declaration.Id == DesktopModules.Image).Contribution.Execute();
        await Assert.That(requested).IsEqualTo(DesktopModules.Image);

        foreach (var row in builtins)
        {
            var proposal = modules.Disable(desk, row.Id);
            await Assert.That(tools.Active(row.Id)).IsTrue();
            if (tools.Editions.Any(e => e.Publisher.Id == row.Id))
                await Assert.That(proposal.LostTargets.Single()).IsEqualTo(row.Name);
            Apply(modules, desk, proposal);
            await Assert.That(tools.Active(row.Id)).IsFalse();
        }
        desk.Save();
        launcher.Close();
        launcher.Open(folder);
        desk = launcher.Desk!;
        await Assert.That(tools.Commands.Count).IsEqualTo(0);
        await Assert.That(launcher.Publishing.Editions.Count).IsEqualTo(0);
        await Assert.That(JsonSerializer.Serialize(desk.Course, ProjectJson.Default.CourseContent)).IsEqualTo(before);
        foreach (var row in builtins) Apply(modules, desk, modules.Use(desk, row.Id, row.Versions.Single()));
        await Assert.That(tools.Commands.Count).IsEqualTo(commands);
        await Assert.That(launcher.Publishing.Editions.Count).IsEqualTo(Desk.Editions().Length);
        await Assert.That(modules.IsTrusted(desk)).IsFalse();
        await Assert.That(await modules.CheckAsync(desk, desk.Course)).IsEmpty();
    }

    [Test]
    public async Task Device_denial_overrides_course_tools_and_never_grants_package_trust()
    {
        using var launcher = Device();
        var desk = await NewCourse(launcher);
        var modules = launcher.Modules;
        await Install(launcher, Package(Sample, "1.0.0"));
        Apply(modules, desk, modules.Use(desk, Sample, "1.0.0"));
        picker.Answers.Enqueue(Package(DesktopModules.Media, "2.0.0", needs: "^1.0.0"));
        await launcher.InstallModuleAsync();
        await Assert.That(launcher.Message).Contains("built-in module");
        await Assert.That(modules.Store.Discover(modules.Policy).Packages.Length).IsEqualTo(1);
        var publisher = modules.Tools.Editions.First().Publisher.Id;
        modules.SetBlocked(desk, publisher, true);
        await Assert.That(launcher.Publishing.Editions.Any(e => e.Publisher.Id == publisher)).IsFalse();
        Apply(modules, desk, modules.Disable(desk, DesktopModules.Media));
        await Assert.That(modules.Tools.Commands.Any(c => c.ModuleId == DesktopModules.Media)).IsFalse();
        await Assert.That(modules.Tools.Active(DesktopModules.Templates)).IsTrue();
        await Assert.That(modules.IsTrusted(desk)).IsFalse();
        var folder = desk.Folder;
        launcher.Close();
        using var reopened = Device();
        reopened.Open(folder);
        await Assert.That(reopened.Modules.Tools.Active(publisher)).IsFalse();
        reopened.Modules.SetBlocked(reopened.Desk, publisher, false);
        await Assert.That(reopened.Modules.Tools.Active(publisher)).IsTrue();
        await Assert.That(reopened.Modules.Tools.Active(DesktopModules.Media)).IsFalse();
        await Assert.That(reopened.Modules.IsTrusted(reopened.Desk!)).IsFalse();
    }

    [Test]
    public async Task Install_disable_cascade_upgrade_cancel_rollback_and_uninstall()
    {
        using var launcher = Device();
        var desk = await NewCourse(launcher);
        var modules = launcher.Modules;
        await Install(launcher, Package(Sample, "1.0.0"));
        await Install(launcher, Package(Extra, "1.0.0", needs: "^1.0.0"));
        // Installing chooses nothing for a course.
        await Assert.That(desk.Pins).IsEmpty();

        // Turning on brings what is needed.
        Apply(modules, desk, modules.Use(desk, Extra, "1.0.0"));
        await Assert.That(Lock(desk)).IsEqualTo("checklist:1.0.0:on extra:1.0.0:on");
        modules.Trust(desk, true);

        // Shown and left is cancelled.
        var disable = modules.Disable(desk, Sample);
        await Assert.That(disable.Modules).IsEquivalentTo([Sample, Extra]);
        await Assert.That(disable.Affected).IsEquivalentTo([Checklist(desk.Course).Id]);
        await Assert.That(Lock(desk)).IsEqualTo("checklist:1.0.0:on extra:1.0.0:on");

        Apply(modules, desk, disable);
        await Assert.That(Lock(desk)).IsEqualTo("checklist:1.0.0:off extra:1.0.0:off");
        // Made again from an older look at the course, it does nothing.
        await Assert.That(modules.Apply(desk, disable)).IsFalse();
        Apply(modules, desk, modules.Use(desk, Extra, "1.0.0"));
        await Assert.That(Lock(desk)).IsEqualTo("checklist:1.0.0:on extra:1.0.0:on");

        await Install(launcher, Package(Sample, "1.1.0"));
        await Install(launcher, Package(Sample, "2.0.0", schema: 2));
        Apply(modules, desk, modules.Use(desk, Sample, "1.1.0"));
        await Assert.That(Lock(desk)).IsEqualTo("checklist:1.1.0:on extra:1.0.0:on");
        await Assert.That(modules.IsTrusted(desk)).IsTrue();
        // What would break a dependent or could not read the stored data is not offered.
        await Assert.That(modules.Use(desk, Sample, "2.0.0").Blocked).IsNotNull();
        Apply(modules, desk, modules.Disable(desk, Extra));
        await Assert.That(modules.Use(desk, Sample, "2.0.0").Blocked).Contains("cannot read");

        await Assert.That(Lock(desk)).IsEqualTo("checklist:1.1.0:on extra:1.0.0:off");
        Apply(modules, desk, modules.Use(desk, Sample, "1.0.0"));
        await Assert.That(Lock(desk)).IsEqualTo("checklist:1.0.0:on extra:1.0.0:off");

        var row = modules.Rows(desk, "checklist").Single(r => r.Id == Sample);
        await Assert.That(row.Versions).IsEquivalentTo(["2.0.0", "1.1.0", "1.0.0"]);
        await Assert.That(row.Activities).IsEqualTo(1);
        await Assert.That(row.Unapproved).IsEquivalentTo(["course.read"]);

        var old = row.Installed.Single(p => p.Manifest.Version == "1.0.0");
        await Assert.That(ModuleDesk.UsedBy(old, [desk.Folder, At("nowhere")])).IsEquivalentTo([desk.Folder]);
        modules.Store.Uninstall(old);
        await Assert.That(modules.Rows(desk, "checklist").Single(r => r.Id == Sample).State).Contains("not running");
        await Assert.That(Lock(desk)).IsEqualTo("checklist:1.0.0:on extra:1.0.0:off");

        // A second writer of the lock is not there in a course opened for reading.
        var other = Device();
        other.Open(desk.Folder);
        await Assert.That(other.Desk!.ReadOnly).IsTrue();
        await Assert.That(modules.Apply(other.Desk, modules.Disable(other.Desk, Sample))).IsFalse();
        other.Dispose();
    }

    [Test]
    public async Task Installed_commands_follow_trust_grants_and_the_exact_version()
    {
        using var launcher = Device();
        var desk = await NewCourse(launcher);
        var modules = launcher.Modules;
        await Install(launcher, Package(Sample, "1.0.0"));
        Apply(modules, desk, modules.Use(desk, Sample, "1.0.0"));
        modules.Trust(desk, false);
        await Assert.That(modules.Commands(desk)).IsEmpty();
        await Assert.That(modules.Help(desk)).IsEmpty();
        modules.Trust(desk, true);
        var guide = new HelpGuide("modules", modules.Help(desk));
        guide.Search("ticked");
        await Assert.That(guide.Current?.Title).IsEqualTo("Checklist");
        var command = modules.Commands(desk).Single();
        var worker = Environment.GetEnvironmentVariable("ENLIGHT_WORKER");
        await Assert.That(await modules.InvokeAsync(desk, command, worker)).Contains("Approve");
        modules.Device.Approve(desk.Course.Header.Id, command.Digest, PackagedModules.ReadCourse);
        await Assert.That(await modules.InvokeAsync(desk, command, worker)).Contains("The course has 1 components.");
        modules.SafeMode = true;
        await Assert.That(modules.Help(desk)).IsEmpty();
        await Assert.That(modules.Commands(desk)).IsEmpty();
        await Assert.That(await modules.InvokeAsync(desk, command, worker)).Contains("no longer available");
        modules.SafeMode = false;
        await Install(launcher, Package(Sample, "1.1.0"));
        Apply(modules, desk, modules.Use(desk, Sample, "1.1.0"));
        await Assert.That(await modules.InvokeAsync(desk, command, worker)).Contains("no longer available");
        await Assert.That(await modules.InvokeAsync(desk, modules.Commands(desk).Single(), worker)).Contains("Approve");
    }

    [Test]
    public async Task A_missing_module_leaves_its_activity_and_data_alone()
    {
        using var launcher = Device();
        var desk = await NewCourse(launcher);
        var modules = launcher.Modules;
        var file = Package(Sample, "1.0.0");
        await Install(launcher, file);
        Apply(modules, desk, modules.Use(desk, Sample, "1.0.0"));
        var locked = desk.Pins;
        modules.Store.Uninstall(modules.Rows(desk, Sample).Single().Installed.Single());

        var folder = desk.Folder;
        desk.TypeTitle(desk.Pages[0].Id, "Safety first");
        await Assert.That(desk.Save()).IsTrue();
        var archive = At("copy.enlight.zip");
        desk.Export(archive);
        launcher.Close();
        Project.Restore(archive, At("restored.enlight"));

        foreach (var kept in new[] { folder, At("restored.enlight") })
        {
            launcher.Open(kept);
            var activity = Checklist(launcher.Desk!.Course).Activity!;
            await Assert.That(System.Text.Encoding.UTF8.GetString(activity.Payload)).IsEqualTo(Payload);
            await Assert.That(launcher.Desk!.Pins).IsEquivalentTo(locked);
            await Assert.That(modules.Rows(launcher.Desk, Sample).Single().State).Contains("does not have the module");
        }

        await Install(launcher, file);
        launcher.Open(folder);
        modules.Trust(launcher.Desk!, true);
        await Assert.That(modules.Rows(launcher.Desk, Sample).Single().State).IsEqualTo("On, 1.0.0");
    }

    private sealed class Bundled : IEnlightPlugin
    {
        public ValueTask ActivateAsync(IPluginContext context, CancellationToken cancellation)
        {
            static string[] Items(byte[] payload) =>
                [.. JsonDocument.Parse(payload).RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetString()!)];

            context.Add(new ActivityContribution(Sample, 1, ["completed"], 200, activity =>
                Items(activity.Payload) is [_, ..] items && items.All(i => i.Trim().Length > 0)
                    ? []
                    : [new(FindingSeverity.Error, "empty-item", null, "A checklist needs items with text.",
                        "Write every item or remove it.")]));
            context.Add(new ValidatorContribution(Sample + ".items", course =>
                [.. course.Nodes.Where(n => n.Activity?.ModuleId == Sample &&
                        Items(n.Activity.Payload).Distinct().Count() < Items(n.Activity.Payload).Length)
                    .Select(n => new Finding(FindingSeverity.Warning, "repeated-item", n.Id,
                        "An item is listed twice.", "Remove one of them."))]));
            context.Add(new CommandContribution(Sample + ".count", () => { }));
            return ValueTask.CompletedTask;
        }

        public ValueTask DeactivateAsync() => ValueTask.CompletedTask;
    }

    [Test]
    [SupportedOSPlatform("windows")]
    public async Task The_sample_behaves_the_same_bundled_and_installed()
    {
        var worker = Environment.GetEnvironmentVariable("ENLIGHT_WORKER")
            ?? throw new InvalidOperationException("Run these through tools/Invoke-Checks.ps1 -Task H04.");
        var file = Package(Sample, "1.0.0");
        var store = new ModuleStore(At("store"));
        var device = new DeviceModules(At("device.json"));
        device.TrustPublisher(new("Sample", key.ExportSubjectPublicKeyInfoPem()));
        var policy = new SigningPolicy(device.Rules.Publishers, false, true);
        var package = store.Install(file, policy);
        var course = Course("Induction");
        BundledPlugin[] bundled = [new(package.Manifest with { Entry = new() }, () => new Bundled())];

        async Task<string> Check(IReadOnlyList<BundledPlugin> registry, AvailableModule module)
        {
            var id = course.Header.Id;
            ModulePin[] pins = [ModuleChange.Pin(module)];
            device.Trust(root, id, pins);
            var plan = CourseModules.Plan(root, id, pins, registry, module.Package is null ? At("none") : store.Folder,
                device, releaseBuild: true);
            await using var host = await CourseModules.StartAsync(
                plan, registry, PackagedModules.Over(new(worker, plan, device, () => course)));
            device.Approve(id, package.Digest, "course.read");
            var findings = await PublishCheck.RunAsync(plan, host, course);
            await Assert.That(host.Failures).IsEmpty();
            return string.Join('\n', findings.OrderBy(f => f.Code).Select(f => f.ToString()));
        }

        var installed = await Check([], new(package.Manifest, package));
        await Assert.That(installed).Contains("repeated-item");
        await Assert.That(await Check(bundled, new(bundled[0].Manifest))).IsEqualTo(installed);

        // The same folder gives the same bytes before they are signed.
        var source = At("source", $"{Sample}-1.0.0");
        ModuleStore.Pack(source, At("one.enlplugin"));
        ModuleStore.Pack(source, At("two.enlplugin"));
        await Assert.That(File.ReadAllBytes(At("one.enlplugin"))).IsEquivalentTo(File.ReadAllBytes(At("two.enlplugin")));
    }
}
