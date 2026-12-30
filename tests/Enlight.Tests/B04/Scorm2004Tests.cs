using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Enlight.Publishers.Scorm12;
using Enlight.Publishers.Scorm2004;
using Enlight.Publishing;
using Enlight.Storage;
using Microsoft.Playwright;

namespace Enlight.Tests.B04;

public sealed class Scorm2004Tests : IDisposable
{
    private const string Right = "Stop and report it", Wrong = "Step around it through the vehicle lane";
    private readonly string root = Directory.CreateTempSubdirectory("enlight-b04-").FullName;
    public void Dispose() => Directory.Delete(root, true);

    private static PublishTarget Target(PublisherContribution publisher, long? most = null) =>
        new(publisher, "1.0.0", new(publisher.Id, Guid.NewGuid(), 1, "{}"u8.ToArray()), $"{publisher.Id}.zip", most);

    // The starter course, with a text the learner has to mark as done, so that the quiz alone does not complete it.
    private async Task<Preparation> Take()
    {
        var starter = Templates.Starter("Induction");
        var text = starter.Nodes.First(n => n.Activity is not null);
        var folder = Path.Combine(root, $"{Guid.NewGuid():N}.enlight");
        using var project = Project.Create(folder, starter with
        {
            Nodes = [.. starter.Nodes.Select(n => n.Id == text.Id
                ? n with { Activity = n.Activity! with { Required = true, Trigger = "acknowledge" } } : n)],
        });
        return await Snapshot.TakeAsync(new(project.Session.Snapshot(), new(), [], folder, SimulatedLms.Player));
    }

    private async Task<PublishReport[]> Publish(PublishTarget[] targets, params string[] accepted)
    {
        var taken = await Take();
        return await Publisher.PublishAsync(new(taken.Snapshot!, taken.Findings, [], targets,
            Path.Combine(root, "out"), accepted.ToHashSet()), TimeProvider.System);
    }

    private async Task<Dictionary<string, byte[]>> Package()
    {
        var report = (await Publish([Target(Scorm2004Publisher.Create())])).Single();
        await Assert.That(report.Package).IsNotNull();
        using var zip = ZipFile.OpenRead(Path.Combine(root, "out", $"{Scorm2004Publisher.Id}.zip"));
        return zip.Entries.ToDictionary(e => e.FullName, e =>
        {
            using var stream = e.Open();
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            return bytes.ToArray();
        });
    }

    [Test]
    public async Task Built_packages_inspect_clean()
    {
        foreach (var report in await Publish([Target(Scorm12Publisher.Create()), Target(Scorm2004Publisher.Create())]))
        {
            var found = PackageInspection.Inspect(Path.Combine(root, "out", report.Package!.Name));
            await Assert.That(found.Where(i => i.Severity != FindingSeverity.Information).Select(i => i.Message)).IsEmpty();
            await Assert.That(found.Any(i => i.Message.StartsWith("Runtime calls found", StringComparison.Ordinal))).IsTrue();
        }
    }

    [Test]
    public async Task An_installed_activity_completes_and_resumes_in_2004()
    {
        var sample = Checklist.Install(root);
        var (report, files) = await sample.Publish(Scorm2004Publisher.Create());
        await Assert.That(report.Findings).IsEmpty();

        await using var lms = await SimulatedLms.Open(files, "scorm2004");
        await lms.Saved();
        await lms.Answer(Right);
        var activity = lms.Course.FrameLocator($"[data-node='{sample.Node}'] iframe");
        await activity.GetByLabel("Wear a helmet").CheckAsync();
        await lms.Press("Save and exit");
        await lms.Saved("Saved. You can close this window.");
        await Assert.That(await lms.Record("cmi.completion_status")).IsEqualTo("incomplete");

        await lms.Page.EvaluateAsync("() => window.enlightLms.relaunch()");
        await lms.Saved();
        await lms.Go("Marked walkways");
        await Assertions.Expect(activity.GetByLabel("Wear a helmet")).ToBeCheckedAsync();
        await activity.GetByLabel("Check the forklift").CheckAsync();
        await lms.Saved();
        await Assert.That(await lms.Record("cmi.completion_status")).IsEqualTo("completed");
        await Assert.That(await lms.Record("cmi.success_status")).IsEqualTo("passed");
        await Assert.That(lms.Errors).IsEmpty();
    }

    [Test]
    public async Task The_2004_package_is_complete_without_anything_of_1_2()
    {
        // A 1.2 target that fails leaves the 2004 build as it is, and neither publisher uses the other.
        var both = await Publish([Target(Scorm12Publisher.Create(), most: 100), Target(Scorm2004Publisher.Create())]);
        await Assert.That(both[0].Package).IsNull();
        await Assert.That(both[1].Package).IsNotNull();
        await Assert.That(typeof(Scorm2004Publisher).Assembly.GetReferencedAssemblies()
            .Any(a => a.Name!.Contains("Scorm12", StringComparison.Ordinal))).IsFalse();

        var files = await Package();
        string[] schemas = ["adlcp_v1p3.xsd", "imscp_v1p1.xsd", "xml.xsd"];
        await Assert.That(string.Join('|', files.Keys.Where(k => k.EndsWith(".xsd", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal))).IsEqualTo(string.Join('|', schemas));
        await Assert.That(files.Keys.Where(k => k.Contains("scorm12")
            || k is "player.html" or "component.html" || k.Contains("simulator") || k.Contains("preview"))).IsEmpty();
        XNamespace cp = "http://www.imsglobal.org/xsd/imscp_v1p1", adl = "http://www.adlnet.org/xsd/adlcp_v1p3";
        var manifest = XDocument.Load(new MemoryStream(files["imsmanifest.xml"])).Root!;
        await Assert.That(manifest.Name).IsEqualTo(cp + "manifest");
        await Assert.That(manifest.Element(cp + "metadata")!.Element(cp + "schemaversion")!.Value)
            .IsEqualTo("2004 4th Edition");
        var resource = manifest.Element(cp + "resources")!.Elements(cp + "resource").Single();
        await Assert.That((string?)resource.Attribute(adl + "scormType")).IsEqualTo("sco");
        await Assert.That((string?)resource.Attribute("href")).IsEqualTo("scorm2004.html");
        await Assert.That(manifest.Descendants().Any(e => e.Name.LocalName is "sequencing" or "completionThreshold"))
            .IsFalse();
        var listed = resource.Elements(cp + "file").Select(f => (string)f.Attribute("href")!);
        await Assert.That(string.Join('|', listed))
            .IsEqualTo(string.Join('|', files.Keys.Where(k => k != "imsmanifest.xml" && !schemas.Contains(k)).Order(StringComparer.Ordinal)));

        // The schemas accept the manifest, and refuse one that breaks them.
        var snapshot = new PublicationSnapshot(Guid.NewGuid(), 0, "", [.. files
            .Where(f => f.Key != "imsmanifest.xml" && !schemas.Contains(f.Key)).Select(f => new SnapshotFile(f.Key, f.Value))]);
        var built = await Scorm2004Publisher.Create().Build(new(snapshot, []), default);
        await Assert.That(PackageRules.Check(built, snapshot)).IsEmpty();
        var good = Encoding.UTF8.GetString(files["imsmanifest.xml"]);
        foreach (var broken in new[]
        {
            good.Replace("scormType=\"sco\"", "scormType=\"page\""),
            good.Replace("<resources>", "<resources><unknown/>"),
        })
        {
            await Assert.That(broken).IsNotEqualTo(good);
            var wrong = built with
            {
                Files = [.. built.Files.Where(f => f.Path != "imsmanifest.xml"),
                    new("imsmanifest.xml", Encoding.UTF8.GetBytes(broken))],
            };
            await Assert.That(PackageRules.Check(wrong, snapshot).Any(f => f.Code == "schema")).IsTrue();
        }
    }

    [Test]
    public async Task Success_stays_unknown_until_the_course_is_complete_and_the_attempt_resumes()
    {
        await using var lms = await SimulatedLms.Open(await Package(), "scorm2004");
        await lms.Saved();
        await Assert.That((await lms.Calls())[0]).IsEqualTo("Initialize -> true");
        await Assert.That(await lms.Record("cmi.completion_status")).IsEqualTo("incomplete");
        await Assert.That(await lms.Record("cmi.success_status")).IsEqualTo("unknown");

        // The quiz passed, with the text still to be marked.
        await lms.Answer(Right);
        await lms.Saved();
        await Assert.That(await lms.Record("cmi.completion_status")).IsEqualTo("incomplete");
        await Assert.That(await lms.Record("cmi.success_status")).IsEqualTo("unknown");
        await Assert.That(await lms.Record("cmi.score.raw")).IsEqualTo("100");
        await Assert.That(await lms.Record("cmi.score.scaled")).IsEqualTo("1");

        await lms.Press("Save and exit");
        await lms.Saved("Saved. You can close this window.");
        await Assert.That(await lms.Record("cmi.exit")).IsEqualTo("suspend");
        await Assert.That(await lms.Record("cmi.session_time")).Matches(@"^PT0H0M\d{1,2}(\.\d{1,2})?S$");
        await Assert.That((await lms.Calls())[^1]).IsEqualTo("Terminate -> true");

        await lms.Page.EvaluateAsync("() => window.enlightLms.relaunch()");
        await lms.Saved();
        await Assert.That(await lms.Record("cmi.entry")).IsEqualTo("resume");
        await lms.Go("Safety equipment");
        await lms.Press("Mark as done");
        await lms.Saved();
        await Assert.That(await lms.Record("cmi.completion_status")).IsEqualTo("completed");
        await Assert.That(await lms.Record("cmi.success_status")).IsEqualTo("passed");
        await lms.Press("Save and exit");
        await Assert.That(await lms.Record("cmi.exit")).IsEqualTo("normal");
        await Assert.That(lms.Errors).IsEmpty();
    }

    [Test]
    public async Task A_refused_commit_or_start_is_said_and_review_records_nothing()
    {
        var files = await Package();
        await using (var alone = await SimulatedLms.Open(files, "scorm2004", direct: true))
            await Assertions.Expect(alone.Page.GetByRole(AriaRole.Alert)).ToContainTextAsync("No learning system was found");

        await using var lms = await SimulatedLms.Open(files, "scorm2004");
        await lms.Saved();
        // An element with no value yet is not an error to the adapter.
        await Assert.That(await lms.Course.Locator("#diagnostics li").CountAsync()).IsEqualTo(0);

        await lms.Press("Mark as done");
        await lms.Page.EvaluateAsync("() => { window.enlightLms.failCommit = true; }");
        await lms.Answer(Wrong);
        await lms.Saved("Progress may not be saved.");
        await Assert.That(await lms.Record("cmi.success_status")).IsEqualTo("unknown");
        await Assertions.Expect(lms.Course.Locator("#diagnostics")).ToContainTextAsync("Commit: error 391");
        await lms.Page.EvaluateAsync("() => { window.enlightLms.failCommit = false; }");
        await lms.Press("Retry");
        await lms.Saved();
        await Assert.That(await lms.Record("cmi.completion_status")).IsEqualTo("completed");
        await Assert.That(await lms.Record("cmi.success_status")).IsEqualTo("failed");
        await Assert.That(await lms.Record("cmi.score.scaled")).IsEqualTo("0");

        await lms.Press("Save and exit");
        await lms.Page.EvaluateAsync("() => { window.enlightLms.failInitialize = true; window.enlightLms.relaunch(); }");
        await Assertions.Expect(lms.Course.Locator("#problem")).ToContainTextAsync("refused to start tracking");
        await lms.Page.EvaluateAsync("() => { window.enlightLms.failInitialize = false; }");
        await lms.Press("Retry");
        await lms.Saved();

        await lms.Page.EvaluateAsync("() => { window.enlightLms.record['cmi.mode'] = 'review'; "
            + "window.enlightLms.relaunch(); window.enlightLms.calls.length = 0; }");
        await lms.Saved("Review: nothing is recorded.");
        await lms.Press("Save and exit");
        await lms.Saved("You can close this window.");
        await Assert.That((await lms.Calls()).Any(c => c.StartsWith("SetValue", StringComparison.Ordinal))).IsFalse();
    }

    [Test]
    public async Task A_course_is_blocked_one_character_over_64000()
    {
        // IDs that differ in their first eight digits, as saved progress needs.
        static LearnerNode Part(int n, string module, object data) => new(new Guid(n + 1, 0, 0, new byte[8]),
            Guid.Empty, "component", $"Part {n}", n, [], [], [],
            new(module, 1, true, "view", JsonDocument.Parse(JsonSerializer.Serialize(data)).RootElement));
        // 170 for the header, 15 a text, 20 and 21 for a question of four and of seven choices.
        static LearnerCourse Course(int choices) => new(1, Guid.NewGuid(), 0, "Large",
        [
            .. Enumerable.Range(0, 4254).Select(n => Part(n, LearnerContract.TextModule,
                new { text = "a", summary = "", detail = "" })),
            Part(4254, LearnerContract.QuizModule,
                new { question = "?", choices = Enumerable.Repeat("a", choices), correct = new[] { 0 } }),
        ], [], null);
        static string[] Errors(PublisherContribution publisher, LearnerCourse course)
        {
            var snapshot = new PublicationSnapshot(course.CourseId, 0, "", [new(PublicationSnapshot.CoursePath,
                JsonSerializer.SerializeToUtf8Bytes(course, LearnerJson.Default.LearnerCourse))]);
            return [.. publisher.Validate(snapshot, []).Where(f => f.Severity == FindingSeverity.Error).Select(f => f.Code)];
        }

        var fits = Course(4);
        await Assert.That(SavedProgress.Bound(fits)).IsEqualTo(Scorm2004Publisher.SuspendCharacters);
        await Assert.That(Errors(Scorm2004Publisher.Create(), fits)).IsEmpty();
        await Assert.That(Errors(Scorm12Publisher.Create(), fits).Single()).IsEqualTo("suspend-too-large");
        var over = Course(7);
        await Assert.That(SavedProgress.Bound(over)).IsEqualTo(Scorm2004Publisher.SuspendCharacters + 1);
        await Assert.That(Errors(Scorm2004Publisher.Create(), over).Single()).IsEqualTo("suspend-too-large");

        await using var lms = await SimulatedLms.Open(await Package(), "scorm2004");
        await lms.Saved();
        var taken = await lms.Page.EvaluateAsync<string[]>("""
            () => [64000, 64001].map(length =>
                window.API_1484_11.SetValue('cmi.suspend_data', 'a'.repeat(length)))
            """);
        await Assert.That(string.Join(',', taken)).IsEqualTo("true,false");
    }
}
