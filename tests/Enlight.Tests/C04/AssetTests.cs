using System.Diagnostics;
using System.Text.Json;
using Enlight.Assets;
using Enlight.Contracts;
using Enlight.Search;
using Enlight.Storage;

namespace Enlight.Tests.C04;

public sealed class AssetTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("enlight-asset-tests-").FullName;
    private static CourseContent Empty() => new(new Course(Guid.NewGuid(), 0, "Induction"), [], [], null);
    private string Fixture(string name, string text)
    {
        var file = Path.Combine(root, name);
        File.WriteAllText(file, text);
        return file;
    }
    public void Dispose() => Directory.Delete(root, true);

    [Test]
    public async Task Shared_assets_replace_undo_and_verify()
    {
        var folder = Path.Combine(root, "media.enlight");
        var first = Fixture("a.txt", "Original");
        var second = Fixture("b.txt", "Updated");
        Asset item;
        using (var project = Project.Create(folder, Empty()))
        {
            item = Library.Import(project, first);
            await Assert.That(Library.Import(project, first)).IsEqualTo(item);
            var course = project.Session.Snapshot();
            await Assert.That(course.Header.Revision).IsEqualTo(1L);
            var unused = Library.Import(project, second);
            await Assert.That(Library.Remove(project, unused.Id)).IsEqualTo(Rejection.None);
            CourseNode Page() => new(Guid.NewGuid(), course.Header.Id, NodeKind.Page, "Lesson", 0,
                [], [], [item.Id], null);
            var added = project.Session.Execute(new(course.Header.Id, 3, [new InsertNode(Page(),0), new InsertNode(Page(),1)]));
            await Assert.That(added).IsEqualTo(Rejection.None);
            await Assert.That(Library.Uses(project.Session.Snapshot(), item.Id).Length).IsEqualTo(2);
            await Assert.That(Library.Remove(project, item.Id)).IsEqualTo(Rejection.InvalidEdit);
            var updated = Library.Import(project, second, item.Id);
            await Assert.That(updated.Id).IsEqualTo(item.Id);
            await Assert.That(File.ReadAllText(Path.Combine(folder, updated.RelativePath))).IsEqualTo("Updated");
            await Assert.That(Directory.GetFiles(Path.Combine(folder,"assets","originals")).Length).IsEqualTo(2);
            await Assert.That(project.Session.Undo(5)).IsEqualTo(Rejection.None);
            await Assert.That(project.Session.Snapshot().Assets.Single()).IsEqualTo(item);
        }
        using (var reopened = Project.Open(folder))
            await Assert.That(reopened.Session.Snapshot().Assets.Single()).IsEqualTo(item);
        File.WriteAllText(Path.Combine(folder, item.RelativePath), "damage");
        await Assert.That(() => Project.Open(folder)).Throws<InvalidDataException>();
    }

    [Test]
    public async Task Image_import_checks_content_and_preserves_bytes()
    {
        var folder = Path.Combine(root, "art.enlight");
        using var project = Project.Create(folder, Empty());
        var image = Path.Combine(root, "unlabelled.bin");
        using var bitmap = new SkiaSharp.SKBitmap(8, 8);
        bitmap.Erase(SkiaSharp.SKColors.Teal);
        using var png = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        var bytes = png.ToArray();
        File.WriteAllBytes(image, bytes);
        var item = Library.Import(project, image);
        await Assert.That(item.MediaType).IsEqualTo("image/png");
        await Assert.That(File.ReadAllBytes(Path.Combine(folder, item.RelativePath)).SequenceEqual(bytes)).IsTrue();
        File.WriteAllBytes(image, bytes[..12]);
        await Assert.That(() => Library.Import(project, image)).Throws<InvalidDataException>();
        var text = Fixture("other.txt", "text");
        await Assert.That(() => Library.Import(project, text, item.Id)).Throws<InvalidDataException>();
        await Assert.That(project.Session.Snapshot().Header.Revision).IsEqualTo(1L);
    }

    [Test]
    public async Task Index_rebuild_preserves_content()
    {
        using var project = Project.Create(Path.Combine(root, "index.enlight"), Empty());
        var caption = Library.Import(project, Fixture("lesson.vtt","WEBVTT\n\n00:00:00.000 --> 00:00:01.000\nSafe route"));
        var page = new CourseNode(Guid.NewGuid(), project.Session.Snapshot().Header.Id, NodeKind.Page, "Café", 0, [], [], [caption.Id], null);
        project.Session.Execute(new(page.ParentId, 1, [new InsertNode(page, 0)]));
        var type = ProjectJson.Default.CourseContent;
        var content = project.Session.Snapshot();
        var before = JsonSerializer.Serialize(content, type);
        using var index = new CourseIndex();
        index.Rebuild(content, _ => ["walkway"], _ => "safe route");
        await Assert.That(index.Find("CAFE walkway").Single()).IsEqualTo(page.Id);
        await Assert.That(index.Find("route").Single()).IsEqualTo(caption.Id);
        index.Rebuild(content);
        await Assert.That(index.Find("walkway").Count).IsEqualTo(0);
        await Assert.That(index.Find("café").Single()).IsEqualTo(page.Id);
        await Assert.That(JsonSerializer.Serialize(content, type)).IsEqualTo(before);
        await Assert.That(JsonSerializer.Serialize(project.Session.Snapshot(), type)).IsEqualTo(before);
    }

    [Test]
    public async Task Kill_at_promotion_and_commit_boundaries()
    {
        foreach (var phase in new[] { "before-promote", "after-promote", "before-commit", "after-commit" })
        {
            var folder = Path.Combine(root, phase + ".enlight");
            using (Project.Create(folder, Empty())) { }
            File.WriteAllText(Path.Combine(folder, "fixture.txt"), phase);
            var target = new DirectoryInfo(AppContext.BaseDirectory);
            var host = Path.GetFullPath(Path.Combine(target.FullName, "../../../../Enlight.FaultHost/bin",
                target.Parent!.Name, target.Name, "Enlight.FaultHost.dll"));
            using var child = Process.Start(new ProcessStartInfo("dotnet")
            {
                ArgumentList = { host, folder, phase },
                CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true
            })!;
            try
            {
                var signal = await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(15));
                await Assert.That(signal).IsEqualTo(phase);
            }
            finally
            {
                if (!child.HasExited) child.Kill();
                await child.WaitForExitAsync();
            }
            using var reopened = Project.Open(folder);
            int expected = phase == "after-commit" ? 1 : 0;
            await Assert.That(reopened.Session.Snapshot().Assets.Length).IsEqualTo(expected);
            await Assert.That(Directory.GetFiles(Path.Combine(folder,"assets","originals")).Length).IsEqualTo(expected);
            var result = Library.Import(reopened, Path.Combine(folder, "fixture.txt"));
            await Assert.That(File.ReadAllText(Path.Combine(folder, result.RelativePath))).IsEqualTo(phase);
            await Assert.That(reopened.Session.Snapshot().Header.Revision).IsEqualTo(1L);
        }
    }
}
