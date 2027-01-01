using System.Text.Json;
using System.Text.Json.Nodes;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Enlight.Storage;
using Goo;
using Microsoft.Playwright;

namespace Enlight.Tests.Y02;

// Question banks: what an author sets, what a course is refused for, and what a learner is asked.
[NotInParallel]
public sealed class BankTests : HeadlessEditor
{
    private static CourseNode Question(Guid block, int order, string name) => new(Guid.NewGuid(), block, NodeKind.Component,
        name, order, [], [], [], new(Templates.QuizModule, 1, false, "submit", JsonSerializer.SerializeToUtf8Bytes(
            new QuizQuestion($"{name}?", ["Yes", "No"], [0]), LessonJson.Default.QuizQuestion)));

    // One page with three safety and four equipment questions: two and three of them are drawn.
    private static (CourseContent Course, Guid[] Safety, Guid[] Equipment) Banked()
    {
        var course = Templates.Blank("Banks");
        var block = course.Nodes.First(n => n.Kind == NodeKind.Block);
        var held = course.Nodes.Count(n => n.ParentId == block.Id);
        var questions = Enumerable.Range(0, 7).Select(i =>
            Question(block.Id, held + i, i < 3 ? $"Safety {i + 1}" : $"Equipment {i - 2}")).ToArray();
        var ids = questions.Select(q => q.Id).ToArray();
        var (safety, equipment) = (ids[..3], ids[3..]);
        return (course with
        {
            Nodes = [.. course.Nodes, .. questions],
            Assessment = new(ids, 80, 3)
                { Draws = [new("Safety", 2, safety), new("Equipment", 3, equipment)] },
        }, safety, equipment);
    }

    [Test]
    public async Task A_bank_too_small_is_refused_and_an_attempt_counts_only_what_it_is_asked()
    {
        var (course, _, equipment) = Banked();
        await Assert.That(CourseRules.Check(course).Where(f => f.Message.Contains("bank"))).IsEmpty();
        await Assert.That(CourseRules.Asked(course.Assessment!)).IsEqualTo(5);
        var learner = LearnerProjection.Create(course);
        var all = learner with { Assessment = learner.Assessment! with { Draws = null } };
        // Two of the questions are never written, and the five drawn are named: eight characters each, and quotes.
        await Assert.That(SavedProgress.Bound(learner)).IsEqualTo(SavedProgress.Bound(all) - 2 * 19 + 5 * 8 + 3);

        var short_ = course with
        {
            Assessment = course.Assessment! with
                { Draws = [course.Assessment!.Draws![0], new("Equipment", 3, equipment[..2])] },
        };
        await Assert.That(CourseRules.Check(short_).Select(f => f.Message))
            .Contains("The bank “Equipment” draws 3 but holds only 2.");
    }

    [Test]
    public async Task A_learner_keeps_the_questions_across_resume_and_retry()
    {
        var (course, safety, equipment) = Banked();
        var json = JsonNode.Parse(JsonSerializer.SerializeToUtf8Bytes(LearnerProjection.Create(course),
            LearnerJson.Default.LearnerCourse))!.AsObject();
        await using var browser = await L02.Browser.Open();
        await browser.Start(json);
        var shownQuestions = browser.Page.Locator(".enl-question:visible");
        async Task<string[]> Shown() => [.. await shownQuestions.EvaluateAllAsync<string[]>(
            "nodes => nodes.map(n => n.dataset.node)")];
        await Assertions.Expect(shownQuestions).ToHaveCountAsync(5);
        var first = await Shown();
        await Assert.That(first.Count(id => safety.Contains(Guid.Parse(id)))).IsEqualTo(2);
        await Assert.That(first.Count(id => equipment.Contains(Guid.Parse(id)))).IsEqualTo(3);

        for (var i = 0; i < 2; i++)
            await shownQuestions.Nth(i).GetByLabel("Yes", new() { Exact = true }).CheckAsync();
        var saved = await browser.Snapshot();
        await Assert.That(saved["drawn"]!.AsArray().Count).IsEqualTo(5);

        await browser.Start(json, saved);
        await Assertions.Expect(shownQuestions).ToHaveCountAsync(5);
        await Assert.That(await Shown()).IsEquivalentTo(first);
        for (var i = 0; i < 5; i++)
            await shownQuestions.Nth(i).GetByLabel(i < 2 ? "Yes" : "No", new() { Exact = true }).CheckAsync();
        await browser.Button("Submit answers").ClickAsync();
        await Assert.That((await browser.State()).BestPercent).IsEqualTo(40);
        await browser.Button("Try again").ClickAsync();
        await Assert.That(await Shown()).IsEquivalentTo(first);

        // As an LMS keeps it, and back.
        var round = await browser.Page.EvaluateAsync<string>(@"async () => {
            const { encode, decode } = await import('./dist/delivery/codec.js');
            const state = window.player.session.snapshot();
            return JSON.stringify([state.drawn, decode(encode(state), window.player.session.course.source).drawn]);
        }");
        var pair = JsonNode.Parse(round)!.AsArray();
        await Assert.That(pair[1]!.ToJsonString()).IsEqualTo(pair[0]!.ToJsonString());
        await Assert.That(browser.Errors).IsEmpty();
    }

    [Test]
    public void The_page_puts_a_question_in_a_bank_and_removing_it_takes_it_out()
    {
        Open();
        var question = Desk.Course.Assessment!.Questions[0];
        Press(Key.K, KeyModifiers.Primary);
        host!.TypeText("Question banks");
        Frame();
        Press(Key.Enter);
        Click(AccessibilityRole.TextInput, "Topic of question 1");
        host!.TypeText("Safety");
        Press(Key.Enter);
        Wait(() => Desk.Course.Assessment!.Draws is [{ Topic: "Safety", Count: 1 }]);

        Click(AccessibilityRole.TextInput, "Questions to draw from Safety");
        Press(Key.A, KeyModifiers.Primary);
        host!.TypeText("2");
        Press(Key.Enter);
        Wait(() => Desk.Course.Assessment!.Draws![0].Count == 2);
        Must(Desk.Findings.Any(f => f.Message.Contains("holds only 1")), "A bank too small is reported.");

        Must(Desk.SetGraded(question, false).Problem is null, "Ungraded.");
        Must(Desk.Course.Assessment is null, "Nothing is graded.");
        Must(Desk.Undo().Problem is null && Desk.Course.Assessment!.Draws![0].Count == 2, "Undo returns the bank.");
    }
}
