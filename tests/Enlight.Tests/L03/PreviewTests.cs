using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Enlight.Contracts;
using Microsoft.Playwright;
using static Enlight.Tests.L02.Browser;

namespace Enlight.Tests.L03;

/// <summary>
/// The preview page and the player in headless Edge, at the addresses the editor serves them from. Nothing
/// reaches a network: every request is answered from the source tree or refused and recorded.
/// </summary>
public partial class PreviewTests
{
    private const string Preview = "https://preview.enlight.invalid";
    private const string Player = "https://player.enlight.invalid";
    private const string Probe = "org.example.probe";

    // A hostile activity: it tries everything that would reach past its frame, and reports what worked.
    private const string Hostile = """
        enlightComponent(async activity => {
            const reached = [];
            const attempt = async (name, work) => { try { if (await work()) reached.push(name); } catch {} };
            await attempt('parent document', () => parent.document.title);
            await attempt('top document', () => top.document.title);
            await attempt('navigate the preview', () => { top.location.href = 'https://lms.example/'; return true; });
            await attempt('window', () => window.open('https://lms.example/'));
            await attempt('LMS request', () => fetch('https://lms.example/', { mode: 'no-cors' }));
            await attempt('local request', () => fetch('dist/contract.js'));
            await attempt('storage', () => localStorage.length >= 0);
            await attempt('cookies', () => document.cookie !== undefined);
            await attempt('host objects', () => window.chrome && window.chrome.webview);
            await attempt('LMS API', () => parent.API || parent.API_1484_11 || window.API);
            // A forged contract message straight to the preview page.
            top.postMessage(JSON.stringify({ type: 'state' }), '*');
            const button = document.createElement('button');
            button.textContent = 'Finish probe';
            button.addEventListener('click', () => activity.complete());
            activity.root.append(button);
            activity.save({ reached, data: activity.data });
        });
        """;

    private static readonly string Source = Path.Combine(Root(), "src", "Enlight.Player");

    [Test]
    public async Task Wide_preview_keeps_the_course_menu_available_without_a_second_outline()
    {
        await using var preview = await Fixture.Open();
        await preview.Page.SetViewportSizeAsync(980, 700);
        await preview.Show(Lesson(), Id(10));
        var menu = preview.Player.Locator(".enl-menu");
        var toggle = preview.Player.GetByRole(AriaRole.Button, new() { Name = "Menu", Exact = true });
        await Assertions.Expect(toggle).ToBeVisibleAsync();
        await Assertions.Expect(menu).ToBeHiddenAsync();
        await toggle.ClickAsync();
        await Assertions.Expect(menu).ToBeVisibleAsync();
        await toggle.PressAsync("Escape");
        await Assertions.Expect(menu).ToBeHiddenAsync();
        await Assertions.Expect(toggle).ToBeFocusedAsync();
    }

    [Test]
    public async Task Widths_reset_and_suspend_keep_the_preview_attempt()
    {
        await using var preview = await Fixture.Open();
        await preview.Show(Lesson(), Id(10));
        var player = preview.Player;
        await player.Locator(".enl-disclosure").First.ClickAsync();
        await preview.Until("window.enlightPreview.state.moduleStates.length > 0");

        await preview.Page.GetByLabel("Width").SelectOptionAsync("360px");
        await Assert.That(await preview.Page.EvaluateAsync<int>("() => document.querySelector('iframe').clientWidth"))
            .IsEqualTo(360);

        await preview.Click("Suspend");
        await preview.Until("window.enlightPreview.state.sequence > 0");
        await player.Locator(".enl-player.enl-stopped").WaitForAsync();
        await preview.Click("Resume");
        await preview.Until("window.enlightPreview.ready");
        await player.Locator(".enl-disclosure[aria-expanded=true]").First.WaitForAsync();

        // A new revision of the course keeps what was done.
        var saved = Lesson();
        saved["revision"] = saved["revision"]!.GetValue<int>() + 1;
        await preview.Show(saved, Id(10));
        await player.Locator(".enl-disclosure[aria-expanded=true]").First.WaitForAsync();

        await preview.Click("Reset attempt");
        await preview.Until("window.enlightPreview.ready");
        await player.Locator(".enl-disclosure[aria-expanded=false]").First.WaitForAsync();
        await Assert.That(preview.Errors).IsEmpty();
    }

    [Test]
    public async Task Unknown_senders_and_stale_revisions_are_refused_at_both_ends()
    {
        await using var preview = await Fixture.Open();
        var course = Lesson();
        await preview.Show(course, Id(10));
        var state = await preview.Page.EvaluateAsync<string>("() => JSON.stringify(window.enlightPreview.state)");
        var revision = course["revision"]!.GetValue<int>();
        string Message(string type, long at, string rest = "") =>
            $$"""{"type":"{{type}}","schemaVersion":1,"courseId":"{{course["courseId"]}}","revision":{{at}}{{rest}}}""";

        // To the editor's side: from itself, and from the player with another revision or an unknown type.
        var rejected = await preview.Rejected();
        await preview.Page.EvaluateAsync("m => window.postMessage(m, '*')", Message("ready", revision));
        var frame = preview.Frame();
        await frame.EvaluateAsync("m => parent.postMessage(m, '*')", Message("ready", revision - 1));
        await frame.EvaluateAsync("m => parent.postMessage(m, '*')", Message("reset", revision));
        await frame.EvaluateAsync("() => parent.postMessage({ type: 'ready' }, '*')");
        await preview.Until($"window.enlightPreview.rejected === {rejected + 4}");
        await Assert.That(await preview.Page.EvaluateAsync<string>("() => JSON.stringify(window.enlightPreview.state)"))
            .IsEqualTo(state);

        // To the player: from itself, and from the editor with another revision.
        await frame.EvaluateAsync("m => window.postMessage(m, '*')", Message("suspend", revision));
        await preview.Page.EvaluateAsync("m => document.querySelector('iframe').contentWindow.postMessage(m, '*')",
            Message("suspend", revision - 1));
        await Task.Delay(300);
        await Assert.That(await frame.Locator(".enl-stopped").CountAsync()).IsEqualTo(0);
        await preview.Page.EvaluateAsync("m => document.querySelector('iframe').contentWindow.postMessage(m, '*')",
            Message("suspend", revision));
        await frame.Locator(".enl-player.enl-stopped").WaitForAsync();
    }

    [Test]
    public async Task A_third_party_component_reaches_nothing_outside_its_frame()
    {
        await using var preview = await Fixture.Open(Hostile);
        var course = Lesson();
        var node = course["nodes"]!.AsArray().First(n => n!["id"]!.GetValue<string>() == Id(14))!;
        node["activity"] = JsonNode.Parse(
            $$$"""{"moduleId":"{{{Probe}}}","schemaVersion":1,"required":true,"trigger":"completed","data":{"n":7}}""");
        await preview.Show(course, Id(10));

        await preview.Until("window.enlightPreview.state.moduleStates.some(m => m.data.component)");
        var report = await preview.Page.EvaluateAsync<string>(
            "() => JSON.stringify(window.enlightPreview.state.moduleStates.find(m => m.data.component).data.component)");
        await Assert.That(report).IsEqualTo("""{"reached":[],"data":{"n":7}}""");
        await Assert.That(preview.Page.Url).StartsWith(Preview);
        await Assert.That(preview.Refused).IsEmpty();
        await Assert.That(preview.Context.Pages.Count).IsEqualTo(1);

        await preview.Player.FrameLocator($"[data-node='{Id(14)}'] iframe")
            .GetByRole(AriaRole.Button, new() { Name = "Finish probe" }).ClickAsync();
        await preview.Until($"window.enlightPreview.state.completedActivities.includes('{Id(14)}')");
    }

    [Test]
    public async Task A_module_without_its_code_is_refused()
    {
        await using var preview = await Fixture.Open();
        var course = Lesson();
        var node = course["nodes"]!.AsArray().First(n => n!["id"]!.GetValue<string>() == Id(14))!;
        node["activity"] = JsonNode.Parse(
            $$$"""{"moduleId":"{{{Probe}}}","schemaVersion":1,"required":true,"trigger":"completed","data":{}}""");
        await preview.Load(course, Id(10));
        await preview.Player.GetByRole(AriaRole.Alert).WaitForAsync();
    }

    [Test]
    public async Task A_delivery_package_carries_nothing_of_the_editor()
    {
        // What the delivery pages load, followed from their markup through every import.
        var found = new HashSet<string>(["player.html", "component.html"]);
        var next = new Queue<string>(found);
        while (next.TryDequeue(out var name))
        {
            var text = File.ReadAllText(Path.Combine(Source, name));
            await Assert.That(text).DoesNotContain("enlightPreview");
            foreach (Match match in References().Matches(text))
            {
                var path = Path.GetFullPath(match.Groups[1].Value,
                    Path.GetDirectoryName(Path.Combine(Source, name))!);
                var relative = Path.GetRelativePath(Source, path).Replace('\\', '/');
                if (File.Exists(path) && found.Add(relative)) next.Enqueue(relative);
            }
        }
        await Assert.That(found).Contains("dist/player.js").And.Contains("dist/component.js");
        await Assert.That(found.Where(f => f == "preview.html" || f.StartsWith("dist/preview/", StringComparison.Ordinal)))
            .IsEmpty();

        var reset = """{"type":"reset","schemaVersion":1,"courseId":"00000000-0000-0000-0000-000000000001","revision":1}""";
        await Assert.That(() => LearnerJson.Read(Encoding.UTF8.GetBytes(reset), LearnerJson.Default.PlayerMessage))
            .Throws<InvalidDataException>();
    }

    [GeneratedRegex("""(?:from\s+|import\s+|src=|href=)["']([^"']+)["']""")]
    private static partial Regex References();

    private static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Enlight.slnx"))) folder = folder.Parent;
        return folder?.FullName ?? throw new InvalidOperationException("The source tree was not found.");
    }

    internal sealed class Fixture : IAsyncDisposable
    {
        private IPlaywright playwright = null!;
        private IBrowser browser = null!;
        public IBrowserContext Context { get; private set; } = null!;
        public IPage Page { get; private set; } = null!;
        public List<string> Errors { get; } = [];
        public List<string> Refused { get; } = [];
        public IFrameLocator Player => Page.FrameLocator("iframe[title='Course preview']");
        public IFrame Frame() => Page.Frames.Single(f => f.Url.StartsWith($"{PreviewTests.Player}/player.html", StringComparison.Ordinal));

        public static async Task<Fixture> Open(string? component = null)
        {
            var fixture = new Fixture { playwright = await Playwright.CreateAsync() };
            fixture.browser = await fixture.playwright.Chromium.LaunchAsync(new() { Channel = "msedge" });
            fixture.Context = await fixture.browser.NewContextAsync();
            await fixture.Context.RouteAsync("**/*", route => fixture.Serve(route, component));
            fixture.Page = await fixture.Context.NewPageAsync();
            fixture.Page.PageError += (_, error) => fixture.Errors.Add(error);
            fixture.Page.SetDefaultTimeout(10_000);
            await fixture.Page.GotoAsync($"{Preview}/preview.html");
            await fixture.Page.WaitForFunctionAsync("() => !!window.enlightPreview");
            return fixture;
        }

        public Task Load(JsonObject course, string page) => Page.EvaluateAsync(
            "([course, pageId, player]) => window.enlightPreview.show({ course: JSON.parse(course), pageId, player })",
            new[] { course.ToJsonString(), page, PreviewTests.Player });

        public async Task Show(JsonObject course, string page)
        {
            await Load(course, page);
            await Until("window.enlightPreview.ready");
        }

        public Task Until(string condition) => Page.WaitForFunctionAsync($"() => {condition}");
        public Task<int> Rejected() => Page.EvaluateAsync<int>("() => window.enlightPreview.rejected");
        public Task Click(string name) => Page.GetByRole(AriaRole.Button, new() { Name = name, Exact = true }).ClickAsync();

        private async Task Serve(IRoute route, string? component)
        {
            var url = new Uri(route.Request.Url);
            var origin = url.GetLeftPart(UriPartial.Authority);
            var path = url.AbsolutePath.TrimStart('/');
            var file = Path.Combine(Source, path);
            byte[]? body = null;
            if (origin is Preview or PreviewTests.Player)
            {
                if (component is not null && path == "modules/index.json") body = JsonSerializer.SerializeToUtf8Bytes(new[] { Probe });
                else if (component is not null && path == $"modules/{Probe}.js") body = Encoding.UTF8.GetBytes(component);
                else if (File.Exists(file)) body = await File.ReadAllBytesAsync(file);
                else { await route.FulfillAsync(new() { Status = 404 }); return; }
            }
            if (body is null)
            {
                Refused.Add(route.Request.Url);
                await route.AbortAsync();
                return;
            }
            var type = Path.GetExtension(path) switch
            {
                ".html" => "text/html",
                ".js" => "text/javascript",
                ".css" => "text/css",
                _ => "application/json",
            };
            await route.FulfillAsync(new() { ContentType = type, BodyBytes = body });
        }

        public async ValueTask DisposeAsync()
        {
            await browser.DisposeAsync();
            playwright.Dispose();
        }
    }
}
