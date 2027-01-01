using System.Text;
using System.Text.Json;
using Enlight.Plugin.Abstractions;
using Enlight.Plugin.Hosting;

namespace Enlight.Tests.H01;

public sealed class PluginTests
{
    private sealed class Sample(Action<IPluginContext>? activate = null) : IEnlightPlugin
    {
        public IPluginContext? Context;
        public int Created;
        public int Deactivated;
        public Task? Hang;

        public async ValueTask ActivateAsync(IPluginContext context, CancellationToken cancellation)
        {
            Context = context;
            activate?.Invoke(context);
            if (Hang is not null)
            {
                await Hang;
            }
        }

        public ValueTask DeactivateAsync()
        {
            Deactivated++;
            return ValueTask.CompletedTask;
        }
    }

    private static PluginManifest Manifest(string id, params ContributionDeclaration[] contributes) =>
        new(1, id, "Sample", "Enlight", "MIT", "1.0.0", new(1, 1)) { Contributes = contributes };

    private static ContributionDeclaration Declare(ContributionKind kind, string id, string? shortcut = null) =>
        new(kind, id, "Title", shortcut);

    private static BundledPlugin Bundle(PluginManifest manifest, Sample sample) =>
        new(manifest, () =>
        {
            sample.Created++;
            return sample;
        });

    private static CommandContribution Command(string id) => new(id, () => { });

    private static Sample Commands(params string[] ids) => new(c =>
    {
        foreach (var id in ids)
        {
            c.Add(Command(id));
        }
    });

    private static Contribution[] EveryKind(string id) =>
    [
        Command(id + ".run"),
        new FieldContribution(id + ".level", FieldKind.Choice, ["low", "high"]),
        new ValidatorContribution(id + ".check", _ => []),
        new ActivityContribution(id, 1, ["acknowledge"], 100, _ => []),
        new ThemeContribution(id + ".plain", "body{}"),
        new NavigationContribution(id + ".tiles", "player/tiles.js"),
        new PublisherContribution(id + ".target", "SCORM 1.2", 1, new(true, true, true, true, false), new(),
            (_, _) => [], (_, _) => Task.FromResult(new Package([], ""))),
    ];

    [Test]
    public async Task Every_kind_registers_together_and_leaves_together()
    {
        const string id = "dev.enlight.all";
        var contributions = EveryKind(id);
        var manifest = Manifest(id, [.. contributions.Select(c => Declare(c.Kind, c.Id))]) with
        {
            Help = [new("About", "Text.")],
        };
        var sample = new Sample(c => Array.ForEach(contributions, c.Add));
        await using var host = new PluginHost([Bundle(manifest, sample)], safeMode: false);

        // What it offers and its help can be read before any of it runs.
        await Assert.That(host.Manifests.Single().Contributes.Length).IsEqualTo(7);
        await Assert.That(sample.Created).IsEqualTo(0);
        await Assert.That(host.Of<Contribution>()).IsEmpty();

        await Assert.That(await host.ActivateAsync(id)).IsTrue();

        await Assert.That(host.Of<Contribution>().Select(r => r.Contribution.Kind).Distinct().Count()).IsEqualTo(7);
        await Assert.That(host.Commands.Single().Declaration.Title).IsEqualTo("Title");
        await Assert.That(host.Of<PublisherContribution>().Single().ModuleId).IsEqualTo(id);
        await Assert.That(host.Help.Single().Topic.Title).IsEqualTo("About");
        await Assert.That(() => sample.Context!.Add(Command(id + ".late"))).Throws<InvalidOperationException>();

        await host.DisableAsync(id);

        await Assert.That(host.Of<Contribution>()).IsEmpty();
        await Assert.That(host.Help).IsEmpty();
        await Assert.That(sample.Context!.Lifetime.IsCancellationRequested).IsTrue();
        await Assert.That(sample.Deactivated).IsEqualTo(1);
    }

    [Test]
    public async Task A_failed_registration_leaves_no_command()
    {
        const string id = "dev.enlight.broken";
        var run = Declare(ContributionKind.Command, id + ".run");
        var more = Declare(ContributionKind.Field, id + ".level");
        Action<IPluginContext>[] failing =
        [
            // Throws after a command.
            c =>
            {
                c.Add(Command(run.Id));
                throw new InvalidOperationException("private text must not be logged");
            },
            // Declares a field that it does not register.
            c => c.Add(Command(run.Id)),
            // Registers what it does not declare.
            c =>
            {
                c.Add(Command(run.Id));
                c.Add(new FieldContribution(more.Id));
                c.Add(Command(id + ".hidden"));
            },
            // Registers one twice.
            c =>
            {
                c.Add(Command(run.Id));
                c.Add(Command(run.Id));
                c.Add(new FieldContribution(more.Id));
            },
            // Makes no sense.
            c =>
            {
                c.Add(Command(run.Id));
                c.Add(new FieldContribution(more.Id, FieldKind.Choice, []));
            },
        ];
        foreach (var activate in failing)
        {
            var sample = new Sample(activate);
            await using var host = new PluginHost([Bundle(Manifest(id, run, more), sample)], safeMode: false);

            await Assert.That(await host.ActivateAsync(id)).IsFalse();

            await Assert.That(host.Commands).IsEmpty();
            await Assert.That(host.Active).IsEmpty();
            await Assert.That(await host.InvokeAsync(run.Id)).IsNotNull();
            await Assert.That(host.Failures.Single().Detail).DoesNotContain("private");
            await Assert.That(sample.Context!.Lifetime.IsCancellationRequested).IsTrue();
            await Assert.That(sample.Deactivated).IsEqualTo(1);
            await Assert.That(() => sample.Context!.Add(Command(run.Id))).Throws<InvalidOperationException>();
        }
    }

    [Test]
    public async Task A_mismatched_event_or_activity_contract_rejects_the_entire_module()
    {
        const string id = "dev.enlight.events";
        var manifest = Manifest(id, Declare(ContributionKind.Command, id + ".run"),
            new(ContributionKind.Listener, id + ".listen", "Listen", On: CourseEvents.CourseOpened),
            new(ContributionKind.Activity, id, "Check", Activity: new(1, ["ack"], 10)));
        var activity = new ActivityContribution(id, 1, ["ack"], 10, _ => []);
        foreach (var (on, registered) in new[]
        {
            (CourseEvents.CourseSaved, activity),
            (CourseEvents.CourseOpened, activity with { SchemaVersion = 2 }),
            (CourseEvents.CourseOpened, activity with { MaxStateCharacters = 11 }),
            (CourseEvents.CourseOpened, activity with { Triggers = ["other"] }),
        })
        {
            var sample = new Sample(context =>
            {
                context.Add(Command(id + ".run"));
                context.Add(new ListenerContribution(id + ".listen", on, _ => { }));
                context.Add(registered);
            });
            await using var host = new PluginHost([Bundle(manifest, sample)], safeMode: false);
            await Assert.That(await host.ActivateAsync(id)).IsFalse();
            await Assert.That(host.Failures.Single().Category).IsEqualTo("contribution");
            await Assert.That(host.Commands).IsEmpty();
            await Assert.That(sample.Deactivated).IsEqualTo(1);
        }
    }

    [Test]
    public async Task Collisions_and_API_ranges_are_refused_before_any_code_runs()
    {
        // The second ID lies inside the namespace of the first, the only way to share a name.
        const string first = "dev.enlight.first", inner = "dev.enlight.first.inner", keys = "dev.enlight.keys";
        var one = Commands(inner + ".run");
        var two = Commands(inner + ".run");
        var three = Commands(keys + ".run");
        var old = new Sample();
        var future = new Sample();
        await using var host = new PluginHost(
            [
                Bundle(Manifest(first, Declare(ContributionKind.Command, inner + ".run", "Ctrl+K")), one),
                Bundle(Manifest(inner, Declare(ContributionKind.Command, inner + ".run")), two),
                Bundle(Manifest(keys, Declare(ContributionKind.Command, keys + ".run", "ctrl+k")), three),
                Bundle(Manifest("dev.enlight.old") with { HostApi = new(2, 3) }, old),
                Bundle(Manifest("dev.enlight.future") with { Dependencies = [new(first, "2.0.0")] }, future),
            ],
            safeMode: false);
        await Assert.That(await host.ActivateAsync(first)).IsTrue();

        foreach (var id in new[] { inner, keys, "dev.enlight.old", "dev.enlight.future", first, "dev.enlight.none" })
        {
            await Assert.That(await host.ActivateAsync(id)).IsFalse();
        }

        await Assert.That((two.Created, three.Created, old.Created, future.Created, one.Created)).IsEqualTo((0, 0, 0, 0, 1));
        await Assert.That(host.Commands.Single().ModuleId).IsEqualTo(first);
        await Assert.That(string.Join(' ', host.Failures.Select(f => f.Category)))
            .IsEqualTo("conflict conflict incompatible incompatible conflict unknown");

        // The names are free again once their owner is off.
        await host.DisableAsync(first);
        await Assert.That(await host.ActivateAsync(inner)).IsTrue();
    }

    [Test]
    public async Task A_starting_module_holds_its_names()
    {
        const string first = "dev.enlight.first", inner = "dev.enlight.first.inner";
        var gate = new TaskCompletionSource();
        var one = Commands(inner + ".run");
        one.Hang = gate.Task;
        var two = Commands(inner + ".run");
        await using var host = new PluginHost(
            [
                Bundle(Manifest(first, Declare(ContributionKind.Command, inner + ".run")), one),
                Bundle(Manifest(inner, Declare(ContributionKind.Command, inner + ".run")), two),
            ],
            safeMode: false);

        var starting = host.ActivateAsync(first);
        await Assert.That(await host.ActivateAsync(inner)).IsFalse();
        await Assert.That(host.Commands).IsEmpty();
        gate.SetResult();

        await Assert.That(await starting).IsTrue();
        await Assert.That(two.Created).IsEqualTo(0);
    }

    [Test]
    public async Task Help_that_is_not_fit_to_show_refuses_the_module_without_activating_it()
    {
        const string id = "dev.enlight.unfit";
        HelpTopic[][] unfit =
        [
            [new("", "Text.")], [new("Two\nlines", "Text.")], [new("Same", "One."), new("Same", "Two.")],
            [new(new string('a', 81), "Text.")], [new("Empty", " ")], [new("Null", "a\0b")],
            [new("Long", new string('a', 50_001))], [.. Enumerable.Range(0, 21).Select(i => new HelpTopic($"T{i}", "Text."))],
        ];
        foreach (var help in unfit)
        {
            var sample = new Sample();
            await using var host = new PluginHost([Bundle(Manifest(id) with { Help = help }, sample)], safeMode: false);

            await Assert.That(await host.ActivateAsync(id)).IsFalse();
            await Assert.That(host.Failures.Single().Category).IsEqualTo("descriptor");
            await Assert.That(sample.Created).IsEqualTo(0);
        }

        // What is changed after the host has taken it is not shown.
        var topics = new HelpTopic[] { new("Fit", "Text.") };
        await using var fit = new PluginHost([Bundle(Manifest(id) with { Help = topics }, new Sample())], safeMode: false);
        topics[0] = new("Later", "Text.");
        await Assert.That(await fit.ActivateAsync(id)).IsTrue();
        await Assert.That(fit.Help.Single().Topic.Title).IsEqualTo("Fit");
    }

    [Test]
    public async Task Safe_mode_leaves_optional_modules_off()
    {
        var sample = new Sample();
        await using var host = new PluginHost(
            [Bundle(Manifest("dev.enlight.extra") with { Optional = true }, sample)], safeMode: true);

        await Assert.That(await host.ActivateAsync("dev.enlight.extra")).IsFalse();

        await Assert.That(sample.Created).IsEqualTo(0);
        await Assert.That(host.Failures.Single().Category).IsEqualTo("safe-mode");
    }

    [Test]
    public async Task A_module_that_does_not_start_or_come_back_in_time_is_dropped()
    {
        const string hangs = "dev.enlight.hangs", slow = "dev.enlight.slow";
        using var release = new ManualResetEventSlim();
        var never = new TaskCompletionSource();
        var stuck = Commands(hangs + ".run");
        stuck.Hang = never.Task;
        var blocking = new Sample(c => c.Add(new CommandContribution(slow + ".run", release.Wait)));
        await using var host = new PluginHost(
            [
                Bundle(Manifest(hangs, Declare(ContributionKind.Command, hangs + ".run")), stuck),
                Bundle(Manifest(slow, Declare(ContributionKind.Command, slow + ".run")), blocking),
            ],
            safeMode: false, activationLimit: TimeSpan.FromMilliseconds(500), workLimit: TimeSpan.FromMilliseconds(200));
        var off = new List<string>();
        host.TurnedOff += off.Add;

        await Assert.That(await host.ActivateAsync(hangs)).IsFalse();
        await Assert.That(host.Commands).IsEmpty();
        await Assert.That(await host.ActivateAsync(slow)).IsTrue();
        await Assert.That(await host.InvokeAsync(slow + ".run")).IsNotNull();

        await Assert.That(host.Active).IsEmpty();
        await Assert.That(off).IsEquivalentTo(new[] { slow });
        never.SetResult();
        release.Set();
    }

    [Test]
    public async Task Failures_in_a_row_turn_a_module_off_and_a_success_between_them_does_not()
    {
        const string id = "dev.enlight.flaky";
        var broken = true;
        var sample = new Sample(c => c.Add(new CommandContribution(id + ".run", () =>
        {
            if (broken)
            {
                throw new InvalidOperationException();
            }
        })));
        await using var host = new PluginHost(
            [Bundle(Manifest(id, Declare(ContributionKind.Command, id + ".run")), sample)], safeMode: false);
        await host.ActivateAsync(id);
        Task<string?> Run() => host.InvokeAsync(id + ".run");

        await Run();
        await Run();
        broken = false;
        await Assert.That(await Run()).IsNull();
        broken = true;
        await Run();
        await Run();
        await Assert.That(host.Active.Count).IsEqualTo(1);
        await Run();

        await Assert.That(host.Active).IsEmpty();
        await Assert.That(host.Failures.Single()).IsEqualTo(
            new PluginFailure(id, "contribution", nameof(InvalidOperationException), 5));

        // Turned on again, it starts with a clean record.
        await Assert.That(await host.ActivateAsync(id)).IsTrue();
        await Assert.That(host.Failures).IsEmpty();
    }

    [Test]
    public async Task A_manifest_is_read_strictly_and_matches_its_schema()
    {
        var manifest = Manifest("dev.enlight.full", Declare(ContributionKind.Command, "dev.enlight.full.run", "Ctrl+K")) with
        {
            Optional = true,
            Help = [new("About", "Text.")],
            Entry = new("editor/main.js", "player/main.js"),
            Dependencies = [new("dev.enlight.base", "1.0.0")],
            Conflicts = ["dev.enlight.other"],
            Permissions = ["files.read"],
            Targets = ["scorm-1.2"],
            DataSchemaVersion = 2,
            Migrations = [new(1, 2)],
        };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(manifest, PluginJson.Default.PluginManifest);
        var json = Encoding.UTF8.GetString(bytes);
        var read = ManifestRules.Parse(bytes);
        await Assert.That(JsonSerializer.SerializeToUtf8Bytes(read, PluginJson.Default.PluginManifest).SequenceEqual(bytes)).IsTrue();

        var least = ManifestRules.Parse("""{"manifestVersion":1,"id":"dev.enlight.least","name":"L","publisher":"E","license":"MIT","version":"0.1.0","hostApi":{"min":1,"max":1}}"""u8);
        await Assert.That((least.Contributes.Length, least.Help.Length, least.Entry.Editor)).IsEqualTo((0, 0, (string?)null));

        string[] wrong =
        [
            "null", "{}", "[",
            json.Replace("\"name\":\"Sample\",", ""),
            json.Replace("\"name\":\"Sample\"", "\"name\":null"),
            json.Replace("\"optional\":true", "\"surprise\":true"),
            json.Replace("\"optional\":true", "\"optional\":true,\"optional\":false"),
            json.Replace("\"conflicts\":[\"dev.enlight.other\"]", "\"conflicts\":[null]"),
            json.Replace("\"manifestVersion\":1", "\"manifestVersion\":2"),
            json.Replace("\"version\":\"1.0.0\",\"hostApi\"", "\"version\":\"1.0\",\"hostApi\""),
            json.Replace("\"min\":1,\"max\":1", "\"min\":2,\"max\":1"),
            json.Replace("dev.enlight.full", "NotReverseDomain"),
            json.Replace("dev.enlight.full.run", "dev.enlight.fuller.run"),
            json.Replace("\"kind\":\"Command\"", "\"kind\":\"Activity\""),
            json.Replace("player/main.js", "../main.js"),
            json.Replace("\"to\":2", "\"to\":3"),
        ];
        foreach (var text in wrong)
        {
            await Assert.That(text).IsNotEqualTo(json);
            await Assert.That(() => ManifestRules.Parse(Encoding.UTF8.GetBytes(text))).Throws<InvalidDataException>();
        }

        // Every property the host reads is in the published schema, and no other.
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "Enlight.slnx")))
        {
            directory = directory.Parent!;
        }

        using var schema = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(
            directory.FullName, "src", "Enlight.Plugin.Abstractions", "plugin-manifest.schema.json")));
        using var written = JsonDocument.Parse(bytes);
        static IEnumerable<string> Names(JsonElement element) => element.EnumerateObject().Select(p => p.Name).Order();
        var properties = schema.RootElement.GetProperty("properties");
        await Assert.That(string.Join(' ', Names(properties))).IsEqualTo(string.Join(' ', Names(written.RootElement)));
        foreach (var name in new[] { "contributes", "help", "dependencies", "migrations" })
        {
            await Assert.That(string.Join(' ', Names(properties.GetProperty(name).GetProperty("items").GetProperty("properties"))))
                .IsEqualTo(string.Join(' ', Names(written.RootElement.GetProperty(name)[0])));
        }

        await Assert.That(string.Join(' ', properties.GetProperty("contributes").GetProperty("items").GetProperty("properties")
            .GetProperty("kind").GetProperty("enum").EnumerateArray().Select(e => e.GetString())))
            .IsEqualTo(string.Join(' ', Enum.GetNames<ContributionKind>()));
    }
}
