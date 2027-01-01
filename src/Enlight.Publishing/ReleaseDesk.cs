using System.Text.Json;
using System.Text.Json.Serialization;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;

namespace Enlight.Publishing;

/// <summary>One successful build, kept on this device (S08).</summary>
public sealed record Release(
    Guid Id, Guid CourseId, Guid PresetId, string Target, string PublisherId, string PublisherVersion, long Revision,
    string SourceSha256, string FileName, string PackageSha256, DateTimeOffset BuiltUtc, Tracking Tracking);

/// <summary>Which release the author says is deployed to a target, for one course and edition.</summary>
public sealed record Baseline(Guid CourseId, Guid PresetId, string PublisherId, Guid ReleaseId);

public sealed record History(TargetPreset[] Presets, Release[] Releases, Baseline[] Baselines);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true,
    RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true)]
[JsonSerializable(typeof(History))]
public partial class HistoryJson : JsonSerializerContext;

/// <param name="Findings">Everything the author should see before building this edition.</param>
/// <param name="Deployed">What the changes are counted from, or null when the author chose none.</param>
public sealed record EditionReview(
    Edition Edition, Comparison Comparison, Finding[] Findings, Change[] Changes, Release? Deployed);

/// <summary>One frozen revision, looked at for one target. Publishing builds exactly this.</summary>
public sealed record Review(
    TargetPreset Target, PublicationSnapshot? Snapshot, Finding[] Findings, ModulePin[] Modules,
    EditionReview[] Editions)
{
    /// <summary>The warnings the author has to accept, once for each kind.</summary>
    public string[] Warnings => [.. Editions.SelectMany(e => e.Findings)
        .Where(f => f.Severity == FindingSeverity.Warning).Select(f => f.Code).Distinct()];
}

/// <summary>
/// What an author publishes with: the target presets, the record of releases and the builds. It keeps them in
/// one file on this device.
/// </summary>
public sealed class ReleaseDesk(string folder, TimeProvider time, IReadOnlyList<Edition> editions)
{
    private string File_ => Path.Combine(folder, "publishing.json");

    public IReadOnlyList<Edition> Editions => editions;

    /// <summary>Throws InvalidDataException for a damaged file, which is never written over.</summary>
    public History Read()
    {
        if (!File.Exists(File_)) return new([], [], []);
        try
        {
            return JsonSerializer.Deserialize(File.ReadAllBytes(File_), HistoryJson.Default.History)
                ?? throw new InvalidDataException("The publishing record is empty.");
        }
        catch (JsonException error)
        {
            throw new InvalidDataException($"The publishing record {File_} is damaged.", error);
        }
    }

    private void Write(History history)
    {
        Directory.CreateDirectory(folder);
        var staged = File_ + ".tmp";
        File.WriteAllBytes(staged, JsonSerializer.SerializeToUtf8Bytes(history, HistoryJson.Default.History));
        File.Move(staged, File_, overwrite: true);
    }

    public TargetPreset[] Presets() => [.. Targets.Builtin, .. Read().Presets];

    public void SavePreset(TargetPreset preset)
    {
        if (Targets.Builtin.Any(b => b.Id == preset.Id))
            throw new InvalidOperationException("A built-in target cannot be changed.");
        if (string.IsNullOrWhiteSpace(preset.Name)) throw new InvalidDataException("A target needs a name.");
        if (preset.Editions.Length == 0) throw new InvalidDataException("A target takes at least one edition.");
        if (preset.MaxBytes <= 0) throw new InvalidDataException("A size limit is more than zero.");
        var history = Read();
        Write(history with { Presets = [.. history.Presets.Where(p => p.Id != preset.Id), preset] });
    }

    public void RemovePreset(Guid id)
    {
        var history = Read();
        Write(history with { Presets = [.. history.Presets.Where(p => p.Id != id)] });
    }

    public Release[] Releases(Guid courseId) =>
        [.. Read().Releases.Where(r => r.CourseId == courseId).OrderByDescending(r => r.BuiltUtc)];

    public Release? Deployed(Guid courseId, Guid presetId, string publisherId)
    {
        var history = Read();
        var chosen = history.Baselines.FirstOrDefault(
            b => b.CourseId == courseId && b.PresetId == presetId && b.PublisherId == publisherId);
        return chosen is null ? null : history.Releases.FirstOrDefault(r => r.Id == chosen.ReleaseId);
    }

    /// <summary>A build may never have been uploaded, so only the author says which one is deployed.</summary>
    public void SetDeployed(Guid releaseId)
    {
        var history = Read();
        var release = history.Releases.Single(r => r.Id == releaseId);
        var chosen = new Baseline(release.CourseId, release.PresetId, release.PublisherId, release.Id);
        Write(history with
        {
            Baselines = [.. history.Baselines.Where(b => (b.CourseId, b.PresetId, b.PublisherId)
                != (chosen.CourseId, chosen.PresetId, chosen.PublisherId)), chosen],
        });
    }

    public Review Prepare(
        Preparation taken, ModulePin[] modules, TargetPreset target, IReadOnlyCollection<string> publisherIds)
    {
        if (taken.Snapshot is not { } snapshot) return new(target, null, taken.Findings, modules, []);
        var course = snapshot.Course();
        var tracking = Tracking.Of(course, modules);
        var reviews = editions.Where(e => publisherIds.Contains(e.Publisher.Id)).Select(edition =>
        {
            var publisher = edition.Publisher;
            var comparison = Comparison.Of(course, publisher.Capabilities);
            var findings = new List<Finding>(taken.Findings);
            if (!target.Editions.Contains(publisher.Id))
                findings.Add(new(FindingSeverity.Error, "unsupported", null,
                    $"{target.Name} does not take {edition.Label}.", "Choose another edition or target."));
            findings.AddRange(comparison.Findings());
            if (!findings.Any(f => f.Severity == FindingSeverity.Error))
                findings.AddRange(publisher.Validate(snapshot, Options()));
            var deployed = Deployed(snapshot.CourseId, target.Id, publisher.Id);
            var changes = deployed is null ? [] : Changes.Between(deployed.Tracking, tracking);
            findings.AddRange(changes.Where(c => c.Tracking).Select(c => new Finding(FindingSeverity.Warning,
                "tracking-risk", c.Node, c.Message,
                "Follow the staging list, or publish as a new course for an independent release.")));
            return new EditionReview(edition, comparison, [.. findings], changes, deployed);
        });
        return new(target, snapshot, taken.Findings, modules, [.. reviews]);
    }

    private static byte[] Options() => "{}"u8.ToArray();

    /// <param name="name">What the files are called before the edition, such as the course name.</param>
    public async Task<PublishReport[]> PublishAsync(
        Review review, string output, string name, IReadOnlySet<string> accepted,
        CancellationToken cancellation = default)
    {
        if (review.Snapshot is not { } snapshot) throw new InvalidOperationException("The course has errors.");
        if (review.Editions.Any(item => !editions.Any(e => e.Publisher.Id == item.Edition.Publisher.Id
            && e.Version == item.Edition.Version)))
            throw new InvalidOperationException("A reviewed publisher is no longer available. Check the course again.");
        // Before anything is built, so that a damaged record cannot lose a release afterwards.
        Read();
        var graded = snapshot.Course().Assessment is not null;
        var targets = review.Editions.Select(e =>
        {
            var publisher = e.Edition.Publisher;
            return new PublishTarget(publisher, e.Edition.Version,
                new(publisher.Id, review.Target.Id, publisher.PresetSchemaVersion, Options()),
                $"{name}-{e.Edition.Suffix}.zip", review.Target.MaxBytes)
            {
                // What the review found beyond what a build finds for itself.
                Findings = [.. e.Findings.Where(f => f.Code is "unsupported" or "tracking-risk")],
                Changes = e.Changes,
                Checklist = Targets.Checklist(review.Target, graded, e.Changes.Any(c => c.Tracking)),
            };
        }).ToArray();
        var reports = await Publisher.PublishAsync(
            new(snapshot, review.Findings, review.Modules, targets, output, accepted), time, cancellation)
            .ConfigureAwait(false);

        var tracking = Tracking.Of(snapshot.Course(), review.Modules);
        var built = reports.Where(r => r.Package is not null).Select(r => new Release(
            Guid.NewGuid(), snapshot.CourseId, review.Target.Id, review.Target.Name, r.PublisherId,
            r.PublisherVersion, snapshot.Revision, snapshot.SourceSha256, r.Package!.Name, r.Package.Sha256,
            r.BuiltUtc, tracking)).ToArray();
        var history = Read();
        Write(history with { Releases = [.. history.Releases, .. built] });
        return reports;
    }
}
