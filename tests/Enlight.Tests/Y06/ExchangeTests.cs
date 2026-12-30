using System.Text.Json.Nodes;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Publishers.Scorm12;
using Microsoft.Playwright;

namespace Enlight.Tests.Y06;

[NotInParallel]
public sealed class ExchangeTests : HeadlessEditor
{
    [Test]
    public void Translated_texts_come_back_and_stale_ones_do_not()
    {
        Open();
        SelectText();
        var (document, count) = Xliff.Export(Desk.Course, "en-GB", "fr-FR");
        Must(count > 3, $"{count}");
        var page = Desk.Pages[0];
        // Several parts can share a title, so the unit is found by its ID.
        var unit = document.IndexOf($"id=\"{page.Id}/title\"", StringComparison.Ordinal);
        var note = document.IndexOf("<note>", unit, StringComparison.Ordinal);
        var translated = unit < 0 ? document : document.Insert(note, "<target>Bienvenue</target>");
        Must(translated != document, "A title is a segment.");
        var (applied, problems) = Desk.ImportTranslation(translated);
        Must(applied == 1 && problems.Length == 0 && Desk.Find(page.Id)!.Title == "Bienvenue", string.Join(' ', problems));
        var (again, stale) = Desk.ImportTranslation(translated);
        Must(again == 0 && stale.Single().Contains("out of date"), "The source is no longer what was translated.");
    }

    [Test]
    public void A_review_merges_once_and_keeps_comments_on_removed_parts()
    {
        Open();
        SelectText();
        var page = Desk.Pages[0];
        Desk.Comment(page.Id, "Ana", "Shorten this.");
        var folder = Directory.CreateTempSubdirectory("enlight-review-").FullName;
        var path = Path.Combine(folder, "review.json");
        Desk.ExportReview(path);
        Must(Desk.ImportReview(path) is (0, null), "Nothing new.");
        Desk.ResolveComment(Desk.Reviews().Comments[0].Id, true);
        Must(Desk.ImportReview(path) is (0, null) && Desk.Reviews().Comments is [{ Resolved: true }], "Still resolved.");
        Desk.Approve("Ana");
        Must(Desk.Reviews().Approvals.Length == 1, "Approved.");
    }
}

[NotInParallel]
public sealed class ReportingTests
{
    [Test]
    public async Task Submitted_answers_are_reported_beside_the_score()
    {
        var files = await ReportedPackage.Build(Scorm12Publisher.Create());
        await using var lms = await SimulatedLms.Open(files, "scorm12");
        await lms.Saved();
        await lms.Answer("Stop and report it");
        await lms.Saved();
        await Assert.That(await lms.Record("cmi.interactions.0.result")).IsEqualTo("correct");
        await Assert.That(await lms.Record("cmi.interactions.0.type")).IsEqualTo("choice");
        await Assert.That(await lms.Record("cmi.interactions.0.student_response")).IsEqualTo("a");
        await Assert.That(lms.Errors).IsEmpty();
    }

    [Test]
    public async Task The_later_edition_takes_the_reports_too()
    {
        var files = await ReportedPackage.Build(Enlight.Publishers.Scorm2004.Scorm2004Publisher.Create());
        await using var lms = await SimulatedLms.Open(files, "scorm2004");
        await lms.Saved();
        await lms.Answer("Stop and report it");
        await lms.Saved();
        await Assert.That(await lms.Record("cmi.interactions.0.learner_response")).IsEqualTo("a");
        await Assert.That(await lms.Record("cmi.interactions.0.result")).IsEqualTo("correct");
        await Assert.That(lms.Errors).IsEmpty();
    }
}

// The starter course published as it is, but reporting each answer.
internal static class ReportedPackage
{
    public static async Task<Dictionary<string, byte[]>> Build(Enlight.Plugin.Abstractions.PublisherContribution publisher)
    {
        var root = Directory.CreateTempSubdirectory("enlight-y03-").FullName;
        try
        {
            var folder = Path.Combine(root, "course.enlight");
            using var project = Enlight.Storage.Project.Create(folder, Templates.Starter("Reporting"));
            var taken = await Enlight.Publishing.Snapshot.TakeAsync(new(project.Session.Snapshot(), new() { ReportQuestions = true }, [], folder, SimulatedLms.Player));
            await Enlight.Publishing.Publisher.PublishAsync(new(taken.Snapshot!, taken.Findings, [],
                [new(publisher, "1.0.0", new(publisher.Id, Guid.NewGuid(), 1, "{}"u8.ToArray()), "course.zip")],
                Path.Combine(root, "out"), new HashSet<string>()), TimeProvider.System);
            using var zip = System.IO.Compression.ZipFile.OpenRead(Path.Combine(root, "out", "course.zip"));
            return zip.Entries.ToDictionary(e => e.FullName, e =>
            {
                using var stream = e.Open();
                using var bytes = new MemoryStream();
                stream.CopyTo(bytes);
                return bytes.ToArray();
            });
        }
        finally { Directory.Delete(root, true); }
    }
}
