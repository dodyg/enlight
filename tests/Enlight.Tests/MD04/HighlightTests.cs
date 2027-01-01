using System.Text.Json;
using System.Text.Json.Nodes;
using Enlight.Application;
using Enlight.Contracts;
using Microsoft.Playwright;

namespace Enlight.Tests.MD04;

[NotInParallel]
public sealed class HighlightTests
{
    [Test]
    public async Task Code_in_a_named_language_is_coloured_and_keeps_its_text()
    {
        const string code = "// stop first\nconst bay = \"04\"; return 7;";
        var course = Templates.Blank("Code");
        var block = course.Nodes.First(n => n.Kind == NodeKind.Block);
        var node = new CourseNode(Guid.NewGuid(), block.Id, NodeKind.Component, "Code",
            course.Nodes.Count(n => n.ParentId == block.Id), [], [], [], Templates.Text($"```js\n{code}\n```\n\n```\nconst plain\n```"));
        course = course with { Nodes = [.. course.Nodes, node] };
        var json = JsonNode.Parse(JsonSerializer.SerializeToUtf8Bytes(LearnerProjection.Create(course),
            LearnerJson.Default.LearnerCourse))!.AsObject();

        await using var browser = await L02.Browser.Open();
        await browser.Start(json);
        var blocks = browser.Page.Locator("pre");
        await Assert.That(await blocks.Nth(0).TextContentAsync()).IsEqualTo(code);
        await Assertions.Expect(blocks.Nth(0).Locator(".enl-tok-keyword")).ToHaveTextAsync(["const", "return"]);
        await Assertions.Expect(blocks.Nth(0).Locator(".enl-tok-string")).ToHaveTextAsync(["\"04\""]);
        await Assertions.Expect(blocks.Nth(0).Locator(".enl-tok-comment")).ToHaveTextAsync(["// stop first"]);
        await Assertions.Expect(blocks.Nth(1).Locator("span")).ToHaveCountAsync(0);
    }
}
