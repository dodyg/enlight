using System.IO.Compression;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Enlight.Plugin.Hosting;
using Enlight.Scripting.Hosting;

namespace Enlight.Tests.H03;

[SupportedOSPlatform("windows")]
public sealed class PackagedModuleTests
{
    private const string Id = "dev.enlight.fixture";

    /// <summary>Published by <c>tools/Invoke-Checks.ps1</c>, as the installation ships it.</summary>
    private static string Worker =>
        Environment.GetEnvironmentVariable("ENLIGHT_WORKER") is { } path && File.Exists(path)
            ? path
            : throw new InvalidOperationException("Run these through tools/Invoke-Checks.ps1 -Task H03.");

    private const string Code = """
        enlight.ui.notify("loaded");
        enlight.validator("dev.enlight.fixture.required", ({ activities }) => activities
            .filter((a) => JSON.parse(a.payload).answer === "")
            .map((a) => ({ severity: "Error", code: "empty-answer", nodeId: a.nodeId, message: "No answer.", repair: "Add one." })));
        enlight.activity("dev.enlight.fixture", (a) => a.required ? []
            : [{ severity: "Warning", code: "optional", message: "Not required.", repair: "Require it." }]);
        enlight.command("dev.enlight.fixture.count", () => { enlight.ui.notify("pages " + enlight.course.outline().length); });
        enlight.listener("dev.enlight.fixture.saved", (e) => { enlight.ui.notify("heard " + e.kind); });
        """;

    private static readonly ContributionDeclaration[] Declared =
    [
        new(ContributionKind.Validator, Id + ".required", "Required answers"),
        new(ContributionKind.Activity, Id, "Question", Activity: new(1, ["answered"], 100)),
        new(ContributionKind.Command, Id + ".count", "Count pages"),
        new(ContributionKind.Listener, Id + ".saved", "After saving", On: CourseEvents.CourseSaved),
    ];

    /// <summary>A store with one package, a course that uses it and the settings of one device.</summary>
    private sealed class Fixture : IDisposable
    {
        private readonly ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        private readonly string root = Directory.CreateTempSubdirectory("enlight-h03-").FullName;

        public Guid Project { get; } = Guid.NewGuid();
        public Action<string>? OnNotice { get; set; }
        public List<string> Notes { get; } = [];
        public DeviceModules Device { get; }
        public CourseContent Course { get; }
        public Guid Question { get; } = Guid.NewGuid();
        public string Store => Path.Combine(root, "store");
        public string File_ => Path.Combine(Store, "fixture" + PluginPackages.Extension);
        public ModulePin Pin { get; private set; } = null!;

        public Fixture()
        {
            Device = new(Path.Combine(root, "device.json"));
            Device.TrustPublisher(new("Sample", key.ExportSubjectPublicKeyInfoPem()));
            var page = Guid.NewGuid();
            Course = new(new(Project, 1, "Induction"),
            [
                new(page, Project, NodeKind.Page, "Never opened", 0, [], [], [], null),
                new(Question, page, NodeKind.Component, "Question", 0, [], [], [],
                    new(Id, 1, true, "answered", "{\"answer\":\"\"}"u8.ToArray())),
            ], [], null);
        }

        public void Install(string code = Code, bool signed = true, params string[] permissions)
        {
            var manifest = new PluginManifest(1, Id, "Fixture", "Sample", "MIT", "1.0.0", new(1, 1))
            {
                Contributes = Declared,
                Permissions = permissions,
                Entry = new("editor/main.js"),
            };
            var files = new Dictionary<string, byte[]>
            {
                [PluginPackages.Manifest] = JsonSerializer.SerializeToUtf8Bytes(manifest, PluginJson.Default.PluginManifest),
                ["editor/main.js"] = Encoding.UTF8.GetBytes(code),
            };
            var listing = JsonSerializer.SerializeToUtf8Bytes(
                new PackageChecksums([.. files.Select(f => new PackageFile(
                    f.Key, f.Value.Length, Convert.ToHexStringLower(SHA256.HashData(f.Value))))]),
                PackageJson.Default.PackageChecksums);
            files[PluginPackages.Checksums] = listing;
            if (signed) files[PluginPackages.Signature] = key.SignData(listing, HashAlgorithmName.SHA256);
            Directory.CreateDirectory(Store);
            System.IO.File.Delete(File_);
            using (var zip = ZipFile.Open(File_, ZipArchiveMode.Create))
            {
                foreach (var (name, content) in files)
                {
                    using var entry = zip.CreateEntry(name).Open();
                    entry.Write(content);
                }
            }

            Pin = new(Id, "1.0.0", Convert.ToHexStringLower(SHA256.HashData(listing)), true);
            Device.Trust(root, Project, [Pin]);
        }

        public void Distrust() => Device.Distrust(root, Project, [Pin]);

        public CourseModulePlan Plan(bool release = true) =>
            CourseModules.Plan(root, Project, [Pin], [], Store, Device, release);

        public SigningPolicy Policy(bool release = true) =>
            new(Device.Rules.Publishers, Device.Rules.DeveloperMode, release);

        public Task<PluginHost> Start(CourseModulePlan plan, string? worker = null) => CourseModules.StartAsync(
            plan, [], PackagedModules.Over(new(worker ?? Worker, plan, Device, () => Course,
                (_, text) => { lock (Notes) Notes.Add(text); OnNotice?.Invoke(text); })));

        public void Dispose()
        {
            key.Dispose();
            Directory.Delete(root, true);
        }
    }

    private static string Codes(IEnumerable<Finding> findings) => string.Join(' ', findings.Select(f => f.Code).Order());

    [Test]
    public async Task An_unopened_required_validator_runs_on_publish()
    {
        using var fixture = new Fixture();
        fixture.Install();
        var plan = fixture.Plan();
        await using var host = await fixture.Start(plan);

        // Registered from the manifest: nothing of the package has run.
        await Assert.That(host.Active).IsEquivalentTo([Id]);
        await Assert.That(fixture.Notes).IsEmpty();

        var findings = await PublishCheck.RunAsync(plan, host, fixture.Course);
        await Assert.That(Codes(findings)).IsEqualTo("empty-answer");
        await Assert.That(findings.Single().NodeId).IsEqualTo(fixture.Question);
        await Assert.That(host.Failures).IsEmpty();

        fixture.Notes.Clear();
        await host.Raise(new(CourseEvents.CourseOpened));
        await Assert.That(fixture.Notes).IsEmpty();
        await host.Raise(new(CourseEvents.CourseSaved));
        await Assert.That(fixture.Notes).Contains("heard courseSaved");

        // Turned off, its checks are missing and publishing is told so.
        await host.DisableAsync(Id);
        await Assert.That(Codes(await PublishCheck.RunAsync(plan, host, fixture.Course)))
            .IsEqualTo("module-check-unavailable module-check-unavailable");
    }

    [Test]
    public async Task Only_approved_permissions_are_brokered_and_a_revocation_takes_effect()
    {
        using var fixture = new Fixture();
        fixture.Install(permissions: PackagedModules.ReadCourse);
        var plan = fixture.Plan();
        await using var host = await fixture.Start(plan);
        var count = Id + ".count";

        await Assert.That(await host.InvokeAsync(count)).Contains("Approve course.read");
        await Assert.That(Codes(await PublishCheck.RunAsync(plan, host, fixture.Course))).Contains("module-not-approved");
        await Assert.That(fixture.Notes).IsEmpty();

        // Another project's approval does not count.
        fixture.Device.Approve(Guid.NewGuid(), fixture.Pin.Sha256, PackagedModules.ReadCourse);
        await Assert.That(await host.InvokeAsync(count)).IsNotNull();
        fixture.Device.Approve(fixture.Project, fixture.Pin.Sha256, PackagedModules.ReadCourse);
        await Assert.That(await host.InvokeAsync(count)).IsNull();
        await Assert.That(fixture.Notes).Contains("pages 2");

        fixture.Device.Revoke(fixture.Project, fixture.Pin.Sha256, PackagedModules.ReadCourse);
        await Assert.That(await host.InvokeAsync(count)).IsNotNull();

        // Without declaring it the request is refused while the module runs.
        fixture.Install();
        await using var undeclared = await fixture.Start(fixture.Plan());
        fixture.Notes.Clear();
        await Assert.That(await undeclared.InvokeAsync(count)).IsEqualTo("The command failed.");
        await Assert.That(fixture.Notes).IsEquivalentTo(["loaded"]);

        // A permission the host does not have keeps the module out.
        fixture.Install(permissions: "network");
        var greedy = fixture.Plan();
        await using var refused = await fixture.Start(greedy);
        await Assert.That(refused.Active).IsEmpty();
        await Assert.That(Codes(await PublishCheck.RunAsync(greedy, refused, fixture.Course)))
            .Contains("module-check-unavailable");
    }

    [Test]
    public async Task Open_proxies_observe_device_and_course_revocations_before_running_code()
    {
        using var fixture = new Fixture();
        fixture.Install(permissions: PackagedModules.ReadCourse);
        fixture.Device.Approve(fixture.Project, fixture.Pin.Sha256, PackagedModules.ReadCourse);
        await using var host = await fixture.Start(fixture.Plan());
        const string command = Id + ".count";
        fixture.Device.Deny(Id);
        await Assert.That(await host.InvokeAsync(command)).IsNotNull();
        fixture.Device.Allow(Id);
        var key = fixture.Device.Rules.Publishers.Single();
        fixture.Device.RemovePublisher(key);
        await Assert.That(await host.InvokeAsync(command)).IsNotNull();
        await Assert.That(fixture.Notes).IsEmpty();
        fixture.Device.TrustPublisher(key);
        await Assert.That(await host.InvokeAsync(command)).IsNull();
        fixture.Notes.Clear();
        fixture.Distrust();
        await Assert.That(await host.InvokeAsync(command)).IsEqualTo(CourseModulePlan.Untrusted);
        await Assert.That(fixture.Notes).IsEmpty();
    }

    [Test]
    public async Task Revoking_access_during_a_worker_call_blocks_further_requests_and_results()
    {
        using var fixture = new Fixture();
        fixture.Install(permissions: PackagedModules.ReadCourse);
        fixture.Device.Approve(fixture.Project, fixture.Pin.Sha256, PackagedModules.ReadCourse);
        await using var host = await fixture.Start(fixture.Plan());
        fixture.OnNotice = _ => fixture.Device.Deny(Id);
        await Assert.That(await host.InvokeAsync(Id + ".count")).IsEqualTo("The command failed.");
        await Assert.That(fixture.Notes).IsEquivalentTo(["loaded"]);

        fixture.Device.Allow(Id);
        fixture.OnNotice = text =>
        {
            if (text.StartsWith("pages ", StringComparison.Ordinal)) fixture.Distrust();
        };
        await Assert.That(await host.InvokeAsync(Id + ".count")).IsEqualTo("The command failed.");
        await Assert.That(fixture.Notes).Contains("pages 2");
    }

    [Test]
    public async Task Oversized_messages_hangs_and_failed_containment_end_the_run()
    {
        var limits = new WorkerLimits { MessageCharacters = 4096 };
        string Category(string code, WorkerLimits? with = null, string? worker = null, string argument = "null")
        {
            try
            {
                ModuleWorker.Run(worker ?? Worker, code, "main.js", "command", "x", argument, (_, _) => "null",
                    with ?? limits);
                return "completed";
            }
            catch (ModuleWorkerException error)
            {
                return error.Category;
            }
        }

        const string Register = "enlight.command('x', () => ";
        await Assert.That(Category(Register + "1)")).IsEqualTo("completed");
        await Assert.That(Category(Register + "'x'.repeat(100000))")).IsEqualTo("message");
        await Assert.That(Category(Register + "enlight.ui.notify('x'.repeat(100000)))")).IsEqualTo("message");
        await Assert.That(Category(Register + "1)", argument: '"' + new string('x', 5000) + '"')).IsEqualTo("message");
        await Assert.That(Category(Register + "{ for (;;) { enlight.ui.notify('again'); } })")).IsEqualTo("message");
        await Assert.That(Category(Register + "{ for (;;) {} })")).IsEqualTo("script");
        await Assert.That(Category(Register + "{ for (;;) {} })",
            limits with { Statements = int.MaxValue, Time = TimeSpan.FromSeconds(2) })).IsEqualTo("time-limit");
        await Assert.That(Category(Register + "1)", worker: Worker + ".missing")).IsEqualTo("containment");
        await Assert.That(Category(Register + "typeof System.IO.File)")).IsEqualTo("script");
        await Assert.That(Category(Register + "1)")).IsEqualTo("completed");
    }

    [Test]
    public async Task Release_builds_run_no_unsigned_or_changed_code()
    {
        using var fixture = new Fixture();
        fixture.Device.SetDeveloperMode(true);
        fixture.Install(signed: false);

        var release = fixture.Plan();
        await using var none = await fixture.Start(release);
        await Assert.That(none.Active).IsEmpty();
        await Assert.That(release.Resolution.Problems.Single().Category).IsEqualTo("signature");
        await Assert.That(Codes(await PublishCheck.RunAsync(release, none, fixture.Course)))
            .Contains("module-check-unavailable");

        // Resolved while developing, it is still not read for a release build.
        var found = fixture.Plan(release: false).Resolution.Order.Single().Package!;
        await Assert.That(() => PluginPackages.ReadText(found, "editor/main.js", fixture.Policy()))
            .Throws<InvalidDataException>();

        // Changed after it was resolved, it is not run.
        fixture.Install();
        var plan = fixture.Plan();
        await using var host = await fixture.Start(plan);
        fixture.Install(Code + "\nenlight.ui.notify('changed');");
        await Assert.That(await host.InvokeAsync(Id + ".count")).IsEqualTo("The command failed.");
        await Assert.That(fixture.Notes).IsEmpty();
    }

    [Test]
    public async Task A_failing_listener_is_turned_off_without_stopping_another()
    {
        const string Bad = "dev.enlight.bad", Good = "dev.enlight.good";
        var heard = new List<Guid?>();
        BundledPlugin Module(string id, Action<CourseEvent> handle) => new(
            new(1, id, "Sample", "Enlight", "MIT", "1.0.0", new(1, 1))
            {
                Contributes = [new(ContributionKind.Listener, id + ".saved", "Saved", On: CourseEvents.CourseSaved)],
            },
            () => new Listening(new ListenerContribution(id + ".saved", CourseEvents.CourseSaved, handle)));

        await using var host = new PluginHost(
        [
            Module(Bad, _ => throw new InvalidOperationException("private text")),
            Module(Good, e => { lock (heard) heard.Add(e.NodeId); }),
        ], safeMode: false);
        await host.ActivateAsync(Bad);
        await host.ActivateAsync(Good);

        var nodes = Enumerable.Range(0, PluginHost.Patience + 1).Select(_ => (Guid?)Guid.NewGuid()).ToArray();
        foreach (var node in nodes)
        {
            await host.Raise(new(CourseEvents.CourseSaved, node));
        }

        await Assert.That(heard).IsEquivalentTo(nodes);
        await Assert.That(host.Active).IsEquivalentTo([Good]);
        await Assert.That(host.Failures.Single().Count).IsEqualTo(PluginHost.Patience);
        await Assert.That(host.Failures.Single().Detail).DoesNotContain("private");
    }

    private sealed class Listening(Contribution contribution) : IEnlightPlugin
    {
        public ValueTask ActivateAsync(IPluginContext context, CancellationToken cancellation)
        {
            context.Add(contribution);
            return ValueTask.CompletedTask;
        }

        public ValueTask DeactivateAsync() => ValueTask.CompletedTask;
    }
}
