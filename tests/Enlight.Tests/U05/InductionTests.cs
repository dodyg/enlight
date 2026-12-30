using System.Text.Json;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Tests.L02;
using Microsoft.Playwright;

namespace Enlight.Tests.U05;

public sealed class InductionTests
{
    [Test]
    public async Task Author_reopen_resume_and_retry_without_publishers()
    {
        using var fixture = new Warehouse();
        await fixture.Author();
        using var desk = fixture.Open();
        var original = Warehouse.Hash(desk);
        var course = JsonSerializer.SerializeToNode(LearnerProjection.Create(desk.Course), LearnerJson.Default.LearnerCourse)!.AsObject();
        await using var browser = await Browser.Open();
        foreach (var (file, type) in new[] { ("crossing.png", "image/png"), ("stop.mp4", "video/mp4"), ("stop.vtt", "text/vtt") })
            await browser.Page.RouteAsync("**/*" + Path.GetExtension(file), route =>
                route.FulfillAsync(new() { ContentType = type, BodyBytes = File.ReadAllBytes(Warehouse.Media(file)) }));
        ILocator Choice(string name) => browser.Page.GetByLabel(name, new() { Exact = true });
        await browser.Start(course);
        await browser.Button("Mark as done").ClickAsync();
        await browser.Go("Knowledge check");
        await Warehouse.Answer(Choice, 0, 2, 3);
        var saved = await browser.Snapshot();
        await browser.Start(course, saved);
        await Assertions.Expect(Choice("Marked route")).ToBeCheckedAsync();
        await Warehouse.Answer(Choice, 2, 5, 3);
        await browser.Button("Submit answers").ClickAsync();
        await Assert.That((await browser.State()).Success).IsEqualTo("failed");
        await browser.Button("Try again").ClickAsync();
        await Warehouse.Answer(Choice, 0, 5, 4);
        await browser.Button("Submit answers").ClickAsync();
        var state = await browser.State();
        await Assert.That((state.Completion, state.Success, state.BestPercent, state.Submissions))
            .IsEqualTo(("completed", "passed", 80d, 2));
        var events = await browser.Events();
        await Assert.That(events.OfType<ScoreChanged>().Select(e => e.Percent).SequenceEqual([60d, 80d])).IsTrue();
        await Assert.That(events.OfType<SuccessChanged>().Select(e => e.Success).SequenceEqual(["failed", "passed"])).IsTrue();
        await Assert.That(events.OfType<CompletionChanged>().Count()).IsEqualTo(1);
        await Assert.That(Warehouse.Hash(desk)).IsEqualTo(original);
        await Assert.That(browser.Errors).IsEmpty();
    }
}
