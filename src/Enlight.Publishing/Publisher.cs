using System.Security.Cryptography;
using System.Text.Json;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;

namespace Enlight.Publishing;

/// <param name="Version">The version of the publisher's module.</param>
/// <param name="FileName">The ZIP to make or replace, such as <c>induction-scorm12.zip</c>.</param>
/// <param name="MaxBytes">The most the LMS takes. Null is unknown, which is not checked.</param>
public sealed record PublishTarget(
    PublisherContribution Publisher, string Version, PublishPreset Preset, string FileName, long? MaxBytes = null)
{
    /// <summary>What is known against this target before its build, such as a tracking risk.</summary>
    public IReadOnlyList<Finding> Findings { get; init; } = [];

    /// <summary>Against the deployed release, and what to try after uploading. Both go into the report.</summary>
    public Change[] Changes { get; init; } = [];
    public string[] Checklist { get; init; } = [];
}

/// <param name="Snapshot">With <paramref name="Findings"/>, what <see cref="Publishing.Snapshot"/> gave.</param>
/// <param name="Acknowledged">The codes of the warnings the author has accepted (A08).</param>
public sealed record PublishBatch(
    PublicationSnapshot Snapshot, Finding[] Findings, ModulePin[] Modules, IReadOnlyList<PublishTarget> Targets,
    string OutputFolder, IReadOnlySet<string> Acknowledged);

/// <summary>
/// Builds each target of a batch on its own from one snapshot. A target is written in a staging folder and
/// replaces its earlier package only when it is complete, so a failure or a cancellation leaves that one.
/// </summary>
public static class Publisher
{
    public static async Task<PublishReport[]> PublishAsync(
        PublishBatch batch, TimeProvider time, CancellationToken cancellation = default)
    {
        var reports = new List<PublishReport>();
        foreach (var target in batch.Targets)
        {
            cancellation.ThrowIfCancellationRequested();
            var shared = batch.Targets.Count(t =>
                string.Equals(t.FileName, target.FileName, StringComparison.OrdinalIgnoreCase)) > 1;
            reports.Add(await BuildAsync(batch, target, shared, time, cancellation).ConfigureAwait(false));
        }
        return [.. reports];
    }

    private static async Task<PublishReport> BuildAsync(
        PublishBatch batch, PublishTarget target, bool sharedName, TimeProvider time, CancellationToken cancellation)
    {
        var (snapshot, publisher) = (batch.Snapshot, target.Publisher);
        var course = snapshot.Course();
        var comparison = Comparison.Of(course, publisher.Capabilities);
        var findings = new List<Finding>(batch.Findings);
        findings.AddRange(target.Findings);
        findings.AddRange(comparison.Findings());
        var limit = Math.Min(target.MaxBytes ?? long.MaxValue, publisher.Limits.PackageBytes ?? long.MaxValue);
        PublishReport Report(PackageFile? package) => new(snapshot.CourseId, snapshot.Revision, snapshot.SourceSha256,
            publisher.Id, target.Version, publisher.TargetSpecification, target.Preset.PresetId,
            target.Preset.SchemaVersion, batch.Modules, comparison, [.. findings], package, time.GetUtcNow())
        {
            // Null says that no limit is known, so none was checked.
            SizeLimitBytes = limit == long.MaxValue ? null : limit, Changes = target.Changes,
            StagingChecklist = target.Checklist,
        };
        void Refuse(string code, string message, string repair, Guid? node = null) =>
            findings.Add(new(FindingSeverity.Error, code, node, message, repair));
        bool Blocked() => findings.Any(f => f.Severity == FindingSeverity.Error);

        var name = target.FileName;
        var named = name == Path.GetFileName(name) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
            && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
        if (!named) Refuse("file-name", "A package needs a file name ending in .zip.", "Rename the output.");
        if (sharedName) Refuse("file-name", "Two targets write the same file.", "Give each its own name.");
        if (target.Preset.PublisherId != publisher.Id || target.Preset.SchemaVersion != publisher.PresetSchemaVersion)
            Refuse("preset", "The preset is not one of this publisher.", "Choose or save a preset for it.");

        var output = Path.GetFullPath(batch.OutputFolder);
        string? staging = null;
        try
        {
            if (!Blocked()) findings.AddRange(publisher.Validate(snapshot, [.. target.Preset.Options]));
            // A warning is read before anything is built.
            foreach (var warning in findings.Where(f => f.Severity == FindingSeverity.Warning).ToArray())
                if (!batch.Acknowledged.Contains(warning.Code))
                    Refuse("unacknowledged", $"Not accepted yet: {warning.Message}", "Accept the warning to publish.");
            if (Blocked()) return Failed();

            var package = await publisher.Build(new(snapshot, [.. target.Preset.Options]), cancellation)
                .ConfigureAwait(false);
            cancellation.ThrowIfCancellationRequested();
            findings.AddRange(PackageRules.Check(package, snapshot));
            if (Blocked()) return Failed();

            staging = Directory.CreateDirectory(Path.Combine(output, $".staging-{Guid.NewGuid():N}")).FullName;
            var zip = Path.Combine(staging, name);
            PackageZip.Write(zip, package.Files, cancellation);
            if (!PackageZip.Holds(zip, package.Files))
            {
                Refuse("package-read", "The written package does not read back.", "Publish again.");
                return Failed();
            }

            var size = new FileInfo(zip).Length;
            if (size > limit)
            {
                TooLarge(size);
                return Failed();
            }

            string digest;
            using (var written = File.OpenRead(zip)) digest = Convert.ToHexStringLower(SHA256.HashData(written));
            var report = Report(new(name, size, digest));
            var record = Path.Combine(staging, "report.json");
            File.WriteAllBytes(record, JsonSerializer.SerializeToUtf8Bytes(report, ReportJson.Default.PublishReport));
            cancellation.ThrowIfCancellationRequested();
            File.Move(zip, Path.Combine(output, name), overwrite: true);
            File.Move(record, Path.Combine(output, Path.ChangeExtension(name, ".report.json")), overwrite: true);
            File.Delete(Path.Combine(output, Path.ChangeExtension(name, ".failed.json")));
            return report;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            Refuse("publisher-failed", $"The build failed ({error.GetType().Name}).",
                "Try again, or publish without this target.");
            return Failed();
        }
        finally
        {
            if (staging is not null && Directory.Exists(staging)) Directory.Delete(staging, true);
        }

        // Beside the earlier package and its report, which stay as they were.
        PublishReport Failed()
        {
            var report = Report(null);
            if (!named || sharedName) return report;
            try
            {
                Directory.CreateDirectory(output);
                File.WriteAllBytes(Path.Combine(output, Path.ChangeExtension(name, ".failed.json")),
                    JsonSerializer.SerializeToUtf8Bytes(report, ReportJson.Default.PublishReport));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Refuse("report", "The report could not be written.", "Choose a folder that can be written to.");
                return Report(null);
            }
            return report;
        }

        // Naming what takes the room, by the lesson part that shows it.
        void TooLarge(long size)
        {
            var largest = snapshot.Files.OrderByDescending(f => f.Length).Take(3).Select(file =>
            {
                var asset = course.Assets.FirstOrDefault(a => a.Path == file.Path);
                var node = asset is null ? null : course.Nodes.FirstOrDefault(n => n.AssetIds.Contains(asset.Id));
                return (Text: $"{(node is null ? file.Path : $"“{node.Title}”")} {file.Length:N0} bytes", node?.Id);
            }).ToArray();
            Refuse("too-large",
                $"The package is {size:N0} bytes and the limit is {limit:N0}. Largest: "
                    + string.Join(", ", largest.Select(l => l.Text)) + ".",
                "Make the files smaller, or choose a target that takes more.",
                largest.Select(l => l.Id).FirstOrDefault(id => id is not null));
        }
    }
}
