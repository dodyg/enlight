using Enlight.Application;
using Enlight.Contracts;
using Goo;

namespace Enlight.Tests.D05;

// Markdown in and out of a course.
[NotInParallel]
public sealed class ExchangeTests : HeadlessEditor
{
    private const string Manual = """
        ---
        title: Forklift induction
        owner: nobody
        ---
        Read this first, see [the rules][r].

        ## Before entry

        Wear **boots**.

        ![A boot](images/boot.png)

        ---

        ### Paperwork

        ```
        ## not a lesson
        ```

        ![gone](../missing.png)

        ## Inside

        [r]: https://x.test/rules
        """;

    // A one pixel PNG.
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    private string Write()
    {
        var folder = Path.Combine(root, "manual");
        Directory.CreateDirectory(Path.Combine(folder, "images"));
        File.WriteAllBytes(Path.Combine(folder, "images", "boot.png"), Png);
        var file = Path.Combine(folder, "manual.md");
        File.WriteAllText(file, Manual);
        return file;
    }

    [Test]
    public async Task Headings_rules_and_images_become_structure_and_problems_are_named()
    {
        var plan = MarkdownExchange.Read(Write());
        await Assert.That(plan.Title).IsEqualTo("Forklift induction");
        await Assert.That(plan.Lessons.Select(l => l.Title).ToArray())
            .IsEquivalentTo(new[] { "Forklift induction", "Before entry", "Inside" });
        var entry = plan.Lessons[1];
        await Assert.That(entry.Articles.Select(a => a.Title).ToArray())
            .IsEquivalentTo(new[] { "Before entry", "Paperwork" });
        await Assert.That(entry.Articles[0].Blocks.Single().Parts.Count).IsEqualTo(2);
        await Assert.That(plan.Images.Single()).EndsWith("boot.png");
        await Assert.That(plan.Lessons[0].Articles[0].Blocks[0].Parts[0].Text).Contains("[r]: https://x.test/rules");
        await Assert.That(entry.Articles[1].Blocks[0].Parts[0].Text).Contains("## not a lesson");
        await Assert.That(entry.Articles[1].Blocks[0].Parts[0].Text).Contains("![gone](../missing.png)");
        await Assert.That(string.Join(" ", plan.Notes)).Contains("owner");
        await Assert.That(string.Join(" ", plan.Notes)).Contains("../missing.png");

        var folder = MarkdownExchange.Read(Path.Combine(root, "manual"));
        await Assert.That(folder.Lessons.Length).IsEqualTo(plan.Lessons.Length);
    }

    [Test]
    public void An_import_is_one_change_and_an_export_reads_back_the_same()
    {
        var file = Write();
        Open();
        var lessons = Desk.Children(Desk.Course.Header.Id).Length;
        var revision = Desk.Course.Header.Revision;
        var plan = MarkdownExchange.Read(file);

        Must(Desk.ImportMarkdown(plan).Problem is null, "Imported.");
        Must(Desk.Children(Desk.Course.Header.Id).Length == lessons + 3, "Three lessons are added.");
        Must(Desk.Course.Assets.Length == 1, "The image is in the library.");

        var output = Path.Combine(root, "out");
        Directory.CreateDirectory(output);
        var (written, _) = Desk.ExportMarkdown(output);
        var again = MarkdownExchange.Read(written);
        Must(again.Lessons.Length == lessons + 3 && again.Images.Length == 1,
            $"Read back: {again.Lessons.Length} lessons, {again.Images.Length} images.");
        var (second, _) = Desk.ExportMarkdown(output);
        Must(second != written && File.Exists(written), "Nothing is written over.");

        Must(Desk.Undo().Problem is null, "Undo.");
        Must(Desk.Children(Desk.Course.Header.Id).Length == lessons, "One undo removes the import.");
        Must(Desk.Course.Header.Revision > revision, "History moves on.");
    }

    [Test]
    public void A_bad_image_stops_the_import_before_anything_changes()
    {
        var file = Write();
        File.WriteAllText(Path.Combine(root, "manual", "images", "boot.png"), "not a picture");
        Open();
        var revision = Desk.Course.Header.Revision;
        var result = Desk.ImportMarkdown(MarkdownExchange.Read(file));
        Must(result.Problem is not null, "Refused.");
        Must(Desk.Course.Header.Revision == revision && Desk.Course.Assets.Length == 0, "Nothing changed.");
    }
}
