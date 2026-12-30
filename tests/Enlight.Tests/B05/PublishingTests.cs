using System.IO.Compression;
using System.Text.Json;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Publishing;
using Enlight.Storage;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Playwright;

namespace Enlight.Tests.B05;

// Publishing as the window does it: the same desk and release desk, without the window.
public sealed class PublishingTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("enlight-b05-").FullName;
    private readonly FakeTimeProvider clock = new();
    public void Dispose() => Directory.Delete(root, true);

    private string Folder => Path.Combine(root, "course.enlight");
    private string Output => Path.Combine(root, "out");
    private ReleaseDesk Releases() => new(Path.Combine(root, "device"), clock, Desk.Editions());

    private static readonly TargetPreset Generic = Targets.Builtin[0], Moodle = Targets.Builtin[1];
    private static readonly string[] Both = [Targets.Scorm12, Targets.Scorm2004];

    private sealed class Immediate : IUiDispatcher
    {
        public void Post(Action action) => action();
    }

    private Desk Open(string? folder = null)
    {
        if (!Directory.Exists(Folder)) Project.Create(Folder, Templates.Starter("Induction")).Dispose();
        return Desk.Open(folder ?? Folder, new Reactive.Timers(clock, new Immediate()));
    }

    private async Task<Review> Check(Desk desk, TargetPreset target, params string[] editions)
    {
        var taken = await desk.FreezeAsync(SimulatedLms.Player);
        return Releases().Prepare(taken, desk.Pins, target, editions);
    }

    private Task<PublishReport[]> Publish(Review review, params string[] accepted)
    {
        clock.Advance(TimeSpan.FromMinutes(1));
        return Releases().PublishAsync(review, Output, "induction", accepted.ToHashSet());
    }

    private static CourseNode Component(Desk desk, int page, int at = 0) =>
        desk.Children(desk.Children(desk.Children(desk.Pages[page].Id)[0].Id)[0].Id)[at];

    private static void Edit(Desk desk, CourseNode node, Func<Fields, Fields> with)
    {
        desk.Type(Desk.Compose(node, with(Desk.FieldsOf(node))).Node!);
        desk.Flush();
    }

    [Test]
    public async Task Disabling_one_publisher_rejects_stale_reviews_but_keeps_the_other_buildable()
    {
        using var desk = Open();
        var modules = new ModuleDesk(Path.Combine(root, "device"), releaseBuild: true);
        using var tools = modules.Tools;
        modules.Refresh(desk);
        ReleaseDesk Current() => new(Path.Combine(root, "device"), clock, tools.Editions);
        var stale = await Check(desk, Generic, Both);
        var change = modules.Disable(desk, Targets.Scorm12);
        await Assert.That(modules.Apply(desk, change)).IsTrue();
        await Assert.That(() => Current().PublishAsync(stale, Output, "induction", new HashSet<string>()))
            .Throws<InvalidOperationException>();
        var taken = await desk.FreezeAsync(SimulatedLms.Player, course => modules.CheckAsync(desk, course));
        var review = Current().Prepare(taken, modules.CoursePins(desk), Generic, Both);
        await Assert.That(review.Editions.Single().Edition.Publisher.Id).IsEqualTo(Targets.Scorm2004);
        var reports = await Current().PublishAsync(review, Output, "induction", new HashSet<string>());
        await Assert.That(reports.Single().Package).IsNotNull();
        await Assert.That(File.Exists(Path.Combine(Output, "induction-scorm2004.zip"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(Output, "induction-scorm12.zip"))).IsFalse();
    }

    [Test]
    public async Task A_target_takes_its_editions_and_its_size_and_keeps_what_it_refuses_to_replace()
    {
        using var desk = Open();
        var review = await Check(desk, Moodle, Both);
        await Assert.That(review.Editions[1].Findings.Select(f => f.Code)).Contains("unsupported");
        var reports = await Publish(review);
        await Assert.That(reports[0].Package).IsNotNull();
        await Assert.That(reports[1].Package).IsNull();
        await Assert.That(File.Exists(Path.Combine(Output, "induction-scorm2004.zip"))).IsFalse();
        // No limit is known, so none is said to have been met.
        await Assert.That(reports[0].SizeLimitBytes).IsNull();
        await Assert.That(reports[0].StagingChecklist.Length).IsGreaterThan(4);
        var kept = File.ReadAllBytes(Path.Combine(Output, "induction-scorm12.zip"));

        var small = new TargetPreset(Guid.NewGuid(), "Small LMS", "3", [Targets.Scorm12], 500, new(2026, 12, 1));
        Releases().SavePreset(small);
        await Assert.That(Releases().Presets().Single(p => p.Id == small.Id).MaxBytes).IsEqualTo(500);
        var refused = (await Publish(await Check(desk, small, Targets.Scorm12))).Single();
        await Assert.That(refused.Findings.Single(f => f.Code == "too-large").Message).Contains("Largest:");
        await Assert.That(File.ReadAllBytes(Path.Combine(Output, "induction-scorm12.zip"))).IsEquivalentTo(kept);
        await Assert.That(Releases().Releases(desk.Course.Header.Id).Length).IsEqualTo(1);

        await Assert.That(() => Releases().SavePreset(Moodle with { Name = "Mine" }))
            .Throws<InvalidOperationException>();
        Releases().RemovePreset(small.Id);
        await Assert.That(Releases().Presets().Length).IsEqualTo(Targets.Builtin.Length);
        var record = Path.Combine(root, "device", "publishing.json");
        File.WriteAllText(record, "{ damaged");
        await Assert.That(() => Releases().SavePreset(small)).Throws<InvalidDataException>();
        await Assert.That(async () => await Publish(review)).Throws<InvalidDataException>();
        await Assert.That(File.ReadAllText(record)).IsEqualTo("{ damaged");
    }

    [Test]
    public async Task A_text_correction_is_no_risk_and_removing_a_bookmarked_activity_is()
    {
        using var desk = Open();
        await Publish(await Check(desk, Generic, Both));
        var course = desk.Course.Header.Id;
        await Assert.That(Releases().Releases(course).Length).IsEqualTo(2);
        await Assert.That((await Check(desk, Generic, Both)).Editions[0].Deployed).IsNull();
        // Only the author says what is deployed.
        foreach (var release in Releases().Releases(course)) Releases().SetDeployed(release.Id);

        Edit(desk, Component(desk, 0), f => f with { Text = f.Text + " Always." });
        var corrected = await Check(desk, Generic, Both);
        await Assert.That(corrected.Editions[0].Changes.Single().Tracking).IsFalse();
        await Assert.That(corrected.Warnings).IsEmpty();

        var removed = Component(desk, 0);
        await Assert.That(desk.Delete(removed.Id).Problem).IsNull();
        var risky = await Check(desk, Generic, Targets.Scorm12);
        var change = risky.Editions[0].Changes.Single(c => c.Tracking);
        await Assert.That(change.Message).Contains("was removed").And.Contains("bookmark");
        await Assert.That(risky.Warnings).Contains("tracking-risk");
        await Assert.That((await Publish(risky)).Single().Package).IsNull();
        var accepted = (await Publish(risky, "tracking-risk")).Single();
        await Assert.That(accepted.Package).IsNotNull();
        await Assert.That(accepted.Changes).Contains(change);
        await Assert.That(accepted.StagingChecklist.Any(s => s.Contains("part way"))).IsTrue();
        var report = File.ReadAllText(Path.Combine(Output, "induction-scorm12.report.json"));
        await Assert.That(JsonSerializer.Deserialize(report, ReportJson.Default.PublishReport)!.Changes.Length)
            .IsGreaterThan(0);
        // A later build is not deployed just by being built.
        await Assert.That((await Check(desk, Generic, Targets.Scorm12)).Editions[0].Changes.Any(c => c.Tracking))
            .IsTrue();
    }

    [Test]
    public async Task Answer_keys_thresholds_and_locks_are_tracking_changes_and_a_new_course_starts_clean()
    {
        using var desk = Open();
        await Publish(await Check(desk, Generic, Targets.Scorm12));
        var first = Releases().Releases(desk.Course.Header.Id).Single();
        Releases().SetDeployed(first.Id);

        async Task<string> Risks()
        {
            var review = await Check(desk, Generic, Targets.Scorm12);
            return string.Join(" | ", review.Editions[0].Changes.Where(c => c.Tracking).Select(c => c.Message));
        }

        var quiz = desk.Course.Nodes.Single(n => n.Activity?.ModuleId == LearnerContract.QuizModule);
        Edit(desk, quiz, f => f with { Answers = [.. f.Answers!.Reverse()] });
        await Assert.That(await Risks()).Contains("reordered").And.Contains("answer key");
        desk.Undo();
        Edit(desk, desk.Find(quiz.Id)!, f => f with { Answers = [.. f.Answers!, new("Neither")] });
        await Assert.That(await Risks()).Contains("different number of choices");
        desk.Undo();
        desk.SetPassing(50, 3);
        await Assert.That(await Risks()).Contains("pass mark changed from 80% to 50%");
        desk.Undo();
        desk.SetLock(desk.Pages[1].Id, desk.Pages[0].Id, true);
        await Assert.That(await Risks()).Contains("waits for");

        var copy = Path.Combine(root, "independent.enlight");
        desk.SaveAs(copy);
        using var independent = Open(copy);
        await Assert.That(independent.Course.Header.Id).IsNotEqualTo(desk.Course.Header.Id);
        var fresh = await Check(independent, Generic, Targets.Scorm12);
        await Assert.That(fresh.Editions[0].Deployed).IsNull();
        await Assert.That(fresh.Warnings).IsEmpty();
    }

    private async Task<Dictionary<string, byte[]>> Package(string suffix)
    {
        using var desk = Open();
        await Publish(await Check(desk, Generic, Both));
        using var zip = ZipFile.OpenRead(Path.Combine(Output, $"induction-{suffix}.zip"));
        return zip.Entries.ToDictionary(e => e.FullName, e =>
        {
            using var stream = e.Open();
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            return bytes.ToArray();
        });
    }

    [Test]
    [Arguments("scorm12", "cmi.core.lesson_status", "LMSCommit")]
    [Arguments("scorm2004", "cmi.completion_status", "Commit")]
    public async Task The_simulator_shows_each_failure_and_logs_nothing_of_the_learner(
        string edition, string status, string commit)
    {
        await using var lms = await SimulatedLms.Open(await Package(edition), edition);
        await lms.Saved();
        ILocator Control(string name) => lms.Page.GetByLabel(name, new() { Exact = true });
        ILocator Button(string name) => lms.Page.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });
        var problem = lms.Course.Locator("#problem");

        await Control("No LMS API").CheckAsync();
        await Assertions.Expect(problem).ToContainTextAsync("No learning system was found");
        await Control("No LMS API").UncheckAsync();
        await lms.Saved();

        // An interrupted exit keeps what was committed and nothing after it.
        await lms.Go("Marked walkways");
        await lms.Saved();
        var held = await lms.Record("cmi.suspend_data");
        await lms.Course.GetByLabel("Stop and report it", new() { Exact = true }).CheckAsync();
        await lms.Saved("Not saved yet.");
        await Button("Close without warning").ClickAsync();
        await Assert.That(await lms.Record("cmi.suspend_data")).IsEqualTo(held);
        await Button("Relaunch").ClickAsync();
        await lms.Saved();

        // An empty answer with an error is not a new attempt, so nothing is written over.
        held = await lms.Record("cmi.suspend_data");
        await Control("Fail reading progress").CheckAsync();
        await Button("Relaunch").ClickAsync();
        await Assertions.Expect(problem).ToContainTextAsync("could not be read");
        await Control("Fail reading progress").UncheckAsync();
        await lms.Press("Retry");
        await lms.Saved();
        await Assert.That(await lms.Record("cmi.suspend_data")).IsNotEqualTo("");

        await Button("Damage saved progress").ClickAsync();
        await Assertions.Expect(problem).ToContainTextAsync("cannot be read");
        await Assert.That(await lms.Record("cmi.suspend_data")).IsEqualTo("damaged");
        await lms.Press("Start again");
        await lms.Saved();

        var before = await lms.Record(status);
        await lms.Page.EvaluateAsync("() => { window.enlightLms.calls.length = 0; }");
        await Control("Review mode").CheckAsync();
        await lms.Saved("Review: nothing is recorded.");
        await Assert.That(await lms.Record(status)).IsEqualTo(before);
        await Control("Review mode").UncheckAsync();
        await lms.Saved();

        await lms.Answer("Stop and report it");
        await lms.Saved();
        var download = await lms.Page.RunAndWaitForDownloadAsync(() => Button("Save log").ClickAsync());
        var log = await File.ReadAllTextAsync(await download.PathAsync());
        await Assert.That(log).Contains(commit).And.Contains("characters").And.Contains("(redacted)")
            .And.DoesNotContain("score.raw=100").And.DoesNotContain("Stop and report");
        await Assert.That(lms.Errors).IsEmpty();
    }
}
