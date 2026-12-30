using System.Text.Json;
using System.Text.Json.Nodes;
using Enlight.Plugin.Abstractions;
using Microsoft.Playwright;
using Enlight.Application;
using Enlight.Contracts;

namespace Enlight.Tests.ASMT02;

public sealed class SourceTests
{
    [Test]
    public async Task Each_type_reads_its_example_and_refuses_what_is_wrong()
    {
        foreach (var (module, _) in ExerciseTypes.All)
            await Assert.That(ExerciseSources.Read(module, ExerciseSources.Example(module)).Problem).IsNull();
        static string? Wrong(string module, string source) => ExerciseSources.Read(module, new("Q", source)).Problem;
        await Assert.That(Wrong(LearnerContract.NumericModule, "about ten")).IsNotNull();
        await Assert.That(Wrong(LearnerContract.BlanksModule, "No gaps here.")).IsNotNull();
        await Assert.That(Wrong(LearnerContract.MatchingModule, "a = x\nb = x")).IsNotNull();
        await Assert.That(Wrong(LearnerContract.PinModule, "alt: x\nA @ 1, 2\nB @ 3, 4")).IsNotNull();
        await Assert.That(Wrong(LearnerContract.ShortAnswerModule, "")).IsNotNull();
    }

    [Test]
    public async Task What_the_learner_receives_does_not_show_the_order_of_the_key()
    {
        var data = ExerciseSources.Read(LearnerContract.OrderingModule, new("Q", "a\nb\nc")).Data!;
        await Assert.That(string.Join("", data.Choices)).IsNotEqualTo("abc");
        await Assert.That(string.Join("", data.Correct.Select(i => data.Choices[i]))).IsEqualTo("abc");
    }
}

[NotInParallel]
public sealed class EditorTests : HeadlessEditor
{
    [Test]
    public void An_inserted_question_can_be_written_graded_and_undone()
    {
        Open(height: 1600);
        SelectText();
        var node = Desk.InsertExercise(Desk.Children(Block.Id)[0].Id, LearnerContract.NumericModule).Node!.Value;
        var fields = Desk.FieldsOf(Desk.Find(node)!) with { Question = "Speed?", Text = "12 ± 1" };
        var (changed, problem) = Desk.Compose(Desk.Find(node)!, fields);
        Must(problem is null, problem ?? "");
        Desk.Type(changed!);
        Must(Desk.Compose(Desk.Find(node)!, fields with { Text = "fast" }).Problem is not null, "A word is no number.");
        Must(Desk.SetGraded(node, true).Problem is null, "A typed answer can be graded.");
        Must(Desk.SetMultiple(node, true).Problem is not null, "It has no choices to tick.");
        Must(Desk.Course.Assessment!.Questions.Contains(node), "It is in the assessment.");
    }
}

[NotInParallel]
public sealed class PlayerTests
{
    [Test]
    public async Task Every_type_is_answered_graded_and_resumed_from_the_saved_text()
    {
        var course = Templates.Blank("Types");
        var block = course.Nodes.First(n => n.Kind == NodeKind.Block);
        var order = course.Nodes.Count(n => n.ParentId == block.Id);
        var image = new Asset(Guid.NewGuid(), $"assets/originals/{new string('a', 64)}.png", new string('a', 64), "image/png");
        var added = ExerciseTypes.All.Select(t => new CourseNode(Guid.NewGuid(), block.Id, NodeKind.Component, t.Name,
            order++, [], [], t.Module == LearnerContract.PinModule ? [image.Id] : [], new(t.Module, 1, true, "submit",
                JsonSerializer.SerializeToUtf8Bytes(ExerciseSources.Example(t.Module), LessonJson.Default.ExerciseSource))))
            .ToArray();
        var graded = added.Where(n => LearnerContract.IsExercise(n.Activity!.ModuleId)).Select(n => n.Id).ToArray();
        course = course with
        {
            Nodes = [.. course.Nodes, .. added], Assets = [.. course.Assets, image],
            Assessment = new(graded, 100, 2),
        };
        await Assert.That(CourseRules.Check(course)).IsEmpty();
        var learner = LearnerProjection.Create(course);
        await Assert.That(SavedProgress.Bound(learner)).IsLessThan(4096);
        var json = JsonNode.Parse(JsonSerializer.SerializeToUtf8Bytes(learner, LearnerJson.Default.LearnerCourse))!.AsObject();

        await using var browser = await L02.Browser.Open();
        await browser.Start(json);
        var page = browser.Page;
        ILocator Part(string module) => page.Locator($"[data-node='{added.First(n => n.Activity!.ModuleId == module).Id}']");
        Task Pick(string module, string thing, string option) => Part(module).Locator("label")
            .Filter(new() { HasText = thing }).Locator("select").SelectOptionAsync(new SelectOptionValue { Label = option });

        await Part(LearnerContract.ShortAnswerModule).GetByLabel("Your answer").FillAsync("  Safety   Helmet ");
        await Part(LearnerContract.NumericModule).GetByLabel("Your answer").FillAsync("8");
        await Part(LearnerContract.BlanksModule).GetByLabel("Gap 1").FillAsync("painted");
        await Pick(LearnerContract.CategorizeModule, "Helmet", "Protective equipment");
        await Pick(LearnerContract.CategorizeModule, "Forklift", "Vehicle");
        await Pick(LearnerContract.MatchingModule, "Red circle", "Forbidden");
        await Pick(LearnerContract.MatchingModule, "Blue circle", "Required");
        var ordering = Part(LearnerContract.OrderingModule);
        string[] steps = ["Stop the vehicle", "Apply the brake", "Step down"];
        for (var at = 0; at < steps.Length; at++)
            for (var tries = 0; tries < 3 && !(await ordering.Locator("li span").Nth(at).InnerTextAsync()).Equals(steps[at]); tries++)
                await ordering.GetByRole(AriaRole.Button, new() { Name = $"Move up: {steps[at]}" }).ClickAsync();
        await Part(LearnerContract.PinModule).GetByLabel("1. Exit").CheckAsync();
        foreach (var list in await Part(LearnerContract.SurveyModule).Locator("select").AllAsync())
            await list.SelectOptionAsync(new SelectOptionValue { Label = "Agree" });
        await Part(LearnerContract.SurveyModule).GetByRole(AriaRole.Button, new() { Name = "Send answers" }).ClickAsync();

        var kept = await browser.Snapshot();
        var round = await page.EvaluateAsync<string>("""
            async ([course, state]) => {
                const { encode, decode } = await import('./dist/delivery/codec.js');
                return JSON.stringify(decode(encode(JSON.parse(state)), JSON.parse(course)));
            }
            """, new[] { json.ToJsonString(), kept.ToJsonString() });
        await browser.Start(json, JsonNode.Parse(round));
        await page.GetByRole(AriaRole.Button, new() { Name = "Submit answers" }).ClickAsync();
        var state = await browser.State();
        await Assert.That(state.BestPercent).IsEqualTo(100d);
        await Assert.That(state.CompletedActivities).Contains(added[^1].Id);
        await Assert.That(browser.Errors).IsEmpty();
    }
}
