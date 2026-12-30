using System.Text.Json;
using System.Text.Json.Nodes;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Goo;
using Microsoft.Playwright;

namespace Enlight.Tests.I03;

// Places on an image: what an author sets and what a learner can do with them.
[NotInParallel]
public sealed class HotspotTests : HeadlessEditor
{
    private static string Picture => Warehouse.Media("crossing.png");

    private Guid Insert()
    {
        var asset = Desk.Import(Picture).Node!.Value;
        SelectText();
        var made = Desk.InsertHotspots(asset, Desk.Children(Block.Id)[0].Id, "Crossing");
        Must(made.Problem is null, made.Problem ?? "");
        return made.Node!.Value;
    }

    [Test]
    public void An_author_places_a_mark_and_the_module_adds_the_command()
    {
        Open();
        var id = Insert();
        Must(launcher!.Modules.Tools.Commands.Any(c => c.Declaration.Id == DesktopModules.Hotspots),
            "The module's command is offered.");
        // The inspector of the new component, with a click on the picture moving the place.
        Frame();
        Press(Key.Down);
        Wait(() => Has(AccessibilityRole.Group, "Place on the picture"));
        Click(AccessibilityRole.Group, "Place on the picture");
        Wait(() => Desk.FieldsOf(Desk.Find(id)!).Spots is [{ X: > 45 and < 55, Y: > 45 and < 55 }]);

        var node = Desk.Find(id)!;
        var fields = Desk.FieldsOf(node);
        var (outside, problem) = Desk.Compose(node, fields with { Spots = [new("Line", "", 101, 0)] });
        Must(outside is null && problem!.Contains("0 to 100"), "A place off the picture is refused.");
        Must(Desk.Compose(node, fields with { Alt = " " }).Node is null, "A picture needs a description.");
    }

    [Test]
    public async Task A_learner_opens_every_place_and_resumes_where_they_were()
    {
        var course = Templates.Blank("Hotspots");
        var block = course.Nodes.First(n => n.Kind == NodeKind.Block);
        var bytes = File.ReadAllBytes(Picture);
        var digest = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
        var asset = new Asset(Guid.NewGuid(), $"assets/{digest}.png", digest, "image/png");
        var marked = new CourseNode(Guid.NewGuid(), block.Id, NodeKind.Component, "Crossing",
            course.Nodes.Count(n => n.ParentId == block.Id), [], [], [asset.Id],
            new(LearnerContract.HotspotsModule, 1, true, "open", JsonSerializer.SerializeToUtf8Bytes(
                new HotspotData("A marked crossing.", "", [new("Line", "Stop here.", 20, 80), new("Truck", "Wait for it.", 60, 50)]),
                LessonJson.Default.HotspotData)));
        course = course with { Nodes = [.. course.Nodes, marked], Assets = [asset] };
        await Assert.That(CourseRules.Check(course)).IsEmpty();
        var learner = LearnerProjection.Create(course);
        await Assert.That(SavedProgress.Bound(learner)).IsLessThan(4096);
        var json = JsonNode.Parse(JsonSerializer.SerializeToUtf8Bytes(learner, LearnerJson.Default.LearnerCourse))!.AsObject();

        await using var browser = await L02.Browser.Open();
        await browser.Start(json);
        var component = browser.Page.Locator($"[data-node='{marked.Id}']");
        await browser.Button("Place 2: Truck").ClickAsync();
        await Assertions.Expect(component.GetByText("Wait for it.")).ToBeVisibleAsync();
        await Assert.That((await browser.State()).CompletedActivities).DoesNotContain(marked.Id);
        var saved = await browser.Snapshot();
        await browser.Start(json, saved);
        await Assertions.Expect(browser.Button("Place 2: Truck")).ToHaveAttributeAsync("aria-expanded", "true");
        // The list opens the same places as the picture.
        await component.GetByRole(AriaRole.Button, new() { Name = "Line", Exact = true }).ClickAsync();
        await Assertions.Expect(browser.Button("Place 1: Line")).ToHaveAttributeAsync("aria-expanded", "true");
        await Assert.That((await browser.State()).CompletedActivities).Contains(marked.Id);
        var round = await browser.Page.EvaluateAsync<string>(@"async () => {
            const { encode, decode } = await import('./dist/delivery/codec.js');
            const session = window.player.session, state = session.snapshot();
            const back = decode(encode(state), session.course.source);
            // The mask keeps which places are open, not the order they were opened in.
            const [a, b] = [state.moduleStates, back.moduleStates].map(list =>
                JSON.stringify(list, (name, value) => Array.isArray(value) && typeof value[0] === 'number' ? [...value].sort() : value));
            return a === b ? '' : a + ' / ' + b;
        }");
        await Assert.That(round).IsEqualTo("");
        await Assert.That(browser.Errors).IsEmpty();
    }
}
