using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Enlight.Plugin.Hosting;
using Enlight.Publishing;
using Enlight.Storage;
using Microsoft.Extensions.Time.Testing;

namespace Enlight.Tests.B01;

public sealed class SnapshotTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("enlight-b01-").FullName;
    private readonly FakeTimeProvider clock = new();
    public void Dispose() => Directory.Delete(root, true);

    private sealed class Immediate : IUiDispatcher
    {
        public void Post(Action action) => action();
    }

    private string Folder => Path.Combine(root, "private-marker-folder.enlight");
    private string Output => Path.Combine(root, "output");

    private static string Player
    {
        get
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);
            while (!File.Exists(Path.Combine(folder!.FullName, "Enlight.slnx"))) folder = folder.Parent;
            return Path.Combine(folder.FullName, "src", "Enlight.Player");
        }
    }

    private Desk Open()
    {
        if (!Directory.Exists(Folder)) Project.Create(Folder, Templates.Starter("Induction")).Dispose();
        return Desk.Open(Folder, new Reactive.Timers(clock, new Immediate()));
    }

    private PublishSource Source(Desk desk, CourseContent? course = null) =>
        new(course ?? desk.Course, desk.Theme, [], Folder, Player);

    private string Picture(string name, byte shade)
    {
        var path = Path.Combine(root, name);
        using var bitmap = new SkiaSharp.SKBitmap(4, 4);
        bitmap.Erase(new SkiaSharp.SKColor(shade, shade, shade));
        using var data = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    // Records everything a publisher can get at, and packages the snapshot as it is.
    private static PublisherContribution Recording(StringBuilder seen) =>
        new("dev.enlight.test.target", "Test 1.0", 1, new(true, true, true, true, false), new(),
            (snapshot, options) => [],
            (job, _) =>
            {
                foreach (var file in job.Snapshot.Files)
                {
                    using var reader = new StreamReader(file.Open(), Encoding.Latin1);
                    seen.AppendLine(file.Path).AppendLine(reader.ReadToEnd());
                }
                seen.Append(JsonSerializer.Serialize(job.Snapshot.Course(), LearnerJson.Default.LearnerCourse))
                    .Append(Encoding.UTF8.GetString(job.Options)).Append(job.Snapshot.SourceSha256);
                return Task.FromResult(new Package(job.Snapshot.Files, "player.html"));
            });

    private static PublishPreset Preset() =>
        new("dev.enlight.test.target", Guid.NewGuid(), 1, "{\"name\":\"own\"}"u8.ToArray());

    // The hash of every file of the project, journal files aside.
    private string Hashes() => string.Join('\n', Directory.GetFiles(Folder, "*", SearchOption.AllDirectories)
        .Where(f => !Path.GetFileName(f).StartsWith("project.sqlite", StringComparison.Ordinal)
            && !f.EndsWith(".lock", StringComparison.Ordinal))
        .Order(StringComparer.Ordinal)
        .Select(f => $"{Path.GetRelativePath(Folder, f)} {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f)))}"));

    private static string Json(CourseContent course) => JsonSerializer.Serialize(course, ProjectJson.Default.CourseContent);

    [Test]
    public async Task Private_and_unused_content_never_reaches_a_publisher_and_the_source_is_unchanged()
    {
        using var desk = Open();
        var block = desk.Children(desk.Children(desk.Pages[0].Id)[0].Id)[0].Id;
        var used = desk.Import(Picture("used.png", 10)).Node!.Value;
        desk.InsertMedia(used, block, "Shown");
        var logo = desk.Import(Picture("logo.png", 90)).Node!.Value;
        desk.SetTheme(new(Logo: logo, LogoAlt: "Acme"));
        var unused = desk.Import(Picture("unused-marker.png", 200)).Node!.Value;

        // A removed node stays in the project's history, and a note in a payload stays in the source.
        var gone = desk.Insert(Insertable.Text, block).Node!.Value;
        desk.Type(Desk.Compose(desk.Find(gone)!, new("deleted-marker", "deleted-marker")).Node!);
        desk.Flush();
        desk.Delete(gone);
        var question = desk.Course.Nodes.Single(n => n.Activity?.ModuleId == Templates.QuizModule);
        desk.Type(question with
        {
            Activity = question.Activity! with
            {
                Payload = """{"question":"Which?","choices":["a","b"],"correct":[0],"authorNote":"note-marker"}"""u8.ToArray()
            }
        });
        desk.Flush();

        // The note is really in the source, so its absence below means something.
        await Assert.That(Encoding.UTF8.GetString(desk.Find(question.Id)!.Activity!.Payload)).Contains("note-marker");
        var (before, hashes) = (Json(desk.Course), Hashes());

        var taken = await Snapshot.TakeAsync(Source(desk));
        await Assert.That(taken.Findings.Where(f => f.Severity == FindingSeverity.Error)).IsEmpty();
        var seen = new StringBuilder();
        var built = (await Publisher.PublishAsync(new(taken.Snapshot!, taken.Findings, [],
            [new(Recording(seen), "1.0.0", Preset(), "package.zip")], Output, new HashSet<string>()), clock)).Single();
        await Assert.That(built.Findings).IsEmpty();
        await Assert.That(built.Package).IsNotNull();

        var everything = seen.ToString();
        foreach (var marker in new[] { "note-marker", "deleted-marker", "private-marker-folder", "authorNote", "unused-marker" })
            await Assert.That(everything).DoesNotContain(marker);

        // Only what the course shows, and its logo, out of three files.
        var assets = taken.Snapshot!.Files.Where(f => f.Path.StartsWith("assets/", StringComparison.Ordinal))
            .Select(f => f.Sha256).Order().ToArray();
        await Assert.That(assets).IsEquivalentTo(new[] { desk.FindAsset(used)!.Sha256, desk.FindAsset(logo)!.Sha256 }
            .Order().ToArray());
        await Assert.That(everything).DoesNotContain(desk.FindAsset(unused)!.Sha256);

        var paths = taken.Snapshot.Files.Select(f => f.Path).ToArray();
        await Assert.That(paths).Contains("player.html").And.Contains("dist/player.js").And.Contains("player.css")
            .And.Contains("theme.json").And.Contains("course.json");
        await Assert.That(paths.Where(p => p.StartsWith("preview", StringComparison.Ordinal)
            || p.StartsWith("dist/preview/", StringComparison.Ordinal))).IsEmpty();

        await Assert.That(Json(desk.Course)).IsEqualTo(before);
        await Assert.That(Hashes()).IsEqualTo(hashes);
        var again = await Snapshot.TakeAsync(Source(desk));
        await Assert.That(again.Snapshot!.SourceSha256).IsEqualTo(taken.Snapshot.SourceSha256);
    }

    [Test]
    public async Task An_installed_activity_travels_with_its_code_and_declared_fields_only()
    {
        var sample = Checklist.Install(root);
        var taken = await sample.Take();
        await Assert.That(taken.Findings.Where(f => f.Severity == FindingSeverity.Error)).IsEmpty();

        var files = taken.Snapshot!.Files.ToDictionary(f => f.Path, f =>
        {
            using var reader = new StreamReader(f.Open(), Encoding.UTF8);
            return reader.ReadToEnd();
        });
        var id = Checklist.Id;
        await Assert.That(files[$"modules/{id}.js"]).Contains("enlightComponent(");
        await Assert.That(files["modules/index.json"]).IsEqualTo($$"""[{"id":"{{id}}","maxState":200}]""");
        await Assert.That(files["modules/NOTICES.txt"]).Contains("Checklist 1.0.0").And.Contains("License: MIT");
        await Assert.That(taken.Snapshot.Course().Nodes.Single(n => n.Id == sample.Node).Activity!.Data.GetRawText())
            .IsEqualTo("""{"items":["Wear a helmet","Check the forklift"]}""");
        // Neither the undeclared property nor the module's editor code.
        var everything = string.Join('\n', files.Values);
        await Assert.That(everything).DoesNotContain(Checklist.Private).And.DoesNotContain("authorNote")
            .And.DoesNotContain("enlight.validator");
    }

    [Test]
    public async Task A_module_that_may_not_be_delivered_blocks_publishing_at_its_activity()
    {
        var sample = Checklist.Install(root);
        await Assert.That(sample.Modules().Length).IsEqualTo(1);

        async Task Blocked(Preparation taken)
        {
            await Assert.That(taken.Snapshot).IsNull();
            var finding = taken.Findings.Single(f => f.Severity == FindingSeverity.Error);
            await Assert.That((finding.Code, finding.NodeId)).IsEqualTo(("module-unavailable", (Guid?)sample.Node));
        }

        // Turned off in the course, safe mode, blocked here, no longer the publisher's, or not trusted.
        await Assert.That(PlayerModules.Of(sample.Plan([sample.Pins[0] with { Enabled = false }]), sample.Device)).IsEmpty();
        await Assert.That(PlayerModules.Of(sample.Plan(safeMode: true), sample.Device)).IsEmpty();
        var plan = sample.Plan();
        sample.Device.Deny(Checklist.Id);
        await Assert.That(PlayerModules.Of(plan, sample.Device)).IsEmpty();
        sample.Device.Allow(Checklist.Id);
        sample.Device.Distrust(root, sample.Course.Header.Id, sample.Pins);
        await Assert.That(sample.Modules()).IsEmpty();
        await Blocked(await sample.Take());
        sample.Device.Trust(root, sample.Course.Header.Id, sample.Pins);

        // A version of the data that the module does not declare, and a payload without what it declares.
        CourseContent With(Func<Activity, Activity> change) => sample.Course with
        {
            Nodes = [.. sample.Course.Nodes.Select(n => n.Id == sample.Node ? n with { Activity = change(n.Activity!) } : n)],
        };
        await Blocked(await sample.Take(course: With(a => a with { SchemaVersion = 2 })));
        await Blocked(await sample.Take(course: With(a => a with { Payload = """{"items":[1]}"""u8.ToArray() })));
    }

    [Test]
    public async Task A_snapshot_stays_as_it_was_taken()
    {
        using var desk = Open();
        var course = desk.Course;
        var taken = (await Snapshot.TakeAsync(Source(desk))).Snapshot!;
        var title = taken.Course().Nodes[0].Title;

        course.Nodes[0] = course.Nodes[0] with { Title = "Changed afterwards" };
        taken.Course().Nodes[0] = taken.Course().Nodes[1];

        await Assert.That(taken.Course().Nodes[0].Title).IsEqualTo(title);
        await Assert.That(taken.Files.All(f => !f.Open().CanWrite)).IsTrue();
    }

    private sealed class Validating(List<string> ran) : IEnlightPlugin
    {
        public ValueTask ActivateAsync(IPluginContext context, CancellationToken cancellation)
        {
            context.Add(new ValidatorContribution("dev.enlight.test.check", _ =>
            {
                ran.Add("validator");
                return [new Finding(FindingSeverity.Error, "house-rule", null, "Not allowed here.", "Change it.")];
            }));
            return ValueTask.CompletedTask;
        }

        public ValueTask DeactivateAsync() => ValueTask.CompletedTask;
    }

    [Test]
    public async Task Every_mandatory_check_runs_and_an_error_gives_no_snapshot()
    {
        using var desk = Open();
        var manifest = new PluginManifest(1, "dev.enlight.test", "Rules", "Enlight", "MIT", "1.0.0", new(1, 1))
        {
            Contributes = [new(ContributionKind.Validator, "dev.enlight.test.check", "House rules")],
        };
        var pins = new[] { new ModulePin(manifest.Id, manifest.Version, new string('0', 64), true) };

        // A locked module that was not asked blocks by itself.
        var unasked = await Snapshot.TakeAsync(Source(desk) with { Pins = pins });
        await Assert.That(unasked.Snapshot).IsNull();
        await Assert.That(unasked.Findings.Select(f => f.Code)).Contains("module-check-unavailable");

        // Its validator runs although nothing opened it, and the built-in activities need no module.
        var ran = new List<string>();
        await using var host = new PluginHost([new(manifest, () => new Validating(ran))], safeMode: false);
        await host.ActivateAsync(manifest.Id);
        var plan = new CourseModulePlan(OpenMode.Trusted, new([new(manifest)], [new(manifest)], []), []);
        var checkedByModule = await Snapshot.TakeAsync(Source(desk) with
        {
            Pins = pins,
            ModuleChecks = course => PublishCheck.RunAsync(plan, host, course),
        });
        await Assert.That(ran).IsEquivalentTo(new[] { "validator" });
        await Assert.That(checkedByModule.Snapshot).IsNull();
        await Assert.That(checkedByModule.Findings.Select(f => f.Code)).IsEquivalentTo(new[] { "house-rule" });

        // The course's own rules: nothing required. A weak colour pair only warns.
        var optional = desk.Course with
        {
            Assessment = null,
            Nodes = [.. desk.Course.Nodes.Select(n => n.Activity is { } a
                ? n with { Activity = a with { Required = false } } : n)],
        };
        var never = await Snapshot.TakeAsync(Source(desk, optional));
        await Assert.That(never.Snapshot).IsNull();
        await Assert.That(never.Findings.Single().Code).IsEqualTo("course-rule");

        var faint = await Snapshot.TakeAsync(Source(desk) with { Theme = new(Text: "#eeeeee") });
        await Assert.That(faint.Snapshot).IsNotNull();
        await Assert.That(faint.Findings.Single().Severity).IsEqualTo(FindingSeverity.Warning);
    }

    [Test]
    public async Task A_changed_or_foreign_file_stops_the_snapshot_without_naming_this_device()
    {
        using var desk = Open();
        var block = desk.Children(desk.Children(desk.Pages[0].Id)[0].Id)[0].Id;
        var picture = desk.Import(Picture("used.png", 10)).Node!.Value;
        desk.InsertMedia(picture, block, "Shown");
        var asset = desk.FindAsset(picture)!;

        var outside = desk.Course with { Assets = [asset with { RelativePath = "../used.png" }] };
        var foreign = await Snapshot.TakeAsync(Source(desk, outside));
        await Assert.That(foreign.Snapshot).IsNull();

        var file = Path.Combine(Folder, asset.RelativePath);
        File.SetAttributes(file, FileAttributes.Normal);
        File.WriteAllText(file, "not the picture");
        var changed = await Snapshot.TakeAsync(Source(desk));
        await Assert.That(changed.Snapshot).IsNull();
        File.Delete(file);
        var missing = await Snapshot.TakeAsync(Source(desk));
        await Assert.That(missing.Snapshot).IsNull();
        await Assert.That(missing.Findings.Single().Message).DoesNotContain(root);
    }
}
