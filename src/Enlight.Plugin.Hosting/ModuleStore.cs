using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace Enlight.Plugin.Hosting;

/// <summary>
/// The packages installed on this device, one file for each. Several versions live side by side, so that
/// each course keeps the one it locked. Installing and removing fetch and run nothing.
/// </summary>
public sealed class ModuleStore(string folder)
{
    public string Folder { get; } = Path.GetFullPath(folder);

    public (PluginPackage[] Packages, RejectedPackage[] Rejected) Discover(SigningPolicy policy) =>
        PluginPackages.Discover(Folder, policy);

    /// <summary>Copies a package that this device takes. The store has it completely or not at all.</summary>
    /// <exception cref="InvalidDataException">It is refused, or this version is installed with other content.</exception>
    public PluginPackage Install(string file, SigningPolicy policy, Func<string, bool>? reserved = null)
    {
        Directory.CreateDirectory(Folder);
        var temporary = Path.Combine(Folder, $"{Guid.NewGuid():N}.tmp");
        try
        {
            File.Copy(file, temporary);
            // What is verified is the copy, which nobody else writes.
            var (package, refusal) = PluginPackages.Verify(temporary, policy);
            if (package is null)
            {
                throw new InvalidDataException(refusal!.Detail);
            }

            if (reserved?.Invoke(package.Manifest.Id) == true)
                throw new InvalidDataException("This module ID belongs to a built-in module.");

            var same = Discover(policy).Packages.FirstOrDefault(p =>
                p.Manifest.Id == package.Manifest.Id && p.Manifest.Version == package.Manifest.Version);
            if (same is not null)
            {
                return same.Digest == package.Digest
                    ? same
                    : throw new InvalidDataException("This version is installed with other content. Uninstall it first.");
            }

            var target = Path.Combine(Folder,
                $"{package.Manifest.Id}-{package.Manifest.Version}-{package.Digest[..12]}{PluginPackages.Extension}");
            File.Move(temporary, target, overwrite: true);
            return package with { Path = target };
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    public void Uninstall(PluginPackage package)
    {
        if (Path.GetDirectoryName(Path.GetFullPath(package.Path)) != Folder)
        {
            throw new InvalidOperationException("The package is not in this store.");
        }

        File.Delete(package.Path);
    }

    /// <summary>
    /// Makes a package of a module folder: its manifest and its <c>editor</c>, <c>player</c> and
    /// <c>assets</c> folders. The same files give the same bytes, signature aside.
    /// </summary>
    /// <param name="sign">Signs the checksum list, or null for a development package.</param>
    public static void Pack(string source, string destination, Func<byte[], byte[]>? sign = null)
    {
        var manifest = File.ReadAllBytes(Path.Combine(source, PluginPackages.Manifest));
        ManifestRules.Parse(manifest);
        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal) { [PluginPackages.Manifest] = manifest };
        foreach (var part in new[] { "assets", "editor", "player" })
        {
            var folder = Path.Combine(source, part);
            if (!Directory.Exists(folder))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                files[Path.GetRelativePath(source, file).Replace('\\', '/')] = File.ReadAllBytes(file);
            }
        }

        var listing = JsonSerializer.SerializeToUtf8Bytes(
            new PackageChecksums([.. files.Select(f => new PackageFile(
                f.Key, f.Value.Length, Convert.ToHexStringLower(SHA256.HashData(f.Value))))]),
            PackageJson.Default.PackageChecksums);
        files[PluginPackages.Checksums] = listing;
        if (sign is not null)
        {
            files[PluginPackages.Signature] = sign(listing);
        }

        using var zip = ZipFile.Open(destination, ZipArchiveMode.Create);
        foreach (var (name, content) in files)
        {
            var entry = zip.CreateEntry(name);
            entry.LastWriteTime = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
            using var target = entry.Open();
            target.Write(content);
        }
    }
}
