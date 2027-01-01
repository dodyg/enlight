using System.Text.Json;
using System.Text.Json.Nodes;
using Enlight.Application;
using Enlight.Contracts;
using Goo;
using Microsoft.Playwright;

namespace Enlight.Tests.I06;

[NotInParallel]
public sealed class CarouselTests : HeadlessEditor
{
    [Test]
    public async Task Items_keep_their_pictures_and_are_browsed_by_the_learner()
    {
        var (json, id) = Author();
        // Release Goo on its owner thread before Playwright resumes on another thread.
        host!.Dispose();
        host = null;

        await using var browser = await L02.Browser.Open();
        await browser.Start(json);
        var page = browser.Page;
        await Assertions.Expect(page.GetByRole(AriaRole.Img, new() { Name = "A vehicle behind a line" })).ToBeVisibleAsync();
        await Assertions.Expect(page.GetByText("Item 1 of 2")).ToBeVisibleAsync();
        await page.Locator(".enl-carousel").GetByRole(AriaRole.Button, new() { Name = "Next", Exact = true }).ClickAsync();
        await Assertions.Expect(page.GetByText("Item 2 of 2")).ToBeVisibleAsync();
        await Assert.That((await browser.State()).CompletedActivities).Contains(id);
        await page.Keyboard.PressAsync("ArrowLeft");
        await Assertions.Expect(page.GetByText("Item 1 of 2")).ToBeVisibleAsync();
        await Assert.That(browser.Errors).IsEmpty();
    }

    // The headless editor stays on one thread, so the authoring half is not asynchronous.
    private (JsonObject, Guid) Author()
    {
        Open(height: 2000);
        SelectText();
        Desk desk = Desk;
        var text = desk.Children(Block.Id)[0];
        workspace!.RunCommand(DesktopModules.Carousel);
        Frame();
        Must(Has(AccessibilityRole.TextInput, "Item 2 caption"), "The items are edited in the inspector.");
        Must(Has(AccessibilityRole.Button, "Picture for item 1"), "Each item takes a picture.");
        var carousel = desk.Course.Nodes.Single(n => n.Activity?.ModuleId == LearnerContract.CarouselModule);

        var picture = desk.Import(Warehouse.Media("crossing.png")).Node!.Value;
        var fields = Desk.FieldsOf(carousel);
        var items = fields.Sections!;
        items[0] = items[0] with { Picture = picture, Alt = "A vehicle behind a line" };
        var composed = Desk.Compose(carousel, fields with { Sections = items }).Node!;
        desk.Type(composed with { Activity = composed.Activity! with { Trigger = "open" } });
        Must(desk.Flush(), "Saved.");
        carousel = desk.Find(carousel.Id)!;
        Must(carousel.AssetIds.SequenceEqual([picture]), "The component holds the picture its item shows.");
        Must(MarkdownReferences.Remap(carousel.Activity, new Dictionary<Guid, Guid> { [picture] = text.Id })!
            .Payload.AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(text.Id.ToString("D"))) > 0, "A copy follows its files.");

        var learner = LearnerProjection.Create(desk.Course);
        var json = JsonNode.Parse(JsonSerializer.SerializeToUtf8Bytes(learner, LearnerJson.Default.LearnerCourse))!.AsObject();

        Must(desk.RemoveMedia(picture, true).Problem is null, "Removed.");
        carousel = desk.Find(carousel.Id)!;
        Must(carousel.AssetIds.Length == 0 && Desk.FieldsOf(carousel).Sections![0] is { Picture: null }, "The words stay.");
        return (json, carousel.Id);
    }
}
