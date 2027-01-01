using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Enlight.Publishers.Html5;
using Enlight.Publishing;
using Enlight.Application;
using Enlight.Plugin.Hosting;
using Enlight.Storage;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Playwright;

namespace Enlight.Tests.X02;

// The course as a static site, served as a web server would serve it.
[NotInParallel]
public sealed class SiteTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("enlight-x02-").FullName;
    public void Dispose() => Directory.Delete(root, true);

    private sealed class Immediate : IUiDispatcher
    {
        public void Post(Action action) => action();
    }

    private static string Player
    {
        get
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);
            while (!File.Exists(Path.Combine(folder!.FullName, "Enlight.slnx"))) folder = folder.Parent;
            return Path.Combine(folder.FullName, "src", "Enlight.Player");
        }
    }

    private async Task<Package> Build()
    {
        var folder = Path.Combine(root, "c.enlight");
        Project.Create(folder, Templates.Starter("Induction")).Dispose();
        var clock = new FakeTimeProvider();
        using var desk = Desk.Open(folder, new Reactive.Timers(clock, new Immediate()));
        var taken = await desk.FreezeAsync(Player);
        var publisher = Html5Publisher.Create();
        return await publisher.Build(new(taken.Snapshot!, "{}"u8.ToArray()), default);
    }

    private static byte[] Bytes(SnapshotFile file)
    {
        using var from = file.Open();
        using var to = new MemoryStream();
        from.CopyTo(to);
        return to.ToArray();
    }

    [Test]
    public async Task The_package_holds_the_site_and_no_LMS_parts()
    {
        var package = await Build();
        var paths = package.Files.Select(f => f.Path).ToArray();
        await Assert.That(paths).Contains("index.html");
        await Assert.That(paths).Contains("course.json");
        await Assert.That(paths).Contains("dist/html5/site.js");
        await Assert.That(paths.Where(p => p.Contains("scorm") || p.EndsWith(".xsd") || p == "imsmanifest.xml")).IsEmpty();
        await Assert.That(paths.Count(p => p.EndsWith(".html"))).IsEqualTo(1);
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task The_site_runs_asks_nothing_elsewhere_and_resumes_where_it_can(bool storage)
    {
        const string Origin = "http://site.test/";
        var package = await Build();
        var files = package.Files.ToDictionary(f => f.Path, Bytes);
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Channel = "msedge" });
        var page = await browser.NewPageAsync();
        page.SetDefaultTimeout(10_000);
        var (errors, elsewhere) = (new List<string>(), new List<string>());
        page.PageError += (_, error) => errors.Add(error);
        page.Request += (_, request) => { if (!request.Url.StartsWith(Origin)) elsewhere.Add(request.Url); };
        if (!storage)
            await page.AddInitScriptAsync(
                "Object.defineProperty(window, 'localStorage', { get() { throw new Error('blocked'); } })");
        await page.RouteAsync(Origin + "**", async route =>
        {
            var path = new Uri(route.Request.Url).AbsolutePath.TrimStart('/');
            if (!files.TryGetValue(path, out var body)) { await route.FulfillAsync(new() { Status = 404 }); return; }
            var type = Path.GetExtension(path) switch
            {
                ".html" => "text/html", ".js" => "text/javascript", ".css" => "text/css",
                ".json" => "application/json", _ => "application/octet-stream",
            };
            await route.FulfillAsync(new() { ContentType = type, BodyBytes = body });
        });

        await page.GotoAsync(Origin + "index.html");
        var status = page.Locator("#saved");
        await Assertions.Expect(status).ToContainTextAsync(storage ? "kept in this browser" : "keeps no progress");
        var second = page.Locator(".enl-menu").GetByRole(AriaRole.Button).Nth(1);
        await second.ClickAsync();
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Marked walkways" }).First)
            .ToBeVisibleAsync();
        await page.ReloadAsync();
        var heading = page.GetByRole(AriaRole.Heading, new() { Name = "Marked walkways" }).First;
        if (storage) await Assertions.Expect(heading).ToBeVisibleAsync();
        else await Assertions.Expect(heading).ToBeHiddenAsync();
        await Assert.That(errors).IsEmpty();
        await Assert.That(elsewhere).IsEmpty();
    }
}
