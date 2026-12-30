using System.Text.Json;
using System.Text.Json.Nodes;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Microsoft.Playwright;

namespace Enlight.Tests.I12;

[NotInParallel]
public sealed class BranchingTests : HeadlessEditor
{
    [Test]
    public async Task A_scenario_that_cannot_end_or_leads_nowhere_is_refused()
    {
        static string? Wrong(string source) => ScenarioSources.Read(new("", source)).Problem;
        await Assert.That(Wrong(ScenarioSources.Example.Source)).IsNull();
        await Assert.That(Wrong("# a\n-> go => b\n# b\n-> back => a")).Contains("no ending");
        await Assert.That(Wrong("# a\n-> go => c\n# b")).Contains("no step");
        await Assert.That(Wrong("# a\n# b")).Contains("Nothing leads");
    }

    [Test]
    public async Task A_learner_reaches_an_ending_resumes_and_uses_the_tools()
    {
        var course = Templates.Blank("Crossing");
        var block = course.Nodes.First(n => n.Kind == NodeKind.Block);
        var node = new CourseNode(Guid.NewGuid(), block.Id, NodeKind.Component, "At the aisle",
            course.Nodes.Count(n => n.ParentId == block.Id), [], [], [], new(LearnerContract.ScenarioModule, 1, true,
                "completed", JsonSerializer.SerializeToUtf8Bytes(ScenarioSources.Example, LessonJson.Default.ExerciseSource)));
        course = course with { Nodes = [.. course.Nodes, node] };
        await Assert.That(CourseRules.Check(course)).IsEmpty();
        var learner = LearnerProjection.Create(course);
        await Assert.That(SavedProgress.Bound(learner)).IsLessThan(4096);
        var json = JsonNode.Parse(JsonSerializer.SerializeToUtf8Bytes(learner, LearnerJson.Default.LearnerCourse))!.AsObject();

        await using var browser = await L02.Browser.Open();
        await browser.Start(json);
        var page = browser.Page;
        await page.GetByRole(AriaRole.Button, new() { Name = "Cross quickly" }).ClickAsync();
        await browser.Start(json, await browser.Snapshot());
        await page.GetByRole(AriaRole.Button, new() { Name = "Think again" }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Wait at the line" }).ClickAsync();
        await Assert.That((await browser.State()).CompletedActivities).Contains(node.Id);

        await page.EvaluateAsync("() => window.player.setTheme({ tools: true })");
        await page.GetByRole(AriaRole.Button, new() { Name = "Tools", Exact = true }).ClickAsync();
        await page.GetByRole(AriaRole.Searchbox, new() { Name = "Search the course" }).FillAsync("forklift");
        await Assertions.Expect(page.Locator(".enl-tools li")).Not.ToHaveCountAsync(0);
        await page.GetByRole(AriaRole.Button, new() { Name = "Bookmark this lesson" }).ClickAsync();
        await page.GetByLabel("Your note on this lesson").FillAsync("Ask about the aisle");
        await Assertions.Expect(page.GetByRole(AriaRole.Button, new() { Name = "Remove this bookmark" })).ToBeVisibleAsync();
        await Assert.That(browser.Errors).IsEmpty();
    }

    [Test]
    public void Objectives_and_gaps_are_read_for_the_map()
    {
        Open(height: 1400);
        var page = Desk.Pages[0];
        Desk.SetObjective(page.Id, "Cross safely");
        Must(Desk.Objectives()[page.Id] == "Cross safely", "Kept.");
        Must(Desk.CoverageGaps().All(g => !g.Contains($"“{page.Title}” has no objective")), "Covered.");
        SelectText();
        workspace!.RunCommand("org.enlight.editor.map");
        Frame();
        Must(workspace.ToolOpen == "Course map", "Opened.");
    }
}
