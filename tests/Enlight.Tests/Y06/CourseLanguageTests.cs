using System.Text;
using System.Text.RegularExpressions;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Enlight.Publishers.Html5;
using Enlight.Publishers.Xapi;
using Enlight.Publishing;
using Enlight.Storage;
using Goo;
using Microsoft.Playwright;

namespace Enlight.Tests.Y06;

[NotInParallel]
public sealed partial class CourseLanguageTests : HeadlessEditor
{
    private static string Player
    {
        get
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);
            while (!File.Exists(Path.Combine(folder!.FullName, "Enlight.slnx"))) folder = folder.Parent;
            return Path.Combine(folder.FullName, "src", "Enlight.Player");
        }
    }

    private static byte[] Bytes(SnapshotFile file)
    {
        using var from = file.Open();
        using var to = new MemoryStream();
        from.CopyTo(to);
        return to.ToArray();
    }

    private static string Text(SnapshotFile file) => Encoding.UTF8.GetString(Bytes(file));

    private Task<Preparation> Take(string language)
    {
        var folder = Path.Combine(root, "published.enlight");
        if (!Directory.Exists(folder)) Project.Create(folder, Templates.Starter("Induction")).Dispose();
        return Snapshot.TakeAsync(new(Project.ReadOnly(folder).Committed, new CourseTheme { Language = language }, [], folder, Player));
    }

    [GeneratedRegex(@"^    '((?:[^'\\]|\\.)+)': \[(.+)\],$", RegexOptions.Multiline)]
    private static partial Regex Phrases();
    [GeneratedRegex(@"'((?:[^'\\]|\\.)*)'")]
    private static partial Regex Quoted();
    [GeneratedRegex(@"\{\d\}")]
    private static partial Regex Places();

    [Test]
    public void Every_phrase_is_in_every_language_the_editor_offers()
    {
        var words = File.ReadAllText(Path.Combine(Player, "src", "words.ts")).ReplaceLineEndings("\n");
        var columns = Quoted().Matches(words.Split("const languages = [")[1].Split(']')[0]).Select(m => m.Groups[1].Value);
        Must(CourseLanguage.Spoken.Select(s => s.Code).SequenceEqual(["en", .. columns]), "The editor offers what the player speaks.");
        var phrases = Phrases().Matches(words);
        Must(phrases.Count == words.Split('\n').Count(line => line.StartsWith("    '", StringComparison.Ordinal)), "Each phrase is read.");
        foreach (Match phrase in phrases)
        {
            var said = Quoted().Matches(phrase.Groups[2].Value).Select(m => m.Groups[1].Value).ToArray();
            string[] Of(string text) => [.. Places().Matches(text).Select(m => m.Value).Order()];
            Must(said.Length == CourseLanguage.Spoken.Count - 1 && said.All(s => s.Trim().Length > 0
                && Of(s).SequenceEqual(Of(phrase.Groups[1].Value))), $"“{phrase.Groups[1].Value}” lacks a language or a value.");
        }
    }

    [Test]
    public async Task Published_pages_and_manifests_carry_the_language()
    {
        var plain = (await Take("")).Snapshot!;
        Must(plain.Language() == "und" && plain.Files.Where(f => f.Path.EndsWith(".html")).All(f => Text(f).Contains("<html lang=\"en\">")),
            "Without a choice the pages stay as they were.");
        var marked = (await Take("pt-BR")).Snapshot!;
        var pages = marked.Files.Where(f => f.Path.EndsWith(".html")).ToArray();
        Must(pages.Length == 8 && pages.All(f => Text(f).Contains("<html lang=\"pt-BR\">")), "Every page is marked.");
        Must((await Take("ar")).Snapshot!.Files.Single(f => f.Path == "scorm12.html") is var arabic
            && Text(arabic).Contains("<html lang=\"ar\" dir=\"rtl\">"), "Arabic is read from the right.");
        Must((await Take("x\"><script>")).Snapshot is null, "What is no language is never written into a page.");
        foreach (var (publisher, manifest, count) in new[] { (XapiPublishers.CreateXapi(), XapiPublishers.Tincan, 2),
            (XapiPublishers.CreateCmi5(), XapiPublishers.Structure, 4) })
        {
            var package = await publisher.Build(new(marked, "{}"u8.ToArray()), default);
            Must(Text(package.Files.Single(f => f.Path == manifest)).Split("lang=\"pt-BR\"").Length == count + 1, $"{manifest} names it.");
        }
    }

    [Test]
    [Arguments("fr-CA", "ltr", "Suivant", "Menu du cours", "Votre progression est conservée dans ce navigateur.", "Recommencer")]
    [Arguments("ar", "rtl", "التالي", "قائمة الدورة", "يُحفظ تقدّمك في هذا المتصفح.", "البدء من جديد")]
    [Arguments("ja", "ltr", "Next", "Course menu", "Your progress is kept in this browser.", "Start again")]
    public async Task A_published_course_speaks_its_language(string language, string direction, string next, string menu, string saved, string again)
    {
        const string Origin = "http://site.test/";
        var package = await Html5Publisher.Create().Build(new((await Take(language)).Snapshot!, "{}"u8.ToArray()), default);
        var files = package.Files.ToDictionary(f => f.Path, Bytes);
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Channel = "msedge" });
        var page = await browser.NewPageAsync();
        page.SetDefaultTimeout(10_000);
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        await page.RouteAsync(Origin + "**", async route =>
        {
            var path = new Uri(route.Request.Url).AbsolutePath.TrimStart('/');
            if (path.Length == 0) path = "index.html";
            if (!files.TryGetValue(path, out var body)) { await route.FulfillAsync(new() { Status = 404 }); return; }
            await route.FulfillAsync(new() { BodyBytes = body, ContentType = Path.GetExtension(path) switch
                { ".html" => "text/html", ".js" => "text/javascript", ".css" => "text/css", ".json" => "application/json", _ => "image/png" } });
        });
        await page.GotoAsync(Origin);
        await page.GetByRole(AriaRole.Navigation, new() { Name = menu, Exact = true }).WaitForAsync(new() { State = WaitForSelectorState.Attached });
        await page.GetByRole(AriaRole.Button, new() { Name = next, Exact = true }).ClickAsync();
        await page.GetByText(saved, new() { Exact = true }).WaitForAsync();
        Must(await page.Locator("#restart").TextContentAsync() == again, "The page around the player speaks it too.");
        Must(await page.EvaluateAsync<string>("() => document.documentElement.lang + ' ' + getComputedStyle(document.querySelector('.enl-player')).direction")
            == $"{language} {direction}", "The page is marked.");
        // What hides off the page must hide on the side that cannot be scrolled to.
        Must(await page.EvaluateAsync<bool>("""
            () => {
                const root = document.getElementById('root'), at = document.querySelector('.enl-main h2').getBoundingClientRect();
                return root.scrollWidth <= root.clientWidth && at.left >= 0 && at.right <= innerWidth;
            }
            """), "The lesson is on the screen.");
        Must(await page.TitleAsync() == "Induction", "The tab names the course.");
        if (Environment.GetEnvironmentVariable("ENLIGHT_SHOT") is { } shot) await page.ScreenshotAsync(new() { Path = $"{shot}-{language}.png" });
        Must(errors.Count == 0, string.Join("\n", errors));
    }

    [Test]
    public void The_language_is_chosen_in_settings_kept_by_kits_and_set_for_a_translation()
    {
        Open(height: 1700);
        Click(AccessibilityRole.Button, "Course");
        Click(AccessibilityRole.Button, "course language: Français");
        Must(Desk.Theme.Language == "fr", "It is chosen.");
        Must(PreviewScript.Theme(Desk.Course, Desk.Theme).Contains("\"language\":\"fr\""), "The preview is told.");
        Click(AccessibilityRole.TextInput, "Language code");
        host!.TypeText("-CA");
        Click(AccessibilityRole.Button, "Save the language code");
        Must(Desk.Theme.Language == "fr-CA", "A region can be added.");
        if (Environment.GetEnvironmentVariable("ENLIGHT_SHOT") is { } shot) host.Capture().SavePng(shot + "-settings.png");
        Click(AccessibilityRole.Button, "brand kits: Dark kits");
        Click(AccessibilityRole.Button, "Use the Library look");
        Must(Desk.Theme is { Preset: "dark", Language: "fr-CA" }, "A kit leaves it alone.");
        Must(Desk.SetTheme(Desk.Theme with { Language = "french please" }).Problem is not null, "A name is no code.");

        var copy = Path.Combine(root, "Induction de.enlight");
        Desk.StartTranslation(copy, "fr-CA", "de", []);
        Must(Desk.Theme.Language == "fr-CA" && Project.ReadOnly(copy).Theme is { Language: "de", Preset: "dark" }, "The copy is in the other language.");
    }
}
