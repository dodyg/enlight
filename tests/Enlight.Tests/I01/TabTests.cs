using System.Text.Json;
using System.Text.Json.Nodes;
using Enlight.Application;
using Enlight.Contracts;
using Goo;
using Microsoft.Playwright;

namespace Enlight.Tests.I01;

[NotInParallel]
public sealed class TabTests : HeadlessEditor
{
    [Test]
    public void An_author_adds_tabs_and_names_them()
    {
        Open(height: 2000);
        SelectText();
        var id = Desk.InsertParts(Desk.Children(Block.Id)[0].Id, LearnerContract.TabsModule, "Tabs",
            new("First tab", ""), new("Second tab", "")).Node!.Value;
        Frame();
        Press(Key.Down);
        Wait(() => Has(AccessibilityRole.Button, "Add a tab"));
        Click(AccessibilityRole.Button, "Add a tab");
        Wait(() => Desk.FieldsOf(Desk.Find(id)!).Sections is { Length: 3 });
        Must(Desk.Findings.Length == 0, string.Join(' ', Desk.Findings.Select(f => f.Message)));
    }

    [Test]
    public async Task A_learner_moves_by_keyboard_completes_and_returns_to_the_same_tab()
    {
        var course = Templates.Blank("Tabs");
        var block = course.Nodes.First(n => n.Kind == NodeKind.Block);
        var node = new CourseNode(Guid.NewGuid(), block.Id, NodeKind.Component, "Stages",
            course.Nodes.Count(n => n.ParentId == block.Id), [], [], [], new(LearnerContract.TabsModule, 1, true, "open",
                JsonSerializer.SerializeToUtf8Bytes(new AccordionData([new("Before", "Check."), new("During", "Walk."),
                    new("After", "Report.")]), LessonJson.Default.AccordionData)));
        course = course with { Nodes = [.. course.Nodes, node] };
        await Assert.That(CourseRules.Check(course)).IsEmpty();
        var json = JsonNode.Parse(JsonSerializer.SerializeToUtf8Bytes(LearnerProjection.Create(course),
            LearnerJson.Default.LearnerCourse))!.AsObject();

        await using var browser = await L02.Browser.Open();
        await browser.Start(json);
        var tabs = browser.Page.GetByRole(AriaRole.Tab);
        // The title stands above the tabs, not beside them.
        var title = (await browser.Page.GetByRole(AriaRole.Heading, new() { Name = "Stages" }).BoundingBoxAsync())!;
        await Assert.That((await tabs.Nth(0).BoundingBoxAsync())!.Y).IsGreaterThan(title.Y + title.Height - 1);
        await tabs.Nth(0).FocusAsync();
        await browser.Page.Keyboard.PressAsync("ArrowRight");
        await Assert.That((await browser.State()).CompletedActivities).DoesNotContain(node.Id);
        await browser.Page.Keyboard.PressAsync("End");
        await Assert.That((await browser.State()).CompletedActivities).Contains(node.Id);
        await Assertions.Expect(browser.Page.GetByRole(AriaRole.Tabpanel)).ToHaveTextAsync("Report.");

        await browser.Start(json, await browser.Snapshot());
        await Assertions.Expect(browser.Page.GetByRole(AriaRole.Tab, new() { Name = "After" }))
            .ToHaveAttributeAsync("aria-selected", "true");
    }
}
