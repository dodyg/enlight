using System.Text.Json;
using System.Text.Json.Nodes;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Microsoft.Playwright;

namespace Enlight.Tests.I04;

[NotInParallel]
public sealed class SequenceTests
{
    [Test]
    public async Task A_timeline_reads_in_order_a_process_completes_and_a_term_opens()
    {
        var course = Templates.Blank("Sequences");
        var block = course.Nodes.First(n => n.Kind == NodeKind.Block);
        var order = course.Nodes.Count(n => n.ParentId == block.Id);
        CourseNode Node(string module, string title, string trigger, params AccordionSection[] parts) =>
            new(Guid.NewGuid(), block.Id, NodeKind.Component, title, order++, [], [], [], new(module, 1, true, trigger,
                JsonSerializer.SerializeToUtf8Bytes(new AccordionData(parts), LessonJson.Default.AccordionData)));
        var timeline = Node(LearnerContract.TimelineModule, "History", "view", new("2024 | Opened", "The dock opened."), new("2025 | Grew", ""));
        var process = Node(LearnerContract.ProcessModule, "Parking", "open", new("Stop", "Stop at the dock leveller."), new("Brake", "Apply it."));
        var glossary = Node(LearnerContract.GlossaryModule, "Words", "view", new AccordionSection("Dock leveller", "A ramp that meets a truck."));
        course = course with { Nodes = [.. course.Nodes, timeline, process, glossary] };
        await Assert.That(CourseRules.Check(course)).IsEmpty();
        var learner = LearnerProjection.Create(course);
        await Assert.That(SavedProgress.Bound(learner)).IsLessThan(4096);
        var json = JsonNode.Parse(JsonSerializer.SerializeToUtf8Bytes(learner, LearnerJson.Default.LearnerCourse))!.AsObject();

        await using var browser = await L02.Browser.Open();
        await browser.Start(json);
        var page = browser.Page;
        await Assertions.Expect(page.Locator(".enl-timeline li")).ToHaveCountAsync(2);
        await Assertions.Expect(page.Locator(".enl-when").First).ToHaveTextAsync("2024");
        await page.GetByRole(AriaRole.Button, new() { Name = "Next step" }).ClickAsync();
        await Assert.That((await browser.State()).CompletedActivities).Contains(process.Id);
        await page.GetByRole(AriaRole.Button, new() { Name = "Back" }).ClickAsync();
        await page.Locator(".enl-term").ClickAsync();
        await Assertions.Expect(page.GetByRole(AriaRole.Dialog)).ToContainTextAsync("A ramp that meets a truck.");
        await page.GetByRole(AriaRole.Button, new() { Name = "Close" }).ClickAsync();
        await Assertions.Expect(page.Locator(".enl-term")).ToBeFocusedAsync();
        await Assert.That(browser.Errors).IsEmpty();
    }
}
