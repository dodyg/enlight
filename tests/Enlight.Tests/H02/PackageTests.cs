using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Enlight.Plugin.Hosting;
using Enlight.Storage;

namespace Enlight.Tests.H02;

public sealed class PackageTests
{
    [Test]
    public async Task Desktop_safe_mode_pauses_optional_tools_without_changing_the_course()
    {
        using var folder = new Folder();
        var source = folder["course"];
        using (Project.Create(source, Templates.Blank("Workshop"))) { }
        using var desk = Desk.OpenReadOnly(source, "Inspect");
        var modules = new ModuleDesk(folder.Path, releaseBuild: true) { SafeMode = true };
        using var tools = modules.Tools;
        modules.Refresh(desk);
        await Assert.That(tools.Commands).IsEmpty();
        await Assert.That(tools.Editions).IsEmpty();
        await Assert.That(modules.Rows(desk).All(row => row.State.Contains("safe mode"))).IsTrue();
        await Assert.That(modules.NewCoursePins()).IsEmpty();
        modules.SetBlocked(desk, DesktopModules.Media, true);
        modules.SafeMode = false;
        modules.Refresh(desk);
        await Assert.That(tools.Active(DesktopModules.Media)).IsFalse();
        await Assert.That(tools.Active(DesktopModules.Templates)).IsTrue();
        await Assert.That(tools.Editions.Length).IsEqualTo(2);
        await Assert.That(desk.Pins).IsEmpty();
    }

    private sealed class Folder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("enlight-h02-").FullName;
        public string this[string name] => System.IO.Path.Combine(Path, name);
        public void Dispose() => Directory.Delete(Path, true);
    }

    /// <summary>A publisher whose key pair lives only as long as one test.</summary>
    private sealed class Signer : IDisposable
    {
        private readonly ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        public TrustedPublisher Trusted => new("Sample", key.ExportSubjectPublicKeyInfoPem());
        public byte[] Sign(byte[] content) => key.SignData(content, HashAlgorithmName.SHA256);
        public void Dispose() => key.Dispose();
    }

    /// <summary>A module that records when it starts and stops.</summary>
    private sealed class Recorder(string name, List<string> log) : IEnlightPlugin
    {
        public ValueTask ActivateAsync(IPluginContext context, CancellationToken cancellation)
        {
            lock (log) log.Add("+" + name);
            return ValueTask.CompletedTask;
        }

        public ValueTask DeactivateAsync()
        {
            lock (log) log.Add("-" + name);
            return ValueTask.CompletedTask;
        }
    }

    private const string Base = "dev.enlight.base", Quiz = "dev.enlight.quiz", Extra = "dev.enlight.extra";

    private static PluginManifest Manifest(string id, string version = "1.0.0", params PluginDependency[] needs) =>
        new(1, id, "Sample", "Sample", "MIT", version, new(1, 1)) { Dependencies = needs };

    private static byte[] Json(PluginManifest manifest) =>
        JsonSerializer.SerializeToUtf8Bytes(manifest, PluginJson.Default.PluginManifest);

    /// <summary>Writes a package and returns the pin of it.</summary>
    private static ModulePin Package(
        string file, PluginManifest manifest, Signer? signer, Action<Dictionary<string, byte[]>>? afterwards = null)
    {
        var files = new Dictionary<string, byte[]>
        {
            [PluginPackages.Manifest] = Json(manifest),
            ["editor/main.js"] = "throw new Error('must not run')"u8.ToArray(),
        };
        var listing = JsonSerializer.SerializeToUtf8Bytes(
            new PackageChecksums([.. files.Select(f => new PackageFile(
                f.Key, f.Value.Length, Convert.ToHexStringLower(SHA256.HashData(f.Value))))]),
            PackageJson.Default.PackageChecksums);
        files[PluginPackages.Checksums] = listing;
        if (signer is not null) files[PluginPackages.Signature] = signer.Sign(listing);
        afterwards?.Invoke(files);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        using var zip = ZipFile.Open(file, ZipArchiveMode.Create);
        foreach (var (name, content) in files)
        {
            using var entry = zip.CreateEntry(name).Open();
            entry.Write(content);
        }

        return new(manifest.Id, manifest.Version, Convert.ToHexStringLower(SHA256.HashData(listing)), true);
    }

    private static AvailableModule Available(PluginManifest manifest) => new(manifest);

    private static ModulePin Pin(PluginManifest manifest) => new(manifest.Id, manifest.Version, new('0', 64), true);

    [Test]
    public async Task Only_packages_with_matching_checksums_and_a_trusted_signature_are_discovered()
    {
        using var folder = new Folder();
        using var signer = new Signer();
        using var other = new Signer();
        var store = folder["store"];
        string At(string name) => Path.Combine(store, name + PluginPackages.Extension);

        var good = Package(At("good"), Manifest(Base), signer);
        Package(At("changed"), Manifest("dev.enlight.changed"), signer,
            files => files["editor/main.js"] = "changed"u8.ToArray());
        Package(At("added"), Manifest("dev.enlight.added"), signer, files => files["editor/more.js"] = []);
        Package(At("escaping"), Manifest("dev.enlight.escaping"), signer, files => files["../out.js"] = []);
        // The list was changed to fit, so only the signature can tell.
        Package(At("forged"), Manifest("dev.enlight.forged"), other);
        Package(At("unsigned"), Manifest("dev.enlight.unsigned"), null);
        // A trusted key does not speak for another publisher.
        Package(At("posing"), Manifest("dev.enlight.posing") with { Publisher = "Someone else" }, signer);
        await File.WriteAllTextAsync(At("noise"), "not a ZIP");

        var policy = new SigningPolicy([signer.Trusted], DeveloperMode: false, ReleaseBuild: true);
        var (packages, rejected) = PluginPackages.Discover(store, policy);

        await Assert.That(packages.Single().Digest).IsEqualTo(good.Sha256);
        await Assert.That(packages.Single().Signed).IsTrue();
        await Assert.That(string.Join(' ', rejected.Select(r => $"{Path.GetFileNameWithoutExtension(r.Path)}:{r.Category}")))
            .IsEqualTo("added:checksum changed:checksum escaping:invalid forged:signature noise:invalid posing:signature unsigned:signature");

        // A release build takes nothing unsigned, whatever the developer mode says.
        var release = PluginPackages.Discover(store, policy with { DeveloperMode = true }).Packages;
        await Assert.That(release.Length).IsEqualTo(1);
        var development = PluginPackages.Discover(store, policy with { DeveloperMode = true, ReleaseBuild = false }).Packages;
        await Assert.That(string.Join(' ', development.Select(p => $"{p.Manifest.Id}:{p.Signed}").Order()))
            .IsEqualTo("dev.enlight.base:True dev.enlight.posing:False dev.enlight.unsigned:False");

        // A key that is taken away takes its packages with it.
        await Assert.That(PluginPackages.Discover(store, policy with { Keys = [] }).Packages).IsEmpty();
    }

    [Test]
    public async Task Cycles_conflicts_and_missing_modules_are_refused_with_a_trace()
    {
        const string a = "dev.enlight.a", b = "dev.enlight.b", c = "dev.enlight.c", top = "dev.enlight.top";
        PluginManifest[] ring =
        [
            Manifest(top, needs: new PluginDependency(a, "1.0.0")),
            Manifest(a, needs: new PluginDependency(b, "^1.0.0")),
            Manifest(b, "1.4.0", new PluginDependency(c, "1.0.0")),
            Manifest(c, needs: new PluginDependency(a, "1.0.0")),
            Manifest(Base),
        ];
        var looped = ModuleResolver.Resolve(ring.Select(Pin), [.. ring.Select(Available)]);

        await Assert.That(string.Join(' ', looped.Order.Select(m => m.Manifest.Id))).IsEqualTo(Base);
        await Assert.That(string.Join(' ', looped.Problems.Select(p => p.Category))).IsEqualTo("cycle cycle cycle dependency");
        await Assert.That(string.Join(" > ", looped.Problems.Single(p => p.ModuleId == b).Trace))
            .IsEqualTo($"{b} 1.4.0 > {c} 1.0.0 > {a} 1.0.0 > {b} 1.4.0");
        await Assert.That(string.Join(" > ", looped.Problems.Single(p => p.ModuleId == top).Trace))
            .IsEqualTo($"{top} 1.0.0 > {a} 1.0.0 > {b} 1.4.0 > {c} 1.0.0 > {a} 1.0.0");

        PluginManifest[] rivals =
        [
            Manifest(a) with { Conflicts = [b] }, Manifest(b),
            Manifest(top, needs: new PluginDependency(b, "1.0.0")),
        ];
        var conflicting = ModuleResolver.Resolve(rivals.Select(Pin), [.. rivals.Select(Available)]);

        await Assert.That(conflicting.Order).IsEmpty();
        await Assert.That(string.Join(" > ", conflicting.Problems.Single(p => p.ModuleId == top).Trace))
            .IsEqualTo($"{top} 1.0.0 > {b} 1.0.0 > {a} 1.0.0");

        // What the lock leaves out, or locks at another version, is named at the end of the trace.
        PluginManifest[] wanting =
        [
            Manifest(a, needs: new PluginDependency(Base, "^2.0.0")),
            Manifest(b, needs: new PluginDependency(c, "1.0.0")),
            Manifest(Base),
            Manifest(Extra) with { HostApi = new(2, 3) },
        ];
        var unmet = ModuleResolver.Resolve([.. wanting.Select(Pin), Pin(Manifest(Quiz))], [.. wanting.Select(Available)]);

        await Assert.That(string.Join(' ', unmet.Order.Select(m => m.Manifest.Id))).IsEqualTo(Base);
        await Assert.That(string.Join(' ', unmet.Problems.Select(p => p.Category)))
            .IsEqualTo("dependency dependency incompatible missing");
        await Assert.That(unmet.Problems[0].Trace[^1]).IsEqualTo($"{Base} ^2.0.0 (locked 1.0.0)");
        await Assert.That(unmet.Problems[1].Trace[^1]).IsEqualTo($"{c} 1.0.0 (not locked)");

        // Versions compatible with ^ keep the first number that is not zero.
        foreach (var (version, fits) in new[] { ("1.2.0", true), ("1.10.0", true), ("1.1.9", false), ("2.2.0", false), ("1.3.0-rc.1", false) })
        {
            PluginManifest[] pair = [Manifest(a, needs: new PluginDependency(Base, "^1.2.0")), Manifest(Base, version)];
            var resolution = ModuleResolver.Resolve(pair.Select(Pin), [.. pair.Select(Available)]);
            await Assert.That(resolution.Problems.Length == 0).IsEqualTo(fits);
        }

        await Assert.That(ManifestRules.Problem(Manifest(a, needs: new PluginDependency(Base, ">=1.0")))).IsNotNull();
        await Assert.That(ManifestRules.Problem(Manifest(a, needs: new PluginDependency(a, "1.0.0")))).IsNotNull();
    }

    [Test]
    public async Task Dependencies_start_first_and_dependents_stop_first()
    {
        var log = new List<string>();
        BundledPlugin Bundle(PluginManifest manifest) => new(manifest, () => new Recorder(manifest.Id, log));
        BundledPlugin[] registry =
        [
            Bundle(Manifest(Extra, needs: new PluginDependency(Quiz, "1.0.0"))),
            Bundle(Manifest(Quiz, needs: new PluginDependency(Base, "^1.0.0"))),
            Bundle(Manifest(Base)),
            Bundle(Manifest("dev.enlight.rival") with { Conflicts = [Base] }),
        ];
        var host = new PluginHost(registry, safeMode: false);

        await Assert.That(await host.ActivateAsync(Quiz)).IsFalse();
        foreach (var id in new[] { Base, Quiz, Extra }) await Assert.That(await host.ActivateAsync(id)).IsTrue();
        await Assert.That(await host.ActivateAsync("dev.enlight.rival")).IsFalse();
        log.Clear();

        await host.DisableAsync(Base);

        await Assert.That(string.Join(' ', log)).IsEqualTo($"-{Extra} -{Quiz} -{Base}");
        await Assert.That(host.Active).IsEmpty();

        foreach (var id in new[] { Base, Quiz, Extra }) await host.ActivateAsync(id);
        log.Clear();
        await host.DisposeAsync();
        await Assert.That(string.Join(' ', log)).IsEqualTo($"-{Extra} -{Quiz} -{Base}");
    }

    [Test]
    public async Task Two_courses_load_their_own_pinned_versions()
    {
        using var folder = new Folder();
        using var signer = new Signer();
        var store = folder["store"];
        var one = Package(Path.Combine(store, "one.enlplugin"), Manifest(Quiz), signer);
        var two = Package(Path.Combine(store, "two.enlplugin"), Manifest(Quiz, "2.0.0-rc.1"), signer);
        var device = new DeviceModules(folder["device.json"]);
        device.TrustPublisher(signer.Trusted);
        var log = new List<string>();

        async Task<PluginHost> Open(string name, ModulePin pin)
        {
            var course = folder[name];
            var id = Guid.NewGuid();
            using (var project = Project.Create(course, new(new Course(id, 0, name), [], [], null)))
                project.SetPins([pin]);
            var pins = Project.ReadOnly(course).Pins;
            device.Trust(course, id, pins);
            var plan = CourseModules.Plan(course, id, pins, [], store, device, releaseBuild: true);
            await Assert.That(plan.Unavailable(Quiz)).IsNull();
            return await CourseModules.StartAsync(plan, [],
                package => () => new Recorder($"{package.Manifest.Id}@{package.Manifest.Version}", log));
        }

        await using var first = await Open("first", one);
        await using var second = await Open("second", two);

        await Assert.That(string.Join(' ', log)).IsEqualTo($"+{Quiz}@1.0.0 +{Quiz}@2.0.0-rc.1");
        await Assert.That(first.Manifests.Single().Version).IsEqualTo("1.0.0");
        await Assert.That(second.Manifests.Single().Version).IsEqualTo("2.0.0-rc.1");
        await Assert.That((first.Active.Count, second.Active.Count)).IsEqualTo((1, 1));

        // The same version with other content is not what was locked.
        var replaced = one with { Sha256 = new('1', 64) };
        var wrong = CourseModules.Plan(folder["first"], Guid.NewGuid(), [replaced], [], store, device, releaseBuild: true);
        await Assert.That(wrong.Resolution.Problems.Single().Category).IsEqualTo("checksum");
    }

    [Test]
    public async Task An_untrusted_archive_is_inspected_without_running_a_module()
    {
        using var folder = new Folder();
        using var signer = new Signer();
        var store = folder["store"];
        var quiz = Package(Path.Combine(store, "quiz.enlplugin"),
            Manifest(Quiz, needs: new PluginDependency(Base, "1.0.0")) with { Permissions = ["files.read"] }, signer);
        var runs = 0;
        var log = new List<string>();
        var bundledBase = Manifest(Base);
        var bundledExtra = Manifest(Extra) with { Optional = true };
        BundledPlugin[] bundled =
        [
            new(bundledBase, () => { runs++; return new Recorder(Base, log); }),
            new(bundledExtra, () => { runs++; return new Recorder(Extra, log); }),
        ];
        Func<PluginPackage, Func<IEnlightPlugin>?> installed = package => () => { runs++; return new Recorder(Quiz, log); };
        var device = new DeviceModules(folder["device.json"]);
        device.TrustPublisher(signer.Trusted);

        var id = Guid.NewGuid();
        var page = new CourseNode(Guid.NewGuid(), id, NodeKind.Page, "Page", 0, [], [], [], null);
        var article = new CourseNode(Guid.NewGuid(), page.Id, NodeKind.Article, "Article", 0, [], [], [], null);
        var block = new CourseNode(Guid.NewGuid(), article.Id, NodeKind.Block, "Block", 0, [], [], [], null);
        var question = new CourseNode(Guid.NewGuid(), block.Id, NodeKind.Component, "Question", 0, [], [], [],
            new(Quiz, 1, true, "answered", Encoding.UTF8.GetBytes("{\"text\":\"Which exit?\"}")));
        var source = folder["source"];
        using (var project = Project.Create(source, new(new Course(id, 0, "Warehouse"), [page, article, block, question], [], null)))
        {
            project.SetPins([quiz, Pin(bundledBase), Pin(bundledExtra)]);
            device.Trust(source, id, project.Pins);
            project.Archive(folder["course.zip"]);
        }

        // Trust belongs to a folder on this device, so the restored copy has none.
        var restored = folder["restored"];
        Project.Restore(folder["course.zip"], restored);
        var course = Project.ReadOnly(restored);
        CourseModulePlan Plan(bool safeMode = false) =>
            CourseModules.Plan(restored, id, course.Pins, bundled, store, device, releaseBuild: true, safeMode);
        var plan = Plan();
        await using (var restricted = await CourseModules.StartAsync(plan, bundled, installed))
        {
            await Assert.That(await restricted.ActivateAsync(Base)).IsFalse();
        }

        await Assert.That(runs).IsEqualTo(0);
        await Assert.That(plan.Mode).IsEqualTo(OpenMode.Restricted);
        await Assert.That(course.Committed.Nodes.Length).IsEqualTo(4);
        await Assert.That(plan.Resolution.Found.Single(m => m.Manifest.Id == Quiz).Manifest.Permissions.Single()).IsEqualTo("files.read");
        await Assert.That(plan.Unavailable(Quiz)).IsEqualTo(CourseModulePlan.Untrusted);
        await Assert.That(plan.Placeholders(course.Committed).Single().Id).IsEqualTo(question.Id);

        device.Trust(restored, id, course.Pins);
        await using (var safe = await CourseModules.StartAsync(Plan(safeMode: true), bundled, installed))
        {
            await Assert.That(string.Join(' ', safe.Active)).IsEqualTo($"{Base} {Quiz}");
        }

        await Assert.That(Plan(safeMode: true).Unavailable(Extra)).IsNotNull();
        await Assert.That(Plan().Mode).IsEqualTo(OpenMode.Trusted);

        // What the device denies stays off in a trusted course, with everything that needs it.
        device.Deny(Base);
        var denied = Plan();
        runs = 0;
        await using (var host = await CourseModules.StartAsync(denied, bundled, installed))
        {
            await Assert.That(string.Join(' ', host.Active)).IsEqualTo(Extra);
        }

        await Assert.That(runs).IsEqualTo(1);
        await Assert.That(denied.Resolution.Problems.Single(p => p.ModuleId == Quiz).Trace.Length).IsEqualTo(2);
        await Assert.That(denied.Placeholders(course.Committed).Length).IsEqualTo(1);
        device.Allow(Base);

        // A lock that changed has to be trusted again.
        await Assert.That(device.IsTrusted(restored, id, course.Pins)).IsTrue();
        await Assert.That(device.IsTrusted(restored, id, course.Pins[..1])).IsFalse();
        await Assert.That(device.IsTrusted(folder["elsewhere"], id, course.Pins)).IsFalse();

        // A damaged file is not read as no rules.
        await File.WriteAllTextAsync(folder["device.json"], "{}");
        await Assert.That(() => Plan()).Throws<InvalidDataException>();
    }
}
