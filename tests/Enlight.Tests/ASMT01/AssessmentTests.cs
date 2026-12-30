using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Microsoft.Playwright;

namespace Enlight.Tests.ASMT01;

[NotInParallel]
public sealed class AssessmentTests : HeadlessEditor
{
    private static CourseContent Graded(out Guid first, out Guid second)
    {
        var course = Templates.Blank("Exam");
        var block = course.Nodes.First(n => n.Kind == NodeKind.Block);
        var order = course.Nodes.Count(n => n.ParentId == block.Id);
        CourseNode Question(string title, string module, object data) => new(Guid.NewGuid(), block.Id, NodeKind.Component,
            title, order++, [], [], [], new(module, 1, true, "submit", data is QuizQuestion quiz
                ? JsonSerializer.SerializeToUtf8Bytes(quiz, LessonJson.Default.QuizQuestion)
                : JsonSerializer.SerializeToUtf8Bytes((ExerciseSource)data, LessonJson.Default.ExerciseSource)));
        var heavy = Question("Heavy", LearnerContract.QuizModule, new QuizQuestion("Pick A.", ["A", "B"], [0]) { Hint = "First one." });
        var light = Question("Light", LearnerContract.CategorizeModule, new ExerciseSource("Sort.", "a = x\nb = y"));
        (first, second) = (heavy.Id, light.Id);
        return course with
        {
            Nodes = [.. course.Nodes, heavy, light],
            Assessment = new([heavy.Id, light.Id], 80, 2)
            {
                Rules = new(Partial: true, Shuffle: true, Minutes: 1, ExtraTime: true) { Weights = [new(heavy.Id, 3)] },
            },
        };
    }

    [Test]
    public async Task Boundary_scores_weigh_the_points()
    {
        var scores = AssessmentSimulation.Run(Graded(out _, out _));
        await Assert.That(scores.First(s => s.Case == "Only “Light” wrong").Percent).IsEqualTo(75d);
        await Assert.That(scores.First(s => s.Case == "Everything right").Passes).IsTrue();
    }

    [Test]
    public async Task A_timed_weighted_attempt_gives_part_credit_and_submits_when_time_is_up()
    {
        var course = Graded(out var heavy, out var light);
        var learner = LearnerProjection.Create(course);
        await Assert.That(SavedProgress.Bound(learner)).IsLessThan(4096);
        var json = JsonNode.Parse(JsonSerializer.SerializeToUtf8Bytes(learner, LearnerJson.Default.LearnerCourse))!.AsObject();
        await using var browser = await L02.Browser.Open();
        await browser.Start(json);
        var page = browser.Page;
        var answer = page.GetByRole(AriaRole.Radio, new() { Name = "A", Exact = true });
        await Assertions.Expect(answer).ToBeDisabledAsync();
        await page.GetByLabel("I need extra time").CheckAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Start the assessment" }).ClickAsync();
        await Assertions.Expect(page.Locator(".enl-clock")).ToContainTextAsync("Time left 1:");
        await answer.CheckAsync();
        await page.Locator("label").Filter(new() { HasText = "a" }).Locator("select").First.SelectOptionAsync("0");

        // What was used comes back with the attempt.
        await page.EvaluateAsync("() => window.player.session.passTime(20)");
        var kept = await browser.Snapshot();
        var round = await page.EvaluateAsync<string>("""
            async ([course, state]) => {
                const { encode, decode } = await import('./dist/delivery/codec.js');
                return JSON.stringify(decode(encode(JSON.parse(state)), JSON.parse(course)));
            }
            """, new[] { json.ToJsonString(), kept.ToJsonString() });
        await browser.Start(json, JsonNode.Parse(round));
        await Assert.That((await browser.State()).Elapsed ?? 0).IsGreaterThanOrEqualTo(20);
        await page.EvaluateAsync("() => window.player.session.passTime(100)");
        var state = await browser.State();
        await Assert.That(state.Submissions).IsEqualTo(1);
        // Three points for the first, and half of one for the second with one row of two right.
        await Assert.That(state.BestPercent).IsEqualTo(87.5d);
        await Assert.That(browser.Errors).IsEmpty();
    }

    [Test]
    public async Task A_handout_is_a_PDF_in_both_copies()
    {
        Open();
        var folder = Directory.CreateTempSubdirectory("enlight-pdf-").FullName;
        foreach (var instructor in new[] { false, true })
        {
            var path = Path.Combine(folder, $"{instructor}.pdf");
            await Assert.That(Desk.WritePdf(path, [], instructor)).IsGreaterThan(0);
            await Assert.That(Encoding.ASCII.GetString(File.ReadAllBytes(path), 0, 5)).IsEqualTo("%PDF-");
        }
    }
}
