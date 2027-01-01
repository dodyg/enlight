using System.Text.Json;
using System.Text.Json.Nodes;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Goo;
using Microsoft.Playwright;

namespace Enlight.Tests.I02;

[NotInParallel]
public sealed class FlashcardTests : HeadlessEditor
{
    [Test]
    public void An_author_adds_a_card()
    {
        Open(height: 2000);
        SelectText();
        var id = Desk.InsertParts(Desk.Children(Block.Id)[0].Id, LearnerContract.FlashcardsModule, "Flashcards",
            new AccordionSection("Front", "Back")).Node!.Value;
        Frame();
        Press(Key.Down);
        Wait(() => Has(AccessibilityRole.Button, "Add a card"));
        Click(AccessibilityRole.Button, "Add a card");
        Wait(() => Desk.FieldsOf(Desk.Find(id)!).Sections is { Length: 2 });
        Must(Desk.Findings.Length == 0, string.Join(' ', Desk.Findings.Select(f => f.Message)));
    }

    [Test]
    public async Task A_learner_turns_every_card_marks_them_and_returns_to_them()
    {
        var course = Templates.Blank("Cards");
        var block = course.Nodes.First(n => n.Kind == NodeKind.Block);
        var node = new CourseNode(Guid.NewGuid(), block.Id, NodeKind.Component, "Terms",
            course.Nodes.Count(n => n.ParentId == block.Id), [], [], [], new(LearnerContract.FlashcardsModule, 1, true,
                "completed", JsonSerializer.SerializeToUtf8Bytes(new AccordionData([new("Dock leveller", "A ramp."),
                    new("Bay", "A loading place.")]), LessonJson.Default.AccordionData)));
        course = course with { Nodes = [.. course.Nodes, node] };
        await Assert.That(CourseRules.Check(course)).IsEmpty();
        var learner = LearnerProjection.Create(course);
        await Assert.That(SavedProgress.Bound(learner)).IsLessThan(4096);
        var json = JsonNode.Parse(JsonSerializer.SerializeToUtf8Bytes(learner, LearnerJson.Default.LearnerCourse))!.AsObject();

        await using var browser = await L02.Browser.Open();
        await browser.Start(json);
        var page = browser.Page;
        Task Press(string name) => page.GetByRole(AriaRole.Button, new() { Name = name, Exact = true }).ClickAsync();
        await Press("Turn card");
        await Assertions.Expect(page.GetByRole(AriaRole.Status).Filter(new() { HasText = "A ramp." })).ToBeVisibleAsync();
        await Press("I knew it");
        await Assert.That((await browser.State()).CompletedActivities).DoesNotContain(node.Id);
        await Press("Turn card");
        await Press("See again");
        await Assert.That((await browser.State()).CompletedActivities).Contains(node.Id);

        await browser.Start(json, await browser.Snapshot());
        await Assertions.Expect(page.Locator(".enl-component").Filter(new() { HasText = "1 of 2 known." })).ToHaveCountAsync(1);
        await Press("Only cards to see again");
        await Assertions.Expect(page.Locator(".enl-card-front")).ToHaveTextAsync("Bay");
    }
}
