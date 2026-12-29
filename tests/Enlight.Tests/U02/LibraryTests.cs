using Enlight.Application;
using Enlight.Contracts;
using Enlight.Storage;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Playwright;
using SkiaSharp;
using static Enlight.Tests.L02.Browser;

namespace Enlight.Tests.U02;

// The media library and block templates through the desk the window uses. File choosers and drawing are the window's.
public sealed class LibraryTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("enlight-library-").FullName;
    private readonly FakeTimeProvider clock = new();
    public void Dispose() => Directory.Delete(root, true);

    private sealed class Immediate : IUiDispatcher
    {
        public void Post(Action action) => action();
    }

    private Desk Open(string name = "course")
    {
        var folder = Path.Combine(root, name + ".enlight");
        if (!Directory.Exists(folder)) Project.Create(folder, Templates.Starter("Induction")).Dispose();
        return Desk.Open(folder, new Reactive.Timers(clock, new Immediate()));
    }

    private string Picture(string name, SKColor color)
    {
        using var bitmap = new SKBitmap(4, 4);
        bitmap.Erase(color);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        var path = Path.Combine(root, name);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    private string Written(string name, string text)
    {
        var path = Path.Combine(root, name);
        File.WriteAllText(path, text);
        return path;
    }

    private static CourseNode Block(Desk desk, int page) =>
        desk.Children(desk.Children(desk.Pages[page].Id)[0].Id)[0];

    private static string Shape(Desk desk) => string.Join(';',
        desk.Course.Nodes.Select(n => $"{n.Id:N} {n.Title} {string.Join(',', n.AssetIds)}"));

    [Test]
    public async Task A_shared_file_is_stored_once_replaced_everywhere_and_removed_only_when_unlinked()
    {
        using var desk = Open();
        var file = desk.Import(Picture("vest.png", SKColors.Orange)).Node!.Value;
        await Assert.That(desk.Import(Picture("again.png", SKColors.Orange)).Node).IsEqualTo(file);
        var first = desk.InsertMedia(file, Block(desk, 0).Id, "Vest").Node!.Value;
        var second = desk.InsertMedia(file, Block(desk, 1).Id, "Vest again").Node!.Value;
        await Assert.That(desk.Media.Single().Uses.Length).IsEqualTo(2);

        var digest = desk.FindAsset(file)!.Sha256;
        await Assert.That(desk.Replace(file, Picture("new.png", SKColors.Yellow)).Problem).IsNull();
        await Assert.That(desk.FindAsset(file)!.Sha256).IsNotEqualTo(digest);
        await Assert.That(desk.Find(first)!.AssetIds.Single()).IsEqualTo(file);
        await Assert.That(desk.Replace(file, Written("notes.txt", "no")).Problem).IsNotNull();

        var refused = desk.RemoveMedia(file, unlink: false).Problem!;
        await Assert.That(refused).Contains("Safety equipment").And.Contains("Marked walkways");
        await Assert.That(desk.RemoveMedia(file, unlink: true).Problem).IsNull();
        await Assert.That(desk.Find(first)).IsNull();
        await Assert.That(desk.Find(second)).IsNull();
        await Assert.That(desk.Media).IsEmpty();
        desk.Undo();
        await Assert.That(desk.Find(second)).IsNotNull();
        await Assert.That(desk.Media.Single().Uses.Length).IsEqualTo(2);
    }

    [Test]
    public async Task Captions_transcripts_and_descriptions_reach_the_preview()
    {
        using var desk = Open();
        var video = desk.Import(Written("lift.mp4", "\0\0\0\u0018ftypmp42")).Node!.Value;
        var component = desk.InsertMedia(video, Block(desk, 0).Id, "Lifting").Node!.Value;
        var captions = desk.Import(Written("lift.vtt", "WEBVTT\n\n00:00.000 --> 00:01.000\nBend.\n")).Node!.Value;
        await Assert.That(desk.SetCaptions(component, video).Problem).IsNotNull();
        await Assert.That(desk.SetCaptions(component, captions).Problem).IsNull();
        var node = desk.Find(component)!;
        var fields = Desk.FieldsOf(node) with { Transcript = "Bend your knees.", Caption = "Lifting safely" };
        desk.Type(Desk.Compose(node, fields).Node!);
        desk.Flush();
        await Assert.That(Desk.FieldsOf(desk.Find(component)!)).IsEqualTo(fields);

        var image = desk.InsertMedia(desk.Import(Picture("sign.png", SKColors.Red)).Node!.Value, component, "Sign").Node!.Value;
        var picture = desk.Find(image)!;
        await Assert.That(Desk.FieldsOf(picture).Alt).IsEqualTo("Sign");
        await Assert.That(Desk.Compose(picture, Desk.FieldsOf(picture) with { Alt = " " }).Problem).IsNotNull();
        await Assert.That(Desk.Compose(picture, Desk.FieldsOf(picture) with { Alt = "", Decorative = true }).Problem).IsNull();
        await Assert.That(PreviewScript.Show(desk.Course, desk.Pages[0].Id))
            .Contains("Bend your knees.").And.Contains(".vtt");

        // Taking captions out of the library leaves the video.
        await Assert.That(desk.RemoveMedia(captions, unlink: true).Problem).IsNull();
        await Assert.That(desk.Find(component)!.AssetIds.Single()).IsEqualTo(video);
    }

    // Two linked blocks with media, in one article.
    private (Guid Article, Guid First, Guid Second) Pair(Desk desk, out string source)
    {
        var first = Block(desk, 0).Id;
        source = Picture("helmet.png", SKColors.Blue);
        var picture = desk.InsertMedia(desk.Import(source).Node!.Value, first, "Helmet").Node!.Value;
        desk.Insert(Insertable.Block, first);
        var article = desk.Find(first)!.ParentId;
        var second = desk.Children(article)[1].Id;
        var text = desk.Children(second)[0];
        // A link has no window control yet.
        desk.Type(text with { Title = "See the helmet" });
        desk.Flush();
        desk.Dispose();
        using (var project = Project.Open(Path.Combine(root, "course.enlight")))
        {
            var course = project.Session.Snapshot();
            var node = course.Nodes.Single(n => n.Id == text.Id);
            project.Session.Execute(new(course.Header.Id, course.Header.Revision,
                [new EditNode(node with { Links = [picture, desk.Pages[1].Id] })]));
        }
        return (article, first, second);
    }

    [Test]
    public async Task A_template_inserted_twice_makes_independent_copies_that_outlive_their_source()
    {
        var store = new TemplateStore(Path.Combine(root, "templates"));
        var seed = Open();
        var (article, first, second) = Pair(seed, out var source);
        using (var desk = Open())
        {
            var template = store.Save(desk, article, "Helmet pair");
            await Assert.That(template.Outside.Single()).Contains("Marked walkways");
            await Assert.That(template.Preview.Any(line => line.Contains("Helmet: Helmet"))).IsTrue();
            await Assert.That(store.List("helmet").Single().Id).IsEqualTo(template.Id);
            await Assert.That(store.List("absent")).IsEmpty();
            File.Delete(source);

            var one = store.Insert(desk, template, desk.Pages[1].Id).Node!.Value;
            var two = store.Insert(desk, template, desk.Pages[1].Id).Node!.Value;
            await Assert.That(new[] { first, second }).DoesNotContain(one);
            await Assert.That(one).IsNotEqualTo(two);

            // Change one copy, then delete the originals.
            var title = desk.Find(one)! with { Title = "Changed copy" };
            desk.Type(title);
            desk.Flush();
            await Assert.That(desk.Find(two)!.Title).IsNotEqualTo("Changed copy");
            // The second block links into the first, so it goes first.
            await Assert.That(desk.Delete(second).Problem).IsNull();
            await Assert.That(desk.Delete(first).Problem).IsNull();
            await Assert.That(store.List().Single().Nodes.Any(n => n.Title == "Changed copy")).IsFalse();
        }

        using var again = Open();
        var copies = again.Course.Nodes.Where(n => n.Title == "See the helmet").ToArray();
        await Assert.That(copies.Length).IsEqualTo(2);
        foreach (var copy in copies)
        {
            var linked = again.Find(copy.Links.Single())!;
            await Assert.That(linked.Title).IsEqualTo("Helmet");
            await Assert.That(again.PageOf(linked.Id)).IsEqualTo(again.Pages[1].Id);
            await Assert.That(Desk.FieldsOf(linked).Alt).IsEqualTo("Helmet");
            await Assert.That(File.Exists(Path.Combine(again.Folder, again.FindAsset(linked.AssetIds.Single())!.RelativePath)))
                .IsTrue();
        }
        await Assert.That(copies[0].Links.Single()).IsNotEqualTo(copies[1].Links.Single());

        // Into a course that has never seen the file.
        using var other = Open("other");
        var saved = store.List().Single();
        await Assert.That(store.Insert(other, saved, other.Pages[0].Id).Problem).IsNull();
        await Assert.That(other.Media.Single().Uses.Length).IsEqualTo(1);
    }

    [Test]
    public async Task A_missing_dependency_is_told_first_and_a_damaged_template_changes_nothing()
    {
        var store = new TemplateStore(Path.Combine(root, "templates"));
        using var desk = Open();
        var block = Block(desk, 0).Id;
        desk.InsertMedia(desk.Import(Picture("map.png", SKColors.Green)).Node!.Value, block, "Map");
        var template = store.Save(desk, block, "Map");
        var before = Shape(desk);

        var foreign = template with { Modules = [.. template.Modules, "org.example.timeline"] };
        await Assert.That(TemplateStore.Missing(desk, foreign).Single()).IsEqualTo("org.example.timeline");
        await Assert.That(TemplateStore.Missing(desk, template)).IsEmpty();
        await Assert.That(Shape(desk)).IsEqualTo(before);

        File.WriteAllText(store.FileOf(template, template.Assets.Single()), "not the picture");
        await Assert.That(store.Insert(desk, template, block).Problem).Contains("damaged");
        await Assert.That(Shape(desk)).IsEqualTo(before);
        store.Delete(template);
        await Assert.That(store.List()).IsEmpty();
    }

    [Test]
    public async Task Formatted_text_becomes_lists_and_emphasis_and_never_markup()
    {
        await using var browser = await L02.Browser.Open();
        var course = Lesson();
        var node = course["nodes"]!.AsArray().First(n => n!["activity"]?["moduleId"]!.GetValue<string>() == "org.enlight.text")!;
        node["activity"]!["data"]!["text"] =
            "Wear **boots** and a *vest*.\n\n- Look left\n- Look **right**\n\n1. Stop\n2. Report\n\n2 * 3 * 4 <img src=x>";
        await browser.Start(course);
        var box = browser.Page.Locator(".enl-text").First;
        await Assertions.Expect(box.Locator("strong")).ToHaveTextAsync(["boots", "right"]);
        await Assertions.Expect(box.Locator("em")).ToHaveTextAsync(["vest"]);
        await Assertions.Expect(box.Locator("ul > li")).ToHaveCountAsync(2);
        await Assertions.Expect(box.Locator("ol > li")).ToHaveTextAsync(["Stop", "Report"]);
        await Assertions.Expect(box.GetByText("2 * 3 * 4 <img src=x>")).ToBeVisibleAsync();
        await Assertions.Expect(box.Locator("img")).ToHaveCountAsync(0);
    }
}
