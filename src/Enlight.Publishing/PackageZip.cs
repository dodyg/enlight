using System.IO.Compression;
using System.Security.Cryptography;
using Enlight.Plugin.Abstractions;

namespace Enlight.Publishing;

/// <summary>
/// Writes a ZIP that depends on its files alone: entries in ordinal order, one fixed time, no attributes and
/// one compression level. The same files and build give the same bytes (P07).
/// </summary>
public static class PackageZip
{
    private static readonly DateTimeOffset Fixed = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static void Write(string path, IReadOnlyList<SnapshotFile> files, CancellationToken cancellation = default)
    {
        using var target = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite);
        using var zip = new ZipArchive(target, ZipArchiveMode.Create);
        foreach (var file in files.OrderBy(f => f.Path, StringComparer.Ordinal))
        {
            cancellation.ThrowIfCancellationRequested();
            var entry = zip.CreateEntry(file.Path, CompressionLevel.Optimal);
            entry.LastWriteTime = Fixed;
            entry.ExternalAttributes = 0;
            using var source = file.Open();
            using var written = entry.Open();
            source.CopyTo(written);
        }
    }

    /// <summary>Reads a written package back. False unless it holds exactly these files.</summary>
    public static bool Holds(string path, IReadOnlyList<SnapshotFile> files)
    {
        var expected = files.ToDictionary(f => f.Path, f => f.Sha256, StringComparer.Ordinal);
        using var zip = ZipFile.OpenRead(path);
        if (zip.Entries.Count != expected.Count) return false;
        foreach (var entry in zip.Entries)
        {
            using var content = entry.Open();
            if (!expected.Remove(entry.FullName, out var digest)
                || Convert.ToHexStringLower(SHA256.HashData(content)) != digest) return false;
        }
        return true;
    }
}
