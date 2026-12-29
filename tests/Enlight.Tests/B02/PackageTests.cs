using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Enlight.Publishing;
using Enlight.Storage;
using Microsoft.Extensions.Time.Testing;

namespace Enlight.Tests.B02;

public sealed class PackageTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("enlight-b02-").FullName;
    private readonly FakeTimeProvider clock = new();
    public void Dispose() => Directory.Delete(root, true);

    private string Output => Path.Combine(root, "output");
    private string Out(string name) => Path.Combine(Output, name);

    private static string Player
    {
        get
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);
            while (!File.Exists(Path.Combine(folder!.FullName, "Enlight.slnx"))) folder = folder.Parent;
            return Path.Combine(folder.FullName, "src", "Enlight.Player");
        }
    }

    private async Task<PublicationSnapshot> Take()
    {
        var folder = Path.Combine(root, $"{Guid.NewGuid():N}.enlight");
        using var project = Project.Create(folder, Templates.Starter("Induction"));
        var taken = await Snapshot.TakeAsync(new(project.Session.Snapshot(), new(), [], folder, Player));
        return taken.Snapshot!;
    }

    private static SnapshotFile Text(string path, string content) => new(path, Encoding.UTF8.GetBytes(content));

    private static PublisherContribution Publisher_(
        string id, Func<PublishJob, Package>? build = null, PublisherCapabilities? can = null,
        PublisherLimits? limits = null) =>
        new(id, "Test 1.0", 1, can ?? new(true, true, true, true, false), limits ?? new(), (_, _) => [],
            (job, _) => Task.FromResult(build?.Invoke(job) ?? new Package(job.Snapshot.Files, "player.html")));

    private static PublishTarget Target(PublisherContribution publisher, string? file = null, long? most = null) =>
        new(publisher, "1.0.0", new(publisher.Id, Guid.NewGuid(), 1, "{\"secret\":\"preset-marker\"}"u8.ToArray()),
            file ?? $"{publisher.Id}.zip", most);

    private Task<PublishReport[]> Publish(
        PublicationSnapshot snapshot, PublishTarget[] targets, CancellationToken cancellation = default,
        params string[] accepted) =>
        Publisher.PublishAsync(new(snapshot, [], [], targets, Output, accepted.ToHashSet()), clock, cancellation);

    private static string Digest(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));

    [Test]
    public async Task The_same_files_give_the_same_zip_bytes_with_fixed_metadata()
    {
        var snapshot = await Take();
        var reversed = Publisher_("dev.enlight.b", job => new([.. job.Snapshot.Files.Reverse()], "player.html"));
        var first = (await Publish(snapshot, [Target(Publisher_("dev.enlight.a"))])).Single();
        var bytes = File.ReadAllBytes(Out("dev.enlight.a.zip"));
        clock.Advance(TimeSpan.FromDays(400));
        var second = (await Publish(await Take(), [Target(Publisher_("dev.enlight.a"))])).Single();
        var other = (await Publish(snapshot, [Target(reversed)])).Single();

        await Assert.That(other.Package!.Sha256).IsEqualTo(first.Package!.Sha256);
        // A second course with other IDs differs, the same snapshot later does not.
        var later = (await Publish(snapshot, [Target(Publisher_("dev.enlight.a"))])).Single();
        await Assert.That(File.ReadAllBytes(Out("dev.enlight.a.zip"))).IsEquivalentTo(bytes);
        await Assert.That(later.Package!.Sha256).IsNotEqualTo(second.Package!.Sha256);
        await Assert.That(later.Package.Sha256).IsEqualTo(Digest(Out("dev.enlight.a.zip")));

        using var zip = ZipFile.OpenRead(Out("dev.enlight.a.zip"));
        var names = zip.Entries.Select(e => e.FullName).ToArray();
        await Assert.That(string.Join('|', names)).IsEqualTo(string.Join('|', names.Order(StringComparer.Ordinal)));
        await Assert.That(zip.Entries.All(e => e.LastWriteTime.DateTime == new DateTime(1980, 1, 1)
            && e.ExternalAttributes == 0 && !e.FullName.StartsWith('/') && !e.FullName.Contains('\\'))).IsTrue();

        var report = File.ReadAllText(Out("dev.enlight.a.report.json"));
        await Assert.That(report).Contains(later.Package.Sha256).And.Contains(snapshot.SourceSha256)
            .And.DoesNotContain("preset-marker").And.DoesNotContain(root.Replace("\\", "\\\\"));
        await Assert.That(JsonSerializer.Deserialize(report, ReportJson.Default.PublishReport)!.PublisherVersion)
            .IsEqualTo("1.0.0");
        await Assert.That(names.Any(n => n.EndsWith("report.json", StringComparison.Ordinal))).IsFalse();
    }

    [Test]
    public async Task A_batch_completes_one_target_when_another_fails()
    {
        var snapshot = await Take();
        var broken = Publisher_("dev.enlight.broken", _ => throw new InvalidOperationException("boom"));
        var reports = await Publish(snapshot, [Target(broken), Target(Publisher_("dev.enlight.works"))]);

        await Assert.That(reports[0].Package).IsNull();
        await Assert.That(reports[0].Findings.Single().Code).IsEqualTo("publisher-failed");
        await Assert.That(reports[1].Package).IsNotNull();
        await Assert.That(reports.Select(r => r.SourceSha256).Distinct().Count()).IsEqualTo(1);
        await Assert.That(File.Exists(Out("dev.enlight.works.zip"))).IsTrue();
        await Assert.That(File.Exists(Out("dev.enlight.broken.zip"))).IsFalse();
        await Assert.That(File.Exists(Out("dev.enlight.broken.failed.json"))).IsTrue();
        await Assert.That(Directory.GetDirectories(Output)).IsEmpty();

        var twice = await Publish(snapshot,
            [Target(Publisher_("dev.enlight.one"), "same.zip"), Target(Publisher_("dev.enlight.two"), "SAME.zip")]);
        await Assert.That(twice.All(r => r.Package is null)).IsTrue();
        var outside = (await Publish(snapshot, [Target(Publisher_("dev.enlight.one"), "../out.zip")])).Single();
        await Assert.That(outside.Findings.Single().Code).IsEqualTo("file-name");
    }

    [Test]
    public async Task A_failed_or_cancelled_build_keeps_the_previous_package()
    {
        var snapshot = await Take();
        await Publish(snapshot, [Target(Publisher_("dev.enlight.a"))]);
        var (zip, report) = (Digest(Out("dev.enlight.a.zip")), Digest(Out("dev.enlight.a.report.json")));

        await Publish(snapshot, [Target(Publisher_("dev.enlight.a", _ => throw new IOException()))]);
        using var cancel = new CancellationTokenSource();
        var cancelling = Publisher_("dev.enlight.a", job =>
        {
            cancel.Cancel();
            return new(job.Snapshot.Files, "player.html");
        });
        await Assert.That(async () => await Publish(snapshot, [Target(cancelling)], cancel.Token))
            .Throws<OperationCanceledException>();
        await Publish(snapshot, [Target(Publisher_("dev.enlight.a"), most: 100)]);

        await Assert.That(Digest(Out("dev.enlight.a.zip"))).IsEqualTo(zip);
        await Assert.That(Digest(Out("dev.enlight.a.report.json"))).IsEqualTo(report);
        await Assert.That(Directory.GetDirectories(Output)).IsEmpty();

        // A later good build clears the record of the failure.
        await Publish(snapshot, [Target(Publisher_("dev.enlight.a"))]);
        await Assert.That(File.Exists(Out("dev.enlight.a.failed.json"))).IsFalse();
    }

    [Test]
    public async Task Warnings_need_acknowledgement_and_a_lost_requirement_blocks_only_its_target()
    {
        var snapshot = await Take();
        var passOnly = Publisher_("dev.enlight.pass", can: new(true, true, false, true, false));
        var noSuccess = Publisher_("dev.enlight.plain", can: new(true, false, false, true, false));
        var reports = await Publish(snapshot, [Target(passOnly), Target(noSuccess), Target(Publisher_("dev.enlight.all"))]);

        await Assert.That(reports[0].Comparison.Score).IsEqualTo(Handling.NotReported);
        await Assert.That(reports[0].Comparison.Success).IsEqualTo(Handling.Reported);
        await Assert.That(reports[0].Findings.Select(f => f.Code)).Contains("unacknowledged").And.Contains("no-score");
        await Assert.That(reports[0].Package).IsNull();
        await Assert.That(reports[1].Findings.Select(f => f.Code)).Contains("no-success");
        await Assert.That(reports[1].Package).IsNull();
        await Assert.That(reports[2].Findings).IsEmpty();
        await Assert.That(reports[2].Package).IsNotNull();

        var accepted = await Publish(snapshot, [Target(passOnly), Target(noSuccess)], default, "no-score");
        await Assert.That(accepted[0].Package).IsNotNull();
        await Assert.That(accepted[1].Package).IsNull();
    }

    [Test]
    public async Task Paths_missing_files_size_and_manifest_are_checked_before_writing()
    {
        var snapshot = await Take();
        async Task<Finding[]> Refused(Func<IReadOnlyList<SnapshotFile>, Package> build, PublisherLimits? limits = null)
        {
            var report = (await Publish(snapshot,
                [Target(Publisher_("dev.enlight.a", job => build(job.Snapshot.Files), limits: limits))])).Single();
            await Assert.That(report.Package).IsNull();
            await Assert.That(File.Exists(Out("dev.enlight.a.zip"))).IsFalse();
            return report.Findings;
        }

        foreach (var path in new[] { "../up.txt", "/root.txt", "a\\b.txt", "c:/d.txt", "a//b.txt", "end.", "PLAYER.html" })
        {
            var found = await Refused(files => new([.. files, Text(path, "x")], "player.html"));
            await Assert.That(found.Single().Code).IsEqualTo("path");
        }
        var launch = await Refused(files => new(files, "index.html"));
        await Assert.That(launch.Select(f => f.Code)).Contains("launch");
        var lacking = await Refused(files => new([.. files.Where(f => f.Path != "dist/session.js")], "player.html"));
        await Assert.That(lacking.First().Message).Contains("./session.js");
        var large = await Refused(files => new(files, "player.html"), new(PackageBytes: 100));
        await Assert.That(large.Single().Code).IsEqualTo("too-large");
        await Assert.That(large.Single().Message).Contains("Largest:");

        // A manifest against its schema: right, a wrong namespace, a missing element, nested and no schema at all.
        var schema = """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="urn:test" elementFormDefault="qualified">
              <xs:element name="manifest">
                <xs:complexType>
                  <xs:sequence><xs:element name="launch" type="xs:string"/></xs:sequence>
                </xs:complexType>
              </xs:element>
            </xs:schema>
            """u8.ToArray();
        const string Good = """<manifest xmlns="urn:test"><launch>player.html</launch></manifest>""";
        Package With(IReadOnlyList<SnapshotFile> files, string xml, string at = "imsmanifest.xml") =>
            new([.. files, Text(at, xml)], "player.html") { ManifestPath = at, Schemas = [schema] };

        foreach (var wrong in new[]
        {
            Good.Replace("urn:test", "urn:other"), """<manifest xmlns="urn:test"/>""", "<manifest",
            """<!DOCTYPE manifest SYSTEM "http://example.invalid/x.dtd">""" + Good,
        })
        {
            var found = await Refused(files => With(files, wrong));
            await Assert.That(found.Any(f => f.Code == "schema" && f.Severity == FindingSeverity.Error)).IsTrue();
        }
        var nested = await Refused(files => With(files, Good, "sub/imsmanifest.xml"));
        await Assert.That(nested.Single().Code).IsEqualTo("manifest");

        var right = (await Publish(snapshot,
            [Target(Publisher_("dev.enlight.a", job => With(job.Snapshot.Files, Good)))])).Single();
        await Assert.That(right.Findings).IsEmpty();
        await Assert.That(right.Package).IsNotNull();
    }
}
