using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Enlight.Plugin.Abstractions;
using Enlight.Publishing;
using Microsoft.Playwright;

namespace Enlight.Tests.B06;

public sealed class InductionPublishTests
{
    [Test]
    public async Task Both_editions_resume_the_same_course_and_record_both_scores()
    {
        using var fixture = new Warehouse();
        await fixture.Author();
        using var desk = fixture.Open();
        var modules = fixture.Modules;
        // The two editions that record results.
        foreach (var edition in Desk.Editions().Where(e => e.Suffix is "scorm12" or "scorm2004"))
            await Assert.That(modules.Apply(desk, modules.Use(desk, edition.Publisher.Id, edition.Version))).IsTrue();

        async Task<PublishReport[]> Build(string folder)
        {
            var original = Warehouse.Hash(desk);
            var taken = await desk.FreezeAsync(SimulatedLms.Player, course => modules.CheckAsync(desk, course));
            await Assert.That(taken.Findings).IsEmpty();
            var targets = modules.Tools.Editions.Where(e => e.Suffix is "scorm12" or "scorm2004")
                .Where(e => desk.Pins.Any(p => p.ModuleId == e.Publisher.Id && p.Enabled)).Select(e => new PublishTarget(e.Publisher, e.Version,
                new(e.Publisher.Id, Guid.NewGuid(), 1, "{}"u8.ToArray()), e.Suffix + ".zip")).ToArray();
            var reports = await Publisher.PublishAsync(new(taken.Snapshot!, taken.Findings, desk.Pins,
                targets, folder, new HashSet<string>()), TimeProvider.System);
            await Assert.That(Warehouse.Hash(desk)).IsEqualTo(original);
            foreach (var report in reports)
            {
                await Assert.That(report.Findings).IsEmpty();
                await Assert.That(report.Package).IsNotNull();
                var bytes = File.ReadAllBytes(Path.Combine(folder, report.Package!.Name));
                await Assert.That(Convert.ToHexStringLower(SHA256.HashData(bytes))).IsEqualTo(report.Package.Sha256);
                Console.WriteLine($"{report.CourseId} revision {report.Revision} source {report.SourceSha256} {report.Package.Name} {report.Package.Sha256}");
            }
            return reports;
        }

        var output = Path.Combine(fixture.Root, "both");
        var batch = await Build(output);
        await Assert.That(batch.Length).IsEqualTo(2);
        await Assert.That(batch.Select(r => (r.CourseId, r.Revision, r.SourceSha256)).Distinct().Count()).IsEqualTo(1);
        byte[]? first = null;
        foreach (var edition in new[] { "scorm12", "scorm2004" })
        {
            using var zip = ZipFile.OpenRead(Path.Combine(output, edition + ".zip"));
            var files = zip.Entries.ToDictionary(entry => entry.FullName, entry =>
            {
                using var file = entry.Open();
                using var bytes = new MemoryStream();
                file.CopyTo(bytes);
                return bytes.ToArray();
            });
            await Assert.That(Encoding.UTF8.GetString(files["imsmanifest.xml"])).Contains(edition + ".html");
            var course = files[PublicationSnapshot.CoursePath];
            first ??= course;
            await Assert.That(course.SequenceEqual(first)).IsTrue();
            foreach (var asset in desk.Course.Assets)
                await Assert.That(files.Values.Any(b => Convert.ToHexStringLower(SHA256.HashData(b)) == asset.Sha256)).IsTrue();
            await Assert.That(files.Keys.Any(path => path.Contains("preview", StringComparison.OrdinalIgnoreCase))).IsFalse();
            await Replay(files, edition);
        }

        var off = modules.Tools.Editions.Single(e => e.Suffix == "scorm12");
        await Assert.That(modules.Apply(desk, modules.Disable(desk, off.Publisher.Id))).IsTrue();
        var remaining = (await Build(Path.Combine(fixture.Root, "one"))).Single();
        await Assert.That(remaining.Package!.Name).IsEqualTo("scorm2004.zip");
        await Assert.That(remaining.Package.Sha256).IsEqualTo(batch.Single(r => r.Package!.Name == "scorm2004.zip").Package!.Sha256);
        await Assert.That(remaining.SourceSha256).IsEqualTo(batch[0].SourceSha256);
    }

    private static async Task Replay(Dictionary<string, byte[]> files, string edition)
    {
        await using var lms = await SimulatedLms.Open(files, edition);
        ILocator Choice(string name) => lms.Course.GetByLabel(name, new() { Exact = true });
        await lms.Saved();
        await lms.Press("Mark as done");
        await lms.Go("Knowledge check");
        await Warehouse.Answer(Choice, 0, 2, 3);
        await lms.Press("Save and exit");
        await lms.Saved("Saved. You can close this window.");
        await lms.Page.EvaluateAsync("() => window.enlightLms.relaunch()");
        await lms.Saved();
        await Assertions.Expect(Choice("Marked route")).ToBeCheckedAsync();
        foreach (var correct in new[] { 3, 4 })
        {
            if (correct == 4) await lms.Press("Try again");
            await Warehouse.Answer(Choice, correct == 3 ? 2 : 0, 5, correct);
            await lms.Press("Submit answers");
            await lms.Saved();
            var modern = edition == "scorm2004";
            await Assert.That(await lms.Record(modern ? "cmi.score.raw" : "cmi.core.score.raw"))
                .IsEqualTo(correct == 3 ? "60" : "80");
            await Assert.That(await lms.Record(modern ? "cmi.success_status" : "cmi.core.lesson_status"))
                .IsEqualTo(correct == 3 ? "failed" : "passed");
            if (modern)
            {
                await Assert.That(await lms.Record("cmi.completion_status")).IsEqualTo("completed");
                await Assert.That(await lms.Record("cmi.score.scaled")).IsEqualTo(correct == 3 ? "0.6" : "0.8");
            }
        }
        await Assert.That(lms.Errors).IsEmpty();
    }
}
