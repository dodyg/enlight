using System.Security.Cryptography;
using System.Text.Json;
using Enlight.Contracts;

namespace Enlight.Plugin.Abstractions;

// The Publisher SDK (P10). A publisher receives a frozen, learner-visible snapshot and its own preset, and returns
// the files of its package. It gets no project, no authoring course and no path, and it writes nothing: the host
// checks the files and writes the ZIP.

/// <summary>One file of the snapshot. It can be read and not changed.</summary>
public sealed class SnapshotFile(string path, byte[] content)
{
    private readonly byte[] content = [.. content];

    /// <summary>Relative, with forward slashes, as it is to stand beside the player.</summary>
    public string Path { get; } = path;

    public string Sha256 { get; } = Convert.ToHexStringLower(SHA256.HashData(content));

    public long Length => content.Length;

    public Stream Open() => new MemoryStream(content, writable: false);
}

/// <summary>
/// What one revision of a course looks like to a learner: the course, its theme, the files it uses and the
/// player. Every publisher of a batch gets the same one.
/// </summary>
public sealed class PublicationSnapshot(
    Guid courseId, long revision, string sourceSha256, IReadOnlyList<SnapshotFile> files)
{
    /// <summary>The learner course, and the player theme, among <see cref="Files"/>.</summary>
    public const string CoursePath = "course.json", ThemePath = "theme.json";

    public Guid CourseId { get; } = courseId;
    public long Revision { get; } = revision;

    /// <summary>Identifies the authoring source this was taken from, without holding any of it.</summary>
    public string SourceSha256 { get; } = sourceSha256;

    public IReadOnlyList<SnapshotFile> Files { get; } = [.. files];

    /// <summary>A new copy each time, so that one publisher cannot change what another reads.</summary>
    public LearnerCourse Course()
    {
        using var stream = Files.Single(f => f.Path == CoursePath).Open();
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return LearnerJson.Read(bytes.ToArray(), LearnerJson.Default.LearnerCourse);
    }

    /// <summary>The language the course is written in, or "und" (undetermined) when its author has not said.</summary>
    public string Language()
    {
        if (Files.FirstOrDefault(f => f.Path == ThemePath) is not { } theme) return "und";
        using var stream = theme.Open();
        using var json = JsonDocument.Parse(stream);
        return json.RootElement.TryGetProperty("language", out var language) ? language.GetString()! : "und";
    }
}

/// <summary>What the target can represent. The author is shown this before publishing (P11).</summary>
public sealed record PublisherCapabilities(
    bool Completion, bool Success, bool Score, bool Resume, bool QuestionReports);

/// <summary>Null where the target sets no limit.</summary>
public sealed record PublisherLimits(int? SuspendCharacters = null, long? PackageBytes = null);

/// <param name="Options">This publisher's own preset, and no other.</param>
public sealed record PublishJob(PublicationSnapshot Snapshot, byte[] Options);

/// <param name="Files">Everything in the package, each at its path from the root of the ZIP.</param>
/// <param name="LaunchPath">The page that is opened. The course's assets stand beside it under their own paths.</param>
public sealed record Package(IReadOnlyList<SnapshotFile> Files, string LaunchPath)
{
    /// <summary>An XML manifest at the root, when the target wants one.</summary>
    public string? ManifestPath { get; init; }

    /// <summary>The XML schemas the manifest has to satisfy. Nothing is fetched to resolve them.</summary>
    public IReadOnlyList<byte[]> Schemas { get; init; } = [];
}
