using System.Text.Json;
using System.Text.Json.Nodes;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Goo;
using Microsoft.Playwright;

namespace Enlight.Tests.I10;

// A video with stops: what an author sets and what a learner meets.
[NotInParallel]
public sealed class VideoTests : HeadlessEditor
{
    [Test]
    public void An_author_adds_stops_and_a_copy_links_to_the_copy()
    {
        Open(height: 2000);
        var asset = Desk.Import(Warehouse.Media("stop.mp4")).Node!.Value;
        SelectText();
        var id = Desk.InsertInteractiveVideo(asset, Desk.Children(Block.Id)[0].Id, "Demonstration").Node!.Value;
        Frame();
        Press(Key.Down);
        Wait(() => Has(AccessibilityRole.Button, "Add a question"));
        Click(AccessibilityRole.Button, "Add a question");
        Click(AccessibilityRole.Button, "Add a link");
        Wait(() => Desk.FieldsOf(Desk.Find(id)!).Cues is [{ Kind: "question" }, { Kind: "link" }]);
        Must(Desk.Findings.Length == 0, string.Join(' ', Desk.Findings.Select(f => f.Message)));

        var lesson = Lesson.Id;
        var copy = Desk.Duplicate(lesson).Node!.Value;
        var copied = Desk.Course.Nodes.Single(n => Desk.PageOf(n.Id) == copy
            && n.Activity?.ModuleId == LearnerContract.InteractiveVideoModule);
        Must(Desk.FieldsOf(copied).Cues![1].Page == copy.ToString("D"), "The copy's link stays in the copy.");
    }

    [Test]
    public async Task A_learner_stops_answers_and_resumes_without_answering_twice()
    {
        var course = Templates.Blank("Video");
        var block = course.Nodes.First(n => n.Kind == NodeKind.Block);
        var bytes = File.ReadAllBytes(Warehouse.Media("stop.mp4"));
        var digest = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
        var asset = new Asset(Guid.NewGuid(), $"assets/{digest}.mp4", digest, "video/mp4");
        var node = new CourseNode(Guid.NewGuid(), block.Id, NodeKind.Component, "Demonstration",
            course.Nodes.Count(n => n.ParentId == block.Id), [], [], [asset.Id],
            new(LearnerContract.InteractiveVideoModule, 1, true, "completed", JsonSerializer.SerializeToUtf8Bytes(
                new InteractiveVideoData("", "A vehicle stops.", [
                    new(2, "question", "Where does it stop?", "", ["At the line", "Past it"], [0], ""),
                    new(4, "note", "Remember", "Always wait.", [], [], "")]),
                LessonJson.Default.InteractiveVideoData)));
        course = course with { Nodes = [.. course.Nodes, node], Assets = [asset] };
        await Assert.That(CourseRules.Check(course)).IsEmpty();
        var learner = LearnerProjection.Create(course);
        await Assert.That(SavedProgress.Bound(learner)).IsLessThan(4096);
        var json = JsonNode.Parse(JsonSerializer.SerializeToUtf8Bytes(learner, LearnerJson.Default.LearnerCourse))!.AsObject();

        await using var browser = await L02.Browser.Open();
        await browser.Start(json);
        // The position is set by hand, so that no video codec is needed.
        const string play = @"at => {
            const video = document.querySelector('video');
            Object.defineProperty(video, 'currentTime', { configurable: true, get: () => window.at, set: v => window.at = v });
            window.at = at;
            video.dispatchEvent(new Event('timeupdate'));
        }";
        await browser.Page.EvaluateAsync(play, 3);
        var panel = browser.Page.Locator(".enl-cue");
        await Assertions.Expect(panel).ToContainTextAsync("Where does it stop?");
        await Assert.That(await browser.Page.EvaluateAsync<double>("window.at")).IsEqualTo(2);
        await panel.GetByLabel("At the line").CheckAsync();
        await panel.GetByRole(AriaRole.Button, new() { Name = "Check answer" }).ClickAsync();
        await Assertions.Expect(panel).ToContainTextAsync("Correct.");
        await Assert.That((await browser.State()).CompletedActivities).Contains(node.Id);
        await browser.Page.EvaluateAsync(play, 12);

        var saved = await browser.Snapshot();
        await browser.Start(json, saved);
        await Assertions.Expect(browser.Page.Locator(".enl-cues")).ToContainTextAsync("(answered)");
        await browser.Page.EvaluateAsync(play, 3);
        await Assertions.Expect(browser.Page.Locator(".enl-cue")).ToBeHiddenAsync();
        var round = await browser.Page.EvaluateAsync<string>(@"async () => {
            const { encode, decode } = await import('./dist/delivery/codec.js');
            const session = window.player.session, state = session.snapshot();
            const [a, b] = [state.moduleStates, decode(encode(state), session.course.source).moduleStates].map(l => JSON.stringify(l));
            return a === b ? '' : a + ' / ' + b;
        }");
        await Assert.That(round).IsEqualTo("");
        await Assert.That(browser.Errors.Where(e => !e.Contains("404") && !e.Contains("Failed to load"))).IsEmpty();
    }
}
