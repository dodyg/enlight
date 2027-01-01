using System.Text.Json;
using System.Text.Json.Nodes;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Tests.L02;
using Microsoft.Playwright;
using static Enlight.Tests.L02.Browser;

namespace Enlight.Tests.D03;

// Formatted text in the shared player, which preview, both SCORM editions and standalone delivery all load.
[NotInParallel]
public class RenderingTests
{
    private const string Source = """
        ## Before entry

        Wear **protective footwear** and read [the rules](https://example.org/rules).
        <img src=x onerror="window.broken = true">

        > [!WARNING]
        > Watch for vehicles.

        - [x] Vest
        - [ ] Gloves

        | Zone | Required equipment for every visitor and contractor | Speed |
        | --- | --- | --- |
        | A | Helmet | 5 |

        A fact.[^1]

        [^1]: From the handbook.
        """;

    private static async Task<(Browser, JsonObject)> Open(int width, string? page = null)
    {
        var lesson = Browser.Lesson();
        var node = lesson["nodes"]!.AsArray().Single(n => (string)n!["id"]! == Id(13))!;
        var target = page ?? (string)lesson["nodes"]!.AsArray().Single(n => (string)n!["title"]! == "Demonstration"
            && (string)n!["kind"]! == "page")!["id"]!;
        var data = new FormattedTextData("More", EnlightMarkdown.Parse(Source).Nodes,
            EnlightMarkdown.Parse($"Go to [the next part](enlight://lesson/{target}).").Nodes);
        node["activity"]!["schemaVersion"] = MarkdownTextData.Schema;
        node["activity"]!["data"] = JsonSerializer.SerializeToNode(data,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        var browser = await Browser.Open(width);
        await browser.Start(lesson);
        if (width < 768) await browser.Button("Menu").ClickAsync();
        await browser.Go("Safety equipment");
        return (browser, lesson);
    }

    [Test]
    [Arguments(360)]
    [Arguments(768)]
    [Arguments(1280)]
    public async Task Formatted_text_is_drawn_as_semantic_elements_at_each_width(int width)
    {
        var (browser, _) = await Open(width);
        await using var open = browser;
        var text = browser.Node(13);
        await Assertions.Expect(text.GetByRole(AriaRole.Heading, new() { Name = "Before entry" })).ToBeVisibleAsync();
        await Assertions.Expect(text.Locator("strong")).ToHaveTextAsync("protective footwear");
        await Assertions.Expect(text.GetByRole(AriaRole.Note)).ToContainTextAsync("Watch for vehicles.");
        await Assertions.Expect(text.GetByRole(AriaRole.Columnheader)).ToHaveCountAsync(3);
        await Assertions.Expect(text.GetByRole(AriaRole.Img, new() { Name = "Done:" })).ToHaveCountAsync(1);
        await Assertions.Expect(text.Locator("input")).ToHaveCountAsync(0);
        var link = text.GetByRole(AriaRole.Link, new() { Name = "the rules" });
        await Assertions.Expect(link).ToHaveAttributeAsync("rel", "noopener noreferrer");
        // Typed HTML is words on the page.
        await Assertions.Expect(text).ToContainTextAsync("<img src=x onerror");
        await Assertions.Expect(text.Locator("img[src='x']")).ToHaveCountAsync(0);
        await Assert.That(await browser.Page.EvaluateAsync<bool>("() => window.broken === true")).IsFalse();
        // A wide table scrolls inside itself, not the page.
        await Assert.That(await browser.Page.EvaluateAsync<bool>(
            "() => document.documentElement.scrollWidth <= innerWidth")).IsTrue();

        await text.GetByRole(AriaRole.Link, new() { Name = "Footnote 1", Exact = true }).ClickAsync();
        await Assertions.Expect(text.Locator(".enl-footnotes li")).ToBeFocusedAsync();
        await Assert.That(browser.Errors).IsEmpty();
    }

    [Test]
    public async Task A_lesson_link_in_the_text_goes_there_and_the_theme_keeps_the_attempt()
    {
        var (browser, _) = await Open(1280);
        await using var open = browser;
        await browser.Button("More").ClickAsync();
        await browser.Page.EvaluateAsync("() => window.player.setTheme(window.themes.dark)");
        await Assertions.Expect(browser.Button("More")).ToHaveAttributeAsync("aria-expanded", "true");
        await browser.Button("the next part").ClickAsync();
        await Assertions.Expect(browser.Page.Locator(".enl-main h2")).ToHaveTextAsync("Demonstration");
        await Assert.That(browser.Errors).IsEmpty();
    }

    [Test]
    public async Task Content_the_player_cannot_draw_is_refused_whole()
    {
        var lesson = Browser.Lesson();
        var node = lesson["nodes"]!.AsArray().Single(n => (string)n!["id"]! == Id(13))!;
        node["activity"]!["schemaVersion"] = 2;
        node["activity"]!["data"] = JsonNode.Parse(
            """{"summary":"","detail":[],"body":[{"type":"link","href":"javascript:alert(1)","children":[]}]}""");
        await using var browser = await Browser.Open();
        await Assert.That(async () => await browser.Start(lesson)).Throws<PlaywrightException>();
    }
}
