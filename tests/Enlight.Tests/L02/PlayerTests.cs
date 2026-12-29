using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Enlight.Application;
using Enlight.Contracts;
using Microsoft.Playwright;
using static Enlight.Tests.L02.Browser;

namespace Enlight.Tests.L02;

// Drives the rendered player by clicking and typing. Numbers are node IDs of tests/fixtures/player/lesson.json:
// 13 text, 14 accordion, 15 image, 16 practice, 23 audio, 24 video, 33–37 graded questions, 43 wrap-up.
[NotInParallel]
public class PlayerTests
{
    private const string Safety = "Safety equipment", Demonstration = "Demonstration", Assessment = "Assessment";

    private static readonly (int Id, string[] Right, string[] Wrong)[] Quiz =
    [
        (33, ["Stop and report it"], ["Use the vehicle lane"]),
        (34, ["On the marked walkway"], ["Between the racks"]),
        // One correct choice of two is not a partly correct answer.
        (35, ["Vest", "Safety boots"], ["Vest"]),
        (36, ["Trained operators"], ["Anyone"]),
        (37, ["Leave by the nearest exit"], ["Finish your task"]),
    ];

    private static async Task Answer(Browser browser, int correct)
    {
        foreach (var (question, index) in Quiz.Select((q, i) => (q, i)))
            await browser.Choose(question.Id, index < correct ? question.Right : question.Wrong);
        await browser.Button("Submit answers").ClickAsync();
    }

    private static async Task FinishActivities(Browser browser)
    {
        await browser.Go(Safety);
        await browser.Button("Mark as done").ClickAsync();
        await browser.Button("Loading bay").ClickAsync();
        await browser.Button("Cold store").ClickAsync();
        await browser.Choose(16, "Safety boots");
        await browser.Node(16).GetByRole(AriaRole.Button, new() { Name = "Check answer" }).ClickAsync();
        await browser.Go(Demonstration);
        await browser.Node(23).Locator("audio").EvaluateAsync("audio => audio.play()");
        await Assertions.Expect(browser.Node(23)).ToContainTextAsync("Completed");
    }

    private static Task Result(Browser browser, params string[] parts) => Task.WhenAll(parts.Select(part =>
        Assertions.Expect(browser.Page.Locator(".enl-result")).ToContainTextAsync(part)));

    [Test]
    public async Task Three_of_five_fails_and_four_of_five_passes_keeping_the_best_score()
    {
        await using var browser = await Open();
        await browser.Start(Lesson());
        await FinishActivities(browser);
        await browser.Go(Assessment);
        await Assertions.Expect(browser.Button("Submit answers")).ToBeDisabledAsync();

        await Answer(browser, 3);
        await Result(browser, "You scored 60% (3 of 5)", "pass mark is 80%", "Not passed", "2 submissions left");
        var state = await browser.State();
        await Assert.That((state.Completion, state.Success, state.BestPercent)).IsEqualTo(("completed", "failed", 60d));
        await Assertions.Expect(browser.Node(36)).ToContainTextAsync("Not correct.");

        await browser.Button("Try again").ClickAsync();
        await Assertions.Expect(browser.Node(33).GetByRole(AriaRole.Radio).First).ToBeFocusedAsync();
        await Answer(browser, 4);
        await Result(browser, "You scored 80% (4 of 5)", "Passed", "Best score 80%", "1 submission left");

        await browser.Button("Try again").ClickAsync();
        await Answer(browser, 1);
        await Result(browser, "You scored 20%", "Best score 80%", "No submissions left");
        await Assertions.Expect(browser.Node(35)).ToContainTextAsync("Not correct.");
        await Assertions.Expect(browser.Button("Try again")).ToBeHiddenAsync();
        await Assertions.Expect(browser.Button("Submit answers")).ToBeHiddenAsync();
        state = await browser.State();
        await Assert.That((state.Completion, state.Success, state.BestPercent, state.Submissions))
            .IsEqualTo(("completed", "passed", 80d, 3));

        var events = await browser.Events();
        await Assert.That(events.Select(e => e.Sequence))
            .IsEquivalentTo(Enumerable.Range(1, events.Length).Select(i => (long)i));
        await Assert.That(events.OfType<ScoreChanged>().Select(e => (e.Percent, e.BestPercent)))
            .IsEquivalentTo(new[] { (60d, 60d), (80d, 80d), (20d, 80d) });
        await Assert.That(events.OfType<SuccessChanged>().Select(e => e.Success)).IsEquivalentTo(new[] { "failed", "passed" });
        await Assert.That(events.OfType<AnswersSubmitted>().First().Answers.Select(a => a.Correct))
            .IsEquivalentTo(new[] { true, true, true, false, false });
        await Assert.That(events.OfType<CompletionChanged>().Count()).IsEqualTo(1);
        await Assert.That(browser.Errors).IsEmpty();
    }

    [Test]
    public async Task An_early_pass_waits_for_outstanding_activities()
    {
        await using var browser = await Open();
        await browser.Start(Lesson());
        await browser.Go(Assessment);
        await Answer(browser, 5);
        await Result(browser, "Passed", "Other required activities are still to do");
        var state = await browser.State();
        await Assert.That((state.Completion, state.Success, state.BestPercent)).IsEqualTo(("incomplete", "passed", 100d));
        // The wrap-up waits for the whole assessment page, which the pass has satisfied.
        await Assertions.Expect(browser.Page.Locator(".enl-menu").GetByRole(AriaRole.Button, new() { Name = "Wrap-up" }))
            .ToBeEnabledAsync();

        await FinishActivities(browser);
        state = await browser.State();
        await Assert.That((state.Completion, state.Success)).IsEqualTo(("completed", "passed"));
        await Assertions.Expect(browser.Page.Locator(".enl-progress")).ToContainTextAsync("Course completed, passed.");
        await Assert.That(browser.Errors).IsEmpty();
    }

    [Test]
    public async Task An_ungraded_course_completes_without_a_score()
    {
        await using var browser = await Open();
        var course = Lesson();
        course["assessment"] = null;
        await browser.Start(course);
        await Assertions.Expect(browser.Page.Locator(".enl-assessment")).ToHaveCountAsync(0);
        await FinishActivities(browser);
        // Without an assessment the graded questions are practice and still required.
        await browser.Go(Assessment);
        foreach (var (question, right, _) in Quiz)
        {
            await browser.Choose(question, right);
            await browser.Node(question).GetByRole(AriaRole.Button, new() { Name = "Check answer" }).ClickAsync();
        }
        var state = await browser.State();
        await Assert.That((state.Completion, state.Success, state.BestPercent, state.Submissions))
            .IsEqualTo(("completed", "unknown", (double?)null, 0));
        await Assert.That((await browser.Events()).Count(e => e is ScoreChanged or SuccessChanged or AnswersSubmitted))
            .IsEqualTo(0);
        await Assert.That(browser.Errors).IsEmpty();
    }

    [Test]
    public async Task Triggers_decide_completion_and_practice_never_changes_the_grade()
    {
        await using var browser = await Open();
        await browser.Start(Lesson());
        var state = await browser.State();
        // Seeing the page completes the image and nothing that asks for more.
        await Assert.That(state.CompletedActivities).IsEquivalentTo(new[] { Guid.Parse(Id(15)) });
        await Assertions.Expect(browser.Page.GetByRole(AriaRole.Img, new() { Name = "A yellow high-visibility vest" }))
            .ToBeVisibleAsync();

        await browser.Button("Loading bay").ClickAsync();
        await Assertions.Expect(browser.Button("Loading bay")).ToHaveAttributeAsync("aria-expanded", "true");
        await Assert.That((await browser.State()).CompletedActivities).DoesNotContain(Guid.Parse(Id(14)));
        await browser.Button("Loading bay").ClickAsync();
        await browser.Button("Cold store").ClickAsync();
        await Assert.That((await browser.State()).CompletedActivities).Contains(Guid.Parse(Id(14)));

        var practice = browser.Node(16);
        await browser.Choose(16, "Sandals");
        await practice.GetByRole(AriaRole.Button, new() { Name = "Check answer" }).ClickAsync();
        await Assertions.Expect(practice).ToContainTextAsync("Not correct.");
        await practice.GetByRole(AriaRole.Button, new() { Name = "Try again" }).ClickAsync();
        await browser.Choose(16, "Safety boots");
        await practice.GetByRole(AriaRole.Button, new() { Name = "Check answer" }).ClickAsync();
        await Assertions.Expect(practice).ToContainTextAsync("Correct.");

        await browser.Go(Demonstration);
        await Assertions.Expect(browser.Node(24).Locator("video")).ToHaveAttributeAsync("aria-label", "Lifting demonstration");
        await Assertions.Expect(browser.Node(24).Locator("track")).ToHaveAttributeAsync("kind", "captions");
        await browser.Node(24).GetByText("Transcript").ClickAsync();
        await Assertions.Expect(browser.Node(24)).ToContainTextAsync("Bend your knees");
        await Assert.That((await browser.State()).CompletedActivities).DoesNotContain(Guid.Parse(Id(23)));

        state = await browser.State();
        await Assert.That((state.BestPercent, state.Submissions, state.Success)).IsEqualTo(((double?)null, 0, "unknown"));
        await Assert.That(browser.Errors).IsEmpty();
    }

    [Test]
    public async Task Resume_restores_the_attempt_and_a_new_attempt_starts_empty()
    {
        await using var browser = await Open();
        await browser.Start(Lesson());
        await FinishActivities(browser);
        await browser.Go(Assessment);
        await Answer(browser, 3);
        await browser.Button("Try again").ClickAsync();
        await browser.Choose(35, "Vest");
        await browser.Page.EvaluateAsync("() => window.player.suspend()");
        var saved = await browser.Snapshot();
        await Assert.That((await browser.Events())[^1]).IsTypeOf<Suspended>();

        await browser.Start(Lesson(), saved);
        await Assertions.Expect(browser.Page.Locator("main h2")).ToHaveTextAsync(Assessment);
        await Assertions.Expect(browser.Node(35).GetByLabel("Vest", new() { Exact = true })).ToBeCheckedAsync();
        await Result(browser, "1 of 5 graded questions answered", "2 submissions left", "Best score 60%");
        var state = await browser.State();
        await Assert.That(state.Bookmark).IsEqualTo(new Bookmark(Guid.Parse(Id(30)), Guid.Parse(Id(35))));
        await Assert.That(state.AttemptId).IsEqualTo((Guid)saved["attemptId"]!);
        var events = await browser.Events();
        await Assert.That(events[0]).IsTypeOf<Resumed>();
        await Assert.That(events[0].Sequence).IsEqualTo((long)saved["sequence"]! + 1);
        await browser.Go(Safety);
        await Assertions.Expect(browser.Button("Loading bay")).ToHaveAttributeAsync("aria-expanded", "true");

        await browser.Page.EvaluateAsync("() => window.player.restart()");
        state = await browser.State();
        await Assert.That(state.AttemptId).IsNotEqualTo((Guid)saved["attemptId"]!);
        await Assert.That((state.Completion, state.Success, state.BestPercent, state.Submissions))
            .IsEqualTo(("incomplete", "unknown", (double?)null, 0));
        await Assert.That(state.Responses).IsEmpty();
        await Assert.That(state.CompletedActivities).IsEquivalentTo(new[] { Guid.Parse(Id(15)) });
        await Assertions.Expect(browser.Button("Loading bay")).ToHaveAttributeAsync("aria-expanded", "false");
        await Assert.That(browser.Errors).IsEmpty();
    }

    [Test]
    public async Task Progress_from_another_revision_waits_for_the_learner()
    {
        await using var browser = await Open();
        await browser.Start(Lesson());
        await FinishActivities(browser);
        await browser.Go(Assessment);
        await Answer(browser, 4);
        var saved = await browser.Snapshot();

        // The new revision drops the page the learner was on and one question.
        var changed = Lesson();
        changed["revision"] = 4;
        var nodes = changed["nodes"]!.AsArray();
        foreach (var node in nodes.Where(n => (string)n!["id"]! is var id
            && (id == Id(30) || id == Id(31) || id == Id(32) || Enumerable.Range(33, 5).Any(q => Id(q) == id))).ToArray())
            nodes.Remove(node);
        foreach (var node in nodes)
        {
            node!["prerequisites"] = new JsonArray();
            node["links"] = new JsonArray();
        }
        changed["assessment"] = null;

        await browser.Start(changed, saved);
        await Assertions.Expect(browser.Heading("This course has been updated")).ToBeVisibleAsync();
        await Assert.That(await browser.Events()).IsEmpty();
        await Assert.That(await browser.Page.EvaluateAsync<int>("() => window.states.length")).IsEqualTo(0);

        await browser.Button("Continue with saved progress").ClickAsync();
        await Assertions.Expect(browser.Heading(Safety)).ToBeVisibleAsync();
        var state = await browser.State();
        await Assert.That((state.Revision, state.Completion, state.Success)).IsEqualTo((4L, "completed", "unknown"));
        await Assert.That(state.Responses.Select(r => r.ActivityId)).IsEquivalentTo(new[] { Guid.Parse(Id(16)) });

        await browser.Start(changed, saved);
        await browser.Button("Start again").ClickAsync();
        await Assert.That((await browser.State()).Submissions).IsEqualTo(0);
        await Assert.That(browser.Errors).IsEmpty();
    }

    [Test]
    public async Task The_keyboard_and_a_narrow_screen_reach_everything()
    {
        await using var browser = await Open(360, 740);
        await browser.Start(Lesson());
        var keyboard = browser.Page.Keyboard;
        var menu = browser.Page.Locator(".enl-menu");
        await Assertions.Expect(menu).ToBeHiddenAsync();

        async Task Tab(ILocator target)
        {
            for (var presses = 0; presses < 60; presses++)
            {
                if (await target.EvaluateAsync<bool>("e => e === document.activeElement")) return;
                await keyboard.PressAsync("Tab");
            }
            await Assertions.Expect(target).ToBeFocusedAsync();
        }

        await keyboard.PressAsync("Tab");
        await Assertions.Expect(browser.Page.GetByRole(AriaRole.Link, new() { Name = "Skip to lesson" })).ToBeFocusedAsync();
        await Tab(browser.Button("Menu"));
        await keyboard.PressAsync("Enter");
        await Assertions.Expect(menu).ToBeVisibleAsync();
        await keyboard.PressAsync("Escape");
        await Assertions.Expect(menu).ToBeHiddenAsync();
        await Assertions.Expect(browser.Button("Menu")).ToBeFocusedAsync();

        await Tab(browser.Button("Mark as done"));
        await keyboard.PressAsync("Space");
        await Assertions.Expect(browser.Button("Mark as done")).ToBeFocusedAsync();
        await Tab(browser.Button("Loading bay"));
        await keyboard.PressAsync("Enter");
        await Tab(browser.Button("Cold store"));
        await keyboard.PressAsync("Enter");
        await Tab(browser.Node(16).GetByRole(AriaRole.Radio).First);
        await keyboard.PressAsync("Space");
        await Tab(browser.Node(16).GetByRole(AriaRole.Button, new() { Name = "Check answer" }));
        await keyboard.PressAsync("Enter");
        await Assertions.Expect(browser.Node(16).Locator(".enl-feedback")).ToBeFocusedAsync();
        await Tab(browser.Button("Next"));
        await keyboard.PressAsync("Enter");
        await Assertions.Expect(browser.Heading(Demonstration)).ToBeFocusedAsync();
        var state = await browser.State();
        // Image, text, accordion, practice and, on arriving, the video.
        await Assert.That(state.CompletedActivities.Length).IsEqualTo(5);

        // Every page fits the width: nothing needs sideways scrolling.
        foreach (var page in new[] { Safety, Demonstration, Assessment })
        {
            await browser.Button("Menu").ClickAsync();
            await browser.Go(page);
            await Assertions.Expect(menu).ToBeHiddenAsync();
            await Assert.That(await browser.Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth"))
                .IsLessThanOrEqualTo(360);
        }

        // A theme changes the look and leaves the attempt alone.
        var before = (await browser.Snapshot()).ToJsonString();
        await browser.Page.EvaluateAsync("() => window.player.setTheme(window.themes.dark)");
        await Assertions.Expect(browser.Page.Locator(".enl-player")).ToHaveCSSAsync("background-color", "rgb(20, 23, 28)");
        await Assert.That((await browser.Snapshot()).ToJsonString()).IsEqualTo(before);

        await browser.Page.SetViewportSizeAsync(1280, 900);
        await Assertions.Expect(menu).ToBeVisibleAsync();
        await Assertions.Expect(browser.Button("Menu")).ToBeHiddenAsync();
        await Assert.That(browser.Errors).IsEmpty();
    }

    [Test]
    public async Task A_course_that_cannot_be_completed_is_refused()
    {
        await using var browser = await Open();
        JsonNode Node(JsonObject course, int n) => course["nodes"]!.AsArray().Single(x => (string)x!["id"]! == Id(n))!;
        (string Why, Action<JsonObject> Break)[] broken =
        [
            ("does not have", c => Node(c, 13)["activity"]!["moduleId"] = "org.example.unknown"),
            ("cannot be completed", c => Node(c, 13)["activity"]!["trigger"] = "submit"),
            ("invalid answer key", c => Node(c, 33)["activity"]!["data"]!["correct"] = new JsonArray(0, 1)),
            ("never be unlocked", c => Node(c, 30)["prerequisites"] = new JsonArray(Id(40))),
            ("distinct questions", c => c["assessment"]!["questions"] = new JsonArray(Id(33), Id(33))),
        ];
        foreach (var (why, change) in broken)
        {
            var course = Lesson();
            change(course);
            // Make the wrap-up activity required, so a prerequisite loop through it blocks completion.
            if (why == "never be unlocked") Node(course, 43)["activity"]!["required"] = true;
            await Assert.That(async () => await browser.Start(course)).Throws<PlaywrightException>()
                .WithMessageContaining(why);
        }
    }

    [Test]
    public async Task The_projection_delivers_every_bundled_module_as_the_player_reads_it()
    {
        var expected = Lesson();
        var learner = LearnerJson.Read(Encoding.UTF8.GetBytes(expected.ToJsonString()), LearnerJson.Default.LearnerCourse);
        var nodes = learner.Nodes.Select(n => new CourseNode(n.Id, n.ParentId, Enum.Parse<NodeKind>(n.Kind, true),
            n.Title, n.ReadingOrder, n.Prerequisites, n.Links, n.AssetIds, n.Activity is { } a
                ? new(a.ModuleId, a.SchemaVersion, a.Required, a.Trigger, Encoding.UTF8.GetBytes(a.Data.GetRawText()))
                : null)).ToArray();
        var source = new CourseContent(new(learner.CourseId, learner.Revision, learner.Title), nodes,
            learner.Assets.Select(a => new Asset(a.Id, $"assets/originals/{Path.GetFileName(a.Path)}", a.Sha256, a.MediaType))
                .ToArray(),
            new(learner.Assessment!.Questions, learner.Assessment.PassPercent, learner.Assessment.MaxSubmissions));

        var json = JsonSerializer.Serialize(LearnerProjection.Create(source), LearnerJson.Default.LearnerCourse);
        await Assert.That(JsonNode.DeepEquals(JsonNode.Parse(json), expected)).IsTrue();
    }
}
