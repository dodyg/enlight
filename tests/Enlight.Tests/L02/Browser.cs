using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Enlight.Contracts;
using Microsoft.Playwright;

namespace Enlight.Tests.L02;

/// <summary>
/// The compiled player in headless Edge, served from the source tree without a network. Every event and state
/// it sends must pass the contract's reader in both languages.
/// </summary>
internal sealed class Browser : IAsyncDisposable
{
    private const string Origin = "http://player.test/";

    private const string Harness = """
        <!doctype html>
        <html lang="en">
        <head><meta charset="utf-8"><meta name="viewport" content="width=device-width">
        <title>Player fixture</title><link rel="stylesheet" href="player.css">
        <style>html,body{margin:0;height:100%}</style></head>
        <body><div id="root"></div>
        <script type="module">
        import { createPlayer, parse, themes } from './dist/index.js';
        window.themes = themes;
        window.boot = (course, state) => {
            window.player?.destroy();
            window.events = [];
            window.states = [];
            window.player = createPlayer(document.getElementById('root'), {
                course: parse('course', course),
                state: state === null ? null : parse('state', state),
                onEvent: e => { parse('event', JSON.stringify(e)); events.push(e); },
                onState: s => { parse('state', JSON.stringify(s)); states.push(s); },
            });
        };
        </script>
        </body>
        </html>
        """;

    private static readonly string Root = FindRoot();
    private readonly IPlaywright playwright;
    private readonly IBrowser browser;
    public IPage Page { get; }
    public List<string> Errors { get; } = [];

    private Browser(IPlaywright playwright, IBrowser browser, IPage page) =>
        (this.playwright, this.browser, Page) = (playwright, browser, page);

    public static async Task<Browser> Open(int width = 1280, int height = 900)
    {
        var playwright = await Playwright.CreateAsync();
        var browser = await playwright.Chromium.LaunchAsync(new()
        {
            Channel = "msedge",
            Args = ["--autoplay-policy=no-user-gesture-required"],
        });
        var page = await browser.NewPageAsync(new() { ViewportSize = new() { Width = width, Height = height } });
        var opened = new Browser(playwright, browser, page);
        page.PageError += (_, error) => opened.Errors.Add(error);
        page.SetDefaultTimeout(10_000);
        await page.RouteAsync(Origin + "**", Serve);
        return opened;
    }

    public async ValueTask DisposeAsync()
    {
        await browser.DisposeAsync();
        playwright.Dispose();
    }

    public static JsonObject Lesson() => JsonNode.Parse(File.ReadAllText(
        Path.Combine(Root, "tests", "fixtures", "player", "lesson.json")))!.AsObject();

    /// <summary>Component <c>n</c> of the lesson fixture, or any of its other numbered nodes.</summary>
    public static string Id(int n) => $"00000000-0000-0000-0000-{n:000000000000}";

    public async Task Start(JsonObject course, JsonNode? state = null)
    {
        await Page.GotoAsync(Origin);
        await Page.WaitForFunctionAsync("() => !!window.boot");
        await Page.EvaluateAsync("([course, state]) => window.boot(course, state)",
            new[] { course.ToJsonString(), state?.ToJsonString() });
    }

    public ILocator Node(int n) => Page.Locator($"[data-node='{Id(n)}']");
    public ILocator Button(string name) => Page.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });
    public ILocator Heading(string name) => Page.GetByRole(AriaRole.Heading, new() { Name = name, Exact = true });
    public Task Go(string page) => Page.Locator(".enl-menu").GetByRole(AriaRole.Button, new() { Name = page }).ClickAsync();

    public async Task Choose(int component, params string[] choices)
    {
        foreach (var choice in choices) await Node(component).GetByLabel(choice, new() { Exact = true }).CheckAsync();
    }

    public async Task<SessionState> State()
    {
        var json = await Page.EvaluateAsync<string>("() => JSON.stringify(window.player.session.snapshot())");
        return LearnerJson.Read(Encoding.UTF8.GetBytes(json), LearnerJson.Default.SessionState);
    }

    public async Task<JsonNode> Snapshot() => JsonSerializer.SerializeToNode(await State(), LearnerJson.Default.SessionState)!;

    public async Task<LearnerEvent[]> Events() =>
        (await Page.EvaluateAsync<string[]>("() => window.events.map(e => JSON.stringify(e))"))
        .Select(json => LearnerJson.Read(Encoding.UTF8.GetBytes(json), LearnerJson.Default.LearnerEvent)).ToArray();

    private static async Task Serve(IRoute route)
    {
        var path = new Uri(route.Request.Url).AbsolutePath.TrimStart('/');
        var (type, body) = path switch
        {
            "" => ("text/html", Encoding.UTF8.GetBytes(Harness)),
            "player.css" => ("text/css", Read(path)),
            _ when path.StartsWith("dist/", StringComparison.Ordinal) && path.EndsWith(".js", StringComparison.Ordinal) =>
                ("text/javascript", Read(path)),
            _ when path.EndsWith(".png", StringComparison.Ordinal) => ("image/png", Png),
            _ when path.EndsWith(".vtt", StringComparison.Ordinal) =>
                ("text/vtt", Encoding.UTF8.GetBytes("WEBVTT\n\n00:00.000 --> 00:01.000\nBend your knees.\n")),
            // Both media files are a short tone. The video element plays its sound.
            _ when path.EndsWith(".wav", StringComparison.Ordinal) || path.EndsWith(".mp4", StringComparison.Ordinal) =>
                ("audio/wav", Tone()),
            _ => ("text/plain", null as byte[]),
        };
        if (body is null) await route.FulfillAsync(new() { Status = 404 });
        else await route.FulfillAsync(new() { ContentType = type, BodyBytes = body });
    }

    private static byte[] Read(string path) =>
        File.ReadAllBytes(Path.Combine(Root, "src", "Enlight.Player", path));

    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8/5+hHgAHggJ/PchI7wAAAABJRU5ErkJggg==");

    private static byte[] Tone()
    {
        const int Rate = 8000, Samples = Rate / 5;
        using var bytes = new MemoryStream();
        using var writer = new BinaryWriter(bytes);
        writer.Write("RIFF"u8); writer.Write(36 + Samples); writer.Write("WAVEfmt "u8);
        writer.Write(16); writer.Write((short)1); writer.Write((short)1);
        writer.Write(Rate); writer.Write(Rate); writer.Write((short)1); writer.Write((short)8);
        writer.Write("data"u8); writer.Write(Samples);
        for (var i = 0; i < Samples; i++) writer.Write((byte)(i % 20 < 10 ? 140 : 116));
        return bytes.ToArray();
    }

    private static string FindRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Enlight.slnx"))) folder = folder.Parent;
        return folder?.FullName ?? throw new InvalidOperationException("The source tree was not found.");
    }
}
