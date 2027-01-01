using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Enlight.Plugin.Abstractions;
using Enlight.Publishers.Scorm2004;
using Enlight.Publishers.Xapi;
using Microsoft.Playwright;

namespace Enlight.Tests.X03;

// A record store and launcher in the test, answering as xAPI 1.0.3 and cmi5 describe. No real one is used.
[NotInParallel]
public sealed class RecordStoreTests
{
    private const string Origin = "http://lms.test/";

    private sealed class Store
    {
        public List<JsonNode> Statements { get; } = [];
        public Dictionary<string, string> States { get; } = [];
        public List<string> Refused { get; } = [];
        public bool Fail;
        /// <summary>How often the player began to save: each save writes the attempt first.</summary>
        public int Saves;
        public string[] Verbs => [.. Statements.Select(s => s["verb"]!["id"]!.GetValue<string>().Split('/')[^1])];
    }

    private static async Task<(IPlaywright, IBrowser, IPage, Store)> Open(Dictionary<string, byte[]> package, string launch)
    {
        var store = new Store();
        var playwright = await Playwright.CreateAsync();
        var browser = await playwright.Chromium.LaunchAsync(new() { Channel = "msedge" });
        var page = await browser.NewPageAsync();
        page.SetDefaultTimeout(10_000);
        page.PageError += (_, error) => store.Refused.Add(error);
        await page.RouteAsync(Origin + "**", async route =>
        {
            var request = route.Request;
            var uri = new Uri(request.Url);
            var path = uri.AbsolutePath.TrimStart('/');
            var query = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[^1].Replace('+', ' ')));
            Task Say(int status, string body = "") =>
                route.FulfillAsync(new() { Status = status, ContentType = "application/json", Body = body });
            if (path == "fetch") { await Say(200, """{"auth-token":"dGVzdA=="}"""); return; }
            if (path.StartsWith("lrs/", StringComparison.Ordinal))
            {
                if (!request.Headers.TryGetValue("x-experience-api-version", out var version) || version != "1.0.3"
                    || !request.Headers.ContainsKey("authorization")) { await Say(401); return; }
                if (path == "lrs/statements")
                {
                    if (store.Fail) { await Say(500); return; }
                    var said = JsonNode.Parse(request.PostData!)!;
                    var held = store.Statements.FirstOrDefault(s => s["id"]!.GetValue<string>() == query["statementId"]);
                    if (held is null) { store.Statements.Add(said); await Say(204); }
                    else await Say(409);
                    return;
                }
                if (path == "lrs/agents/profile") { await Say(404); return; }
                var id = query["stateId"];
                if (request.Method == "PUT" && id == "enlight.attempt") Interlocked.Increment(ref store.Saves);
                if (request.Method == "PUT") { store.States[id] = request.PostData!; await Say(204); }
                else if (id == "LMS.LaunchData")
                    await Say(200, """{"launchMode":"Normal","masteryScore":0.8,"contextTemplate":{"extensions":{"x:session":"s1"}}}""");
                else if (store.States.TryGetValue(id, out var state)) await Say(200, state);
                else await Say(404);
                return;
            }
            var type = Path.GetExtension(path) switch { ".html" => "text/html", ".js" => "text/javascript", ".css" => "text/css", _ => "application/json" };
            await route.FulfillAsync(package.TryGetValue(path, out var file)
                ? new() { ContentType = type, BodyBytes = file } : new() { Status = 404 });
        });
        await page.GotoAsync(Origin + launch);
        return (playwright, browser, page, store);
    }

    private static string Actor => Uri.EscapeDataString("""{"objectType":"Agent","account":{"homePage":"http://lms.test","name":"learner"}}""");
    private static string Lrs => Uri.EscapeDataString(Origin + "lrs/");

    private static async Task Finish(IPage page)
    {
        await page.Locator(".enl-menu").GetByRole(AriaRole.Button, new() { Name = "Marked walkways" }).ClickAsync();
        await page.GetByLabel("Stop and report it", new() { Exact = true }).CheckAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Submit answers", Exact = true }).ClickAsync();
        await Assertions.Expect(page.Locator("#saved")).ToHaveTextAsync("Progress saved.");
    }

    [Test]
    public async Task XAPI_resumes_and_says_each_thing_once()
    {
        var files = await Y06.ReportedPackage.Build(XapiPublishers.CreateXapi());
        await Assert.That(XDocument.Parse(Encoding.UTF8.GetString(files["tincan.xml"])).Root!.Name.LocalName).IsEqualTo("tincan");
        await Assert.That(files.Keys).DoesNotContain("cmi5.xml");
        var launch = $"xapi.html?endpoint={Lrs}&auth={Uri.EscapeDataString("Basic dGVzdA==")}&actor={Actor}&registration=11111111-1111-4111-8111-111111111111";
        var (playwright, browser, page, store) = await Open(files, launch);
        using var _ = playwright;
        await using var __ = browser;
        await Assertions.Expect(page.Locator("#saved")).ToHaveTextAsync("Progress saved.");
        // Refused statements wait and are sent again with the same ID.
        await page.Locator(".enl-menu").GetByRole(AriaRole.Button, new() { Name = "Marked walkways" }).ClickAsync();
        await Assertions.Expect(page.Locator("#saved")).ToHaveTextAsync("Progress saved.");
        store.Fail = true;
        var saves = store.Saves;
        await page.GetByLabel("Stop and report it", new() { Exact = true }).CheckAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Submit answers", Exact = true }).ClickAsync();
        await Assertions.Expect(page.Locator("#saved")).ToHaveTextAsync("Progress may not be saved.");
        // Submitting saves more than once. Each must be refused before the store recovers, or a later one succeeds
        // by itself and takes Retry away.
        await Assertions.Expect(page.Locator("#diagnostics li", new() { HasText = "statement: 500" }))
            .ToHaveCountAsync(store.Saves - saves);
        await Assert.That(store.Verbs).DoesNotContain("answered");
        store.Fail = false;
        await page.GetByRole(AriaRole.Button, new() { Name = "Retry" }).ClickAsync();
        await Assertions.Expect(page.Locator("#saved")).ToHaveTextAsync("Progress saved.");
        await Assert.That(store.Verbs).Contains("answered");
        var passed = store.Verbs.Count(v => v == "passed");
        await page.ReloadAsync();
        await Assertions.Expect(page.Locator("#saved")).ToHaveTextAsync("Progress saved.");
        await Assert.That(store.Verbs.Count(v => v == "passed")).IsEqualTo(passed);
        await Assert.That(store.Statements.Select(s => s["id"]!.GetValue<string>()).Distinct().Count()).IsEqualTo(store.Statements.Count);
        await Assert.That(store.Refused).IsEmpty();
    }

    [Test]
    public async Task Cmi5_starts_and_ends_a_session_in_order()
    {
        var files = await Y06.ReportedPackage.Build(XapiPublishers.CreateCmi5());
        var structure = XDocument.Parse(Encoding.UTF8.GetString(files["cmi5.xml"]));
        await Assert.That(structure.Descendants().Single(e => e.Name.LocalName == "au").Attribute("masteryScore")).IsNotNull();
        var launch = $"cmi5.html?endpoint={Lrs}&fetch={Uri.EscapeDataString(Origin + "fetch")}&actor={Actor}"
            + "&registration=22222222-2222-4222-8222-222222222222&activityId=https%3A%2F%2Flms.test%2Fau";
        var (playwright, browser, page, store) = await Open(files, launch);
        using var _ = playwright;
        await using var __ = browser;
        await Assertions.Expect(page.Locator("#saved")).ToHaveTextAsync("Progress saved.");
        await Finish(page);
        await page.GetByRole(AriaRole.Button, new() { Name = "Save and exit" }).ClickAsync();
        await Assertions.Expect(page.Locator("#saved")).ToHaveTextAsync("Saved. You can close this window.");
        await Assert.That(store.Verbs[0]).IsEqualTo("initialized");
        await Assert.That(store.Verbs[^1]).IsEqualTo("terminated");
        await Assert.That(store.Statements.All(s => s["context"]!["extensions"]?["x:session"] is not null)).IsTrue();
        await Assert.That(store.Refused).IsEmpty();
    }

    [Test]
    public async Task The_third_edition_keeps_to_its_own_limit_and_manifest()
    {
        var files = await Y06.ReportedPackage.Build(Scorm2004Publisher.CreateThird());
        await Assert.That(Encoding.UTF8.GetString(files["imsmanifest.xml"])).Contains("2004 3rd Edition");
        await using var lms = await SimulatedLms.Open(files, "scorm2004-3", direct: true);
        await Assert.That(files.Keys).Contains("dist/scorm2004/edition.js");
        await Assert.That(files.Keys).DoesNotContain("dist/scorm2004/adapter.js");
    }
}
