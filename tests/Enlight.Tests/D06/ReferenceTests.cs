using System.Text.Json;
using System.Text.Json.Nodes;
using Enlight.Application;
using Enlight.Contracts;
using Goo;
using Microsoft.Playwright;

namespace Enlight.Tests.D06;

// Pictures and activities named in Markdown.
[NotInParallel]
public sealed class ReferenceTests : HeadlessEditor
{
    [Test]
    public void Pictures_and_activities_named_in_text_are_held_checked_and_copied()
    {
        Open();
        var asset = Desk.Import(Warehouse.Media("crossing.png")).Node!.Value;
        SelectText();
        var text = Desk.Children(Block.Id)[0];
        var other = Desk.Insert(Insertable.Question, text.Id).Node!.Value;
        Wait(() => workspace is not null);
        Click(AccessibilityRole.Button, $"Lesson 1, {Lesson.Title}");
        var (changed, problem) = Desk.Compose(Desk.Find(text.Id)!, Desk.FieldsOf(Desk.Find(text.Id)!) with
            { Text = $"![A crossing]({MarkdownReferences.AssetScheme}{asset:D})\n\n{MarkdownReferences.Directive(other)}" });
        Must(changed is not null, problem ?? "");
        Desk.Type(changed!);
        Must(Desk.Flush(), "Saved.");
        Must(Desk.Find(text.Id)!.AssetIds.SequenceEqual([asset]), "The text holds the picture it names.");
        Must(Desk.Findings.Length == 0, string.Join(' ', Desk.Findings.Select(f => f.Message)));

        var page = Lesson.Id;
        var copy = Desk.Duplicate(page).Node!.Value;
        var copied = Desk.Course.Nodes.Single(n => Desk.PageOf(n.Id) == copy && n.AssetIds.Length == 1);
        var named = Desk.FieldsOf(copied).Text;
        Must(!named.Contains(other.ToString("D")) && named.Contains(asset.ToString("D")),
            "The copy names the copied question and the same picture.");
        Must(Desk.Findings.Length == 0, "The copy is whole.");

        Must(Desk.Delete(other).Problem is null, "Deleted.");
        Must(Desk.Findings.Any(f => f.Message.Contains("refers to an activity")), "A missing activity is reported.");

        var bad = EnlightMarkdown.Parse($"![]({MarkdownReferences.AssetScheme}{asset:D})\n\n:::component id=\"nothing\"\n:::");
        Must(bad.Diagnostics.Count(d => d.Blocks) == 2, "No description and a broken directive are refused.");
    }

    [Test]
    public async Task A_learner_sees_the_picture_and_goes_to_the_activity()
    {
        var course = Templates.Starter("References");
        var bytes = File.ReadAllBytes(Warehouse.Media("crossing.png"));
        var digest = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
        var asset = new Asset(Guid.NewGuid(), $"assets/{digest}.png", digest, "image/png");
        var quiz = course.Nodes.Single(n => n.Title == "Walkway check");
        var first = course.Nodes.First(n => n.Activity is not null);
        first = first with
        {
            AssetIds = [asset.Id],
            Activity = Templates.Text($"Look: ![A crossing]({MarkdownReferences.AssetScheme}{asset.Id:D})\n\n"
                + MarkdownReferences.Directive(quiz.Id)),
        };
        course = course with
        {
            Nodes = [.. course.Nodes.Select(n => n.Id == first.Id ? first : n)], Assets = [asset],
        };
        await Assert.That(CourseRules.Check(course)).IsEmpty();
        var json = JsonNode.Parse(JsonSerializer.SerializeToUtf8Bytes(LearnerProjection.Create(course),
            LearnerJson.Default.LearnerCourse))!.AsObject();
        await using var browser = await L02.Browser.Open();
        await browser.Start(json);
        await Assertions.Expect(browser.Page.Locator("img.enl-inline")).ToHaveAttributeAsync("alt", "A crossing");
        await Assertions.Expect(browser.Page.Locator($"[data-node='{first.Id}'] img")).ToHaveCountAsync(1);
        await browser.Button("Go to Walkway check").ClickAsync();
        await Assertions.Expect(browser.Page.Locator($"[data-node='{quiz.Id}']")).ToBeFocusedAsync();
        await Assert.That(browser.Errors.Where(e => !e.Contains("404") && !e.Contains("Failed to load"))).IsEmpty();
    }
}
