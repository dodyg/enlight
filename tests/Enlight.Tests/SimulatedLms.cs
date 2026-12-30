using Microsoft.Playwright;

namespace Enlight.Tests;

// A published package's files, launched by one of the simulators in Edge.
internal sealed class SimulatedLms(IPlaywright playwright, IBrowser browser, IPage page) : IAsyncDisposable
{
    private const string Origin = "http://lms.test/";

    public IPage Page { get; } = page;
    public List<string> Errors { get; } = [];
    public IFrameLocator Course => Page.FrameLocator("#stage iframe");

    public static string Player
    {
        get
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);
            while (!File.Exists(Path.Combine(folder!.FullName, "Enlight.slnx"))) folder = folder.Parent;
            return Path.Combine(folder.FullName, "src", "Enlight.Player");
        }
    }

    /// <param name="edition">"scorm12" or "scorm2004".</param>
    /// <param name="direct">The package's page on its own, with no simulator around it.</param>
    public static async Task<SimulatedLms> Open(Dictionary<string, byte[]> package, string edition, bool direct = false)
    {
        var playwright = await Playwright.CreateAsync();
        var browser = await playwright.Chromium.LaunchAsync(new() { Channel = "msedge" });
        var page = await browser.NewPageAsync();
        var lms = new SimulatedLms(playwright, browser, page);
        page.PageError += (_, error) => lms.Errors.Add(error);
        page.SetDefaultTimeout(10_000);
        await page.RouteAsync(Origin + "**", async route =>
        {
            var path = new Uri(route.Request.Url).AbsolutePath.TrimStart('/');
            // The package at the root, and the simulator, which is in no package, beside it.
            var body = package.GetValueOrDefault(path)
                ?? (path.StartsWith("simulator/", StringComparison.Ordinal)
                    || path.StartsWith("dist/simulator/", StringComparison.Ordinal)
                    ? File.ReadAllBytes(Path.Combine(Player, path)) : null);
            var type = Path.GetExtension(path) switch
            {
                ".html" => "text/html", ".js" => "text/javascript", ".css" => "text/css",
                ".png" => "image/png", ".mp4" => "video/mp4", ".vtt" => "text/vtt", _ => "application/json",
            };
            await route.FulfillAsync(body is null ? new() { Status = 404 }
                : new() { ContentType = type, BodyBytes = body });
        });
        await page.GotoAsync(Origin + (direct ? $"{edition}.html" : $"simulator/{edition}.html?sco=../{edition}.html"));
        return lms;
    }

    public Task<string> Record(string name) =>
        Page.EvaluateAsync<string>("name => window.enlightLms.record[name] ?? ''", name);

    public Task<string[]> Calls() => Page.EvaluateAsync<string[]>("() => window.enlightLms.calls");

    public Task Saved(string text = "Progress saved.") =>
        Assertions.Expect(Course.Locator("#saved")).ToHaveTextAsync(text);

    public Task Press(string name) =>
        Course.GetByRole(AriaRole.Button, new() { Name = name, Exact = true }).ClickAsync();

    public Task Go(string title) =>
        Course.Locator(".enl-menu").GetByRole(AriaRole.Button, new() { Name = title }).ClickAsync();

    public async Task Answer(string choice)
    {
        await Go("Marked walkways");
        await Course.GetByLabel(choice, new() { Exact = true }).CheckAsync();
        await Press("Submit answers");
    }

    public async ValueTask DisposeAsync()
    {
        await browser.DisposeAsync();
        playwright.Dispose();
    }
}
