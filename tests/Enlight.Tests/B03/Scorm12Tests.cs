using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Enlight.Publishers.Scorm12;
using Enlight.Publishing;
using Enlight.Storage;
using Microsoft.Playwright;

namespace Enlight.Tests.B03;

// The published package, launched by the simulator in Edge.
public sealed class Scorm12Tests : IDisposable
{
    private const string Origin = "http://lms.test/", Simulator = Origin + "simulator/scorm12.html?sco=../scorm12.html";
    private readonly string root = Directory.CreateTempSubdirectory("enlight-b03-").FullName;
    public void Dispose() => Directory.Delete(root, true);

    private static string Player
    {
        get
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);
            while (!File.Exists(Path.Combine(folder!.FullName, "Enlight.slnx"))) folder = folder.Parent;
            return Path.Combine(folder.FullName, "src", "Enlight.Player");
        }
    }

    private async Task<(PublishReport Report, Dictionary<string, byte[]> Files)> Publish()
    {
        var folder = Path.Combine(root, "course.enlight");
        using var project = Project.Create(folder, Templates.Starter("Induction & <safety>"));
        var taken = await Snapshot.TakeAsync(new(project.Session.Snapshot(), new(), [], folder, Player));
        var publisher = Scorm12Publisher.Create();
        var report = (await Publisher.PublishAsync(new(taken.Snapshot!, taken.Findings, [],
            [new(publisher, "1.0.0", new(publisher.Id, Guid.NewGuid(), 1, "{}"u8.ToArray()), "course.zip")],
            Path.Combine(root, "out"), new HashSet<string>()), TimeProvider.System)).Single();
        using var zip = ZipFile.OpenRead(Path.Combine(root, "out", "course.zip"));
        return (report, zip.Entries.ToDictionary(e => e.FullName, e =>
        {
            using var stream = e.Open();
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            return bytes.ToArray();
        }));
    }

    private sealed class Lms(IPlaywright playwright, IBrowser browser, IPage page) : IAsyncDisposable
    {
        public IPage Page { get; } = page;
        public List<string> Errors { get; } = [];
        public IFrameLocator Course => Page.FrameLocator("#stage iframe");

        public static async Task<Lms> Open(Dictionary<string, byte[]> package, string start = Simulator)
        {
            var playwright = await Playwright.CreateAsync();
            var browser = await playwright.Chromium.LaunchAsync(new() { Channel = "msedge" });
            var page = await browser.NewPageAsync();
            var lms = new Lms(playwright, browser, page);
            page.PageError += (_, error) => lms.Errors.Add(error);
            page.SetDefaultTimeout(10_000);
            await page.RouteAsync(Origin + "**", async route =>
            {
                var path = new Uri(route.Request.Url).AbsolutePath.TrimStart('/');
                // The package at the root, and the simulator, which is in no package, beside it.
                var body = package.GetValueOrDefault(path)
                    ?? (path.StartsWith("simulator/", StringComparison.Ordinal)
                        || path.StartsWith("dist/simulator/", StringComparison.Ordinal)
                        ? File.ReadAllBytes(Path.Combine(Player, path)) : null);
                var type = Path.GetExtension(path) switch
                {
                    ".html" => "text/html", ".js" => "text/javascript", ".css" => "text/css", _ => "application/json",
                };
                await route.FulfillAsync(body is null ? new() { Status = 404 }
                    : new() { ContentType = type, BodyBytes = body });
            });
            await page.GotoAsync(start);
            return lms;
        }

        public Task<string> Record(string name) =>
            Page.EvaluateAsync<string>("name => window.enlightLms.record[name] ?? ''", name);

        public Task<string[]> Calls() => Page.EvaluateAsync<string[]>("() => window.enlightLms.calls");

        public Task Saved(string text = "Progress saved.") =>
            Assertions.Expect(Course.Locator("#saved")).ToHaveTextAsync(text);

        public Task Press(string name) =>
            Course.GetByRole(AriaRole.Button, new() { Name = name, Exact = true }).ClickAsync();

        public async Task Answer(string choice)
        {
            await Course.Locator(".enl-menu").GetByRole(AriaRole.Button, new() { Name = "Marked walkways" }).ClickAsync();
            await Course.GetByLabel(choice, new() { Exact = true }).CheckAsync();
            await Press("Submit answers");
        }

        public async ValueTask DisposeAsync()
        {
            await browser.DisposeAsync();
            playwright.Dispose();
        }
    }

    private const string Right = "Stop and report it", Wrong = "Step around it through the vehicle lane";

    [Test]
    public async Task The_package_has_one_launchable_sco_listed_by_its_manifest()
    {
        var (report, files) = await Publish();

        // Nothing to accept: the manifest satisfies the schemas that travel with it.
        await Assert.That(report.Findings).IsEmpty();
        string[] schemas = ["adlcp_rootv1p2.xsd", "ims_xml.xsd", "imscp_rootv1p1p2.xsd", "imsmd_rootv1p2p1.xsd"];
        await Assert.That(schemas.All(files.ContainsKey)).IsTrue();
        await Assert.That(report.Comparison.Score).IsEqualTo(Handling.Reported);
        XNamespace cp = "http://www.imsproject.org/xsd/imscp_rootv1p1p2", adl = "http://www.adlnet.org/xsd/adlcp_rootv1p2";
        var manifest = XDocument.Load(new MemoryStream(files["imsmanifest.xml"])).Root!;
        await Assert.That(manifest.Name).IsEqualTo(cp + "manifest");
        await Assert.That(manifest.Element(cp + "metadata")!.Element(cp + "schemaversion")!.Value).IsEqualTo("1.2");
        var resource = manifest.Element(cp + "resources")!.Elements(cp + "resource").Single();
        await Assert.That((string?)resource.Attribute(adl + "scormtype")).IsEqualTo("sco");
        await Assert.That((string?)resource.Attribute("href")).IsEqualTo("scorm12.html");
        var item = manifest.Descendants(cp + "item").Single();
        await Assert.That((string?)item.Attribute("identifierref")).IsEqualTo((string?)resource.Attribute("identifier"));
        await Assert.That(item.Element(cp + "title")!.Value).IsEqualTo("Induction & <safety>");
        await Assert.That(manifest.Descendants(adl + "masteryscore")).IsEmpty();
        var listed = resource.Elements(cp + "file").Select(f => (string)f.Attribute("href")!).ToArray();
        await Assert.That(string.Join('|', listed))
            .IsEqualTo(string.Join('|', files.Keys.Where(k => k != "imsmanifest.xml" && !schemas.Contains(k)).Order(StringComparer.Ordinal)));
        await Assert.That(listed.Any(p => p is "player.html" or "component.html" || p.Contains("simulator")
            || p.Contains("preview"))).IsFalse();

        // The same schemas refuse a manifest that breaks them.
        var publisher = Scorm12Publisher.Create();
        var snapshot = new PublicationSnapshot(Guid.NewGuid(), 0, "", [.. files
            .Where(f => f.Key != "imsmanifest.xml" && !schemas.Contains(f.Key)).Select(f => new SnapshotFile(f.Key, f.Value))]);
        var built = await publisher.Build(new(snapshot, []), default);
        await Assert.That(PackageRules.Check(built, snapshot)).IsEmpty();
        var text = Encoding.UTF8.GetString(files["imsmanifest.xml"]);
        foreach (var broken in new[]
        {
            text.Replace("scormtype=\"sco\"", "scormtype=\"page\""),
            text.Replace("<resources>", "<resources><unknown/>"),
        })
        {
            await Assert.That(broken).IsNotEqualTo(text);
            var wrong = built with
            {
                Files = [.. built.Files.Where(f => f.Path != "imsmanifest.xml"),
                    new("imsmanifest.xml", Encoding.UTF8.GetBytes(broken))],
            };
            await Assert.That(PackageRules.Check(wrong, snapshot).Any(f => f.Code == "schema")).IsTrue();
        }
    }

    [Test]
    public async Task A_learner_is_tracked_from_the_first_launch_to_a_pass_and_resumes_between()
    {
        var (_, files) = await Publish();
        await using var lms = await Lms.Open(files);
        await lms.Saved();

        await Assert.That((await lms.Calls())[0]).IsEqualTo("LMSInitialize -> true");
        await Assert.That(await lms.Record("cmi.core.lesson_status")).IsEqualTo("incomplete");
        await Assert.That(await lms.Record("cmi.core.score.raw")).IsEqualTo("");

        await lms.Answer(Wrong);
        await lms.Saved();
        await Assert.That(await lms.Record("cmi.core.lesson_status")).IsEqualTo("failed");
        await Assert.That(await lms.Record("cmi.core.score.raw")).IsEqualTo("0");
        await Assert.That(await lms.Record("cmi.core.score.max")).IsEqualTo("100");
        var bookmark = await lms.Record("cmi.core.lesson_location");
        await Assert.That(Guid.TryParse(bookmark, out _)).IsTrue();

        await lms.Press("Save and exit");
        await lms.Saved("Saved. You can close this window.");
        await Assert.That(await lms.Record("cmi.core.exit")).IsEqualTo("suspend");
        await Assert.That(await lms.Record("cmi.core.session_time")).Matches(@"^0000:00:\d\d\.\d\d$");
        var calls = await lms.Calls();
        await Assert.That(calls[^1]).IsEqualTo("LMSFinish -> true");

        await lms.Page.EvaluateAsync("() => window.enlightLms.relaunch()");
        await lms.Saved();
        await Assert.That(await lms.Record("cmi.core.entry")).IsEqualTo("resume");
        await Assertions.Expect(lms.Course.Locator(".enl-result")).ToContainTextAsync("Best score 0%");
        await Assert.That(await lms.Record("cmi.core.lesson_location")).IsEqualTo(bookmark);

        await lms.Press("Try again");
        await lms.Answer(Right);
        await lms.Saved();
        await Assert.That(await lms.Record("cmi.core.lesson_status")).IsEqualTo("passed");
        await Assert.That(await lms.Record("cmi.core.score.raw")).IsEqualTo("100");
        await lms.Press("Save and exit");
        await Assert.That(await lms.Record("cmi.core.exit")).IsEqualTo("");
        await Assert.That((await lms.Calls()).Count(c => c.StartsWith("LMSFinish", StringComparison.Ordinal))).IsEqualTo(2);
        await Assert.That((await lms.Calls()).Any(c => c.EndsWith(')'))).IsFalse();
        await Assert.That(lms.Errors).IsEmpty();
    }

    [Test]
    public async Task A_refused_write_is_never_shown_as_saved_and_bad_progress_is_not_overwritten_unasked()
    {
        var (_, files) = await Publish();
        await using var lms = await Lms.Open(files);
        await lms.Saved();

        await lms.Page.EvaluateAsync("() => { window.enlightLms.failCommit = true; }");
        await lms.Answer(Right);
        await lms.Saved("Progress may not be saved.");
        await Assertions.Expect(lms.Course.Locator("#problem")).ToContainTextAsync("did not accept your progress");
        await lms.Press("Save and exit");
        await lms.Saved("Progress may not be saved.");
        await Assert.That(await lms.Record("cmi.core.lesson_status")).IsEqualTo("incomplete");
        await Assert.That((await lms.Calls()).Any(c => c.StartsWith("LMSFinish", StringComparison.Ordinal))).IsFalse();
        await Assertions.Expect(lms.Course.Locator("#diagnostics")).ToContainTextAsync("LMSCommit: error 101");
        await Assert.That(await lms.Course.Locator("#diagnostics").InnerTextAsync()).DoesNotContain(Right);

        await lms.Page.EvaluateAsync("() => { window.enlightLms.failCommit = false; }");
        await lms.Press("Retry");
        await lms.Saved();
        await Assert.That(await lms.Record("cmi.core.lesson_status")).IsEqualTo("passed");
        await Assertions.Expect(lms.Course.Locator("#problem")).ToBeHiddenAsync();

        // The session has to end first, or closing it writes its own progress over the damage.
        await lms.Press("Save and exit");
        await lms.Saved("Saved. You can close this window.");
        await lms.Page.EvaluateAsync("() => { window.enlightLms.record['cmi.suspend_data'] = 'damaged'; "
            + "window.enlightLms.relaunch(); }");
        await Assertions.Expect(lms.Course.Locator("#problem")).ToContainTextAsync("cannot be read");
        await Assert.That(await lms.Record("cmi.suspend_data")).IsEqualTo("damaged");
        await lms.Press("Exit");
        await Assert.That(await lms.Record("cmi.suspend_data")).IsEqualTo("damaged");

        await lms.Page.EvaluateAsync("() => window.enlightLms.relaunch()");
        await lms.Press("Start again");
        await lms.Saved();
        await Assert.That(await lms.Record("cmi.suspend_data")).StartsWith("[1,");
        await Assert.That(lms.Errors).IsEmpty();
    }

    [Test]
    public async Task A_missing_or_refusing_lms_is_said_and_review_records_nothing()
    {
        var (_, files) = await Publish();
        await using (var alone = await Lms.Open(files, Origin + "scorm12.html"))
        {
            await Assertions.Expect(alone.Page.GetByRole(AriaRole.Alert)).ToContainTextAsync("No learning system was found");
            await Assertions.Expect(alone.Page.Locator(".enl-menu")).ToHaveCountAsync(0);
        }

        await using var lms = await Lms.Open(files);
        await lms.Saved();
        await lms.Page.EvaluateAsync("() => { window.enlightLms.failInitialize = true; window.enlightLms.relaunch(); }");
        await Assertions.Expect(lms.Course.Locator("#problem")).ToContainTextAsync("refused to start tracking");
        await lms.Page.EvaluateAsync("() => { window.enlightLms.failInitialize = false; }");
        await lms.Press("Retry");
        await lms.Saved();

        await lms.Page.EvaluateAsync("() => { window.enlightLms.record['cmi.core.lesson_mode'] = 'review'; "
            + "window.enlightLms.relaunch(); window.enlightLms.calls.length = 0; }");
        await lms.Saved("Review: nothing is recorded.");
        await lms.Answer(Right);
        await lms.Press("Save and exit");
        await lms.Saved("You can close this window.");
        await Assert.That((await lms.Calls()).Any(c => c.StartsWith("LMSSetValue", StringComparison.Ordinal))).IsFalse();
        await Assert.That(await lms.Record("cmi.core.lesson_status")).IsEqualTo("incomplete");
    }

    [Test]
    public async Task A_course_is_blocked_one_character_over_the_suspend_limit()
    {
        static LearnerNode Part(int n, string module, object data) => new(Guid.NewGuid(), Guid.NewGuid(), "component",
            $"Part {n}", n, [], [], [], new(module, 1, true, "view", JsonDocument.Parse(JsonSerializer.Serialize(data)).RootElement));
        static LearnerNode Text(int n, string summary = "") =>
            Part(n, LearnerContract.TextModule, new { text = "a", summary, detail = "" });
        static LearnerNode Question(int n, int choices) => Part(n, LearnerContract.QuizModule,
            new { question = "?", choices = Enumerable.Repeat("a", choices), correct = new[] { 0 } });
        // 170 for the header, 15 a text, 21 a disclosure, 20 and 21 for a question of four and of seven choices.
        static LearnerCourse Course(int last) => new(1, Guid.NewGuid(), 0, "Large",
            [.. Enumerable.Range(0, 259).Select(n => Text(n)), Text(259, "More"), Question(260, last)],
            [], null);
        static string[] Errors(LearnerCourse course)
        {
            var snapshot = new PublicationSnapshot(course.CourseId, 0, "", [new(PublicationSnapshot.CoursePath,
                JsonSerializer.SerializeToUtf8Bytes(course, LearnerJson.Default.LearnerCourse))]);
            return [.. Scorm12Publisher.Create().Validate(snapshot, []).Select(f => f.Code)];
        }

        var fits = Course(4);
        await Assert.That(Scorm12Publisher.StateBound(fits)).IsEqualTo(Scorm12Publisher.SuspendCharacters);
        await Assert.That(Errors(fits)).IsEmpty();
        var over = Course(7);
        await Assert.That(Scorm12Publisher.StateBound(over)).IsEqualTo(Scorm12Publisher.SuspendCharacters + 1);
        await Assert.That(Errors(over).Single()).IsEqualTo("suspend-too-large");

        // The adapter's codec stays within the bound at its fullest, and reads back what it wrote.
        var (_, files) = await Publish();
        await using var lms = await Lms.Open(files);
        await lms.Saved();
        var result = await lms.Page.EvaluateAsync<int[]>("""
            async json => {
                const { encode, decode } = await import('/dist/scorm12/codec.js');
                const course = JSON.parse(json);
                const parts = course.nodes;
                const state = {
                    schemaVersion: 1, courseId: course.courseId, revision: Number.MAX_SAFE_INTEGER,
                    attemptId: course.courseId, sequence: Number.MAX_SAFE_INTEGER,
                    bookmark: { pageId: parts[0].id, nodeId: parts[1].id }, completion: 'completed', success: 'unknown',
                    completedActivities: parts.map(n => n.id),
                    responses: parts.filter(n => n.activity.data.choices).map(n => (
                        { activityId: n.id, selected: n.activity.data.choices.map((_, i) => i) })),
                    submissions: 2147483647, bestPercent: 200 / 3,
                    moduleStates: parts.filter(n => n.activity.data.choices || n.activity.data.summary).map(n => (
                        { activityId: n.id, schemaVersion: 1, data: n.activity.data.choices ? { submitted: true } : { open: true } })),
                };
                const text = encode(state);
                const back = decode(text, course);
                const lms = window.API;
                return [text.length, back.completedActivities.length, back.responses.length,
                    lms.LMSSetValue('cmi.suspend_data', 'a'.repeat(4096)) === 'true' ? 1 : 0,
                    lms.LMSSetValue('cmi.suspend_data', 'a'.repeat(4097)) === 'true' ? 1 : 0];
            }
            """, JsonSerializer.Serialize(fits, LearnerJson.Default.LearnerCourse));
        await Assert.That(result[0]).IsLessThanOrEqualTo(4096);
        await Assert.That(result[0]).IsGreaterThan(3900);
        await Assert.That(string.Join(',', result[1..])).IsEqualTo("261,1,1,0");
    }
}
