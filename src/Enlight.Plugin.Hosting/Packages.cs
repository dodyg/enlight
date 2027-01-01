using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Enlight.Plugin.Abstractions;

namespace Enlight.Plugin.Hosting;

/// <summary>A publisher key that this device accepts, as a PEM public key for ECDSA.</summary>
public sealed record TrustedPublisher(string Publisher, string PublicKey);

/// <summary>Which packages this installation takes.</summary>
public sealed record SigningPolicy(IReadOnlyList<TrustedPublisher> Keys, bool DeveloperMode, bool ReleaseBuild)
{
    public bool TakesUnsigned => DeveloperMode && !ReleaseBuild;
}

public sealed record PackageFile(string Path, long Size, string Sha256);

/// <summary>What <c>checksums.json</c> says: every other file of the package except the signature.</summary>
public sealed record PackageChecksums(PackageFile[] Files);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false,
    RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(PackageChecksums))]
public partial class PackageJson : JsonSerializerContext;

/// <summary>A verified package. Whoever reads its code later has to verify it again against the digest.</summary>
/// <param name="Digest">SHA-256 of its checksum list, which stands for all its content. Projects pin it.</param>
public sealed record PluginPackage(string Path, PluginManifest Manifest, string Digest, bool Signed);

/// <param name="ModuleId">Null when the manifest could not be read.</param>
/// <param name="Category"><c>invalid</c>, <c>checksum</c> or <c>signature</c>.</param>
public sealed record RejectedPackage(string Path, string? ModuleId, string Category, string Detail);

/// <summary>
/// Reads installable module archives on this device. Nothing of them is run or written out, and nothing
/// is fetched.
/// </summary>
public static class PluginPackages
{
    public const string Extension = ".enlplugin";
    public const string Manifest = "manifest.json";
    public const string Checksums = "checksums.json";
    public const string Signature = "signature.sig";

    private const long MostBytes = 64 << 20;
    private const int MostEntries = 1000;

    /// <summary>The packages of a folder that pass, and why the others do not.</summary>
    public static (PluginPackage[] Packages, RejectedPackage[] Rejected) Discover(string folder, SigningPolicy policy)
    {
        var packages = new List<PluginPackage>();
        var rejected = new List<RejectedPackage>();
        foreach (var path in Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "*" + Extension).Order(StringComparer.Ordinal)
            : Enumerable.Empty<string>())
        {
            var (package, refusal) = Verify(path, policy);
            if (package is null)
            {
                rejected.Add(refusal!);
            }
            else
            {
                packages.Add(package);
            }
        }

        return ([.. packages], [.. rejected]);
    }

    /// <summary>The verified package, or why it is refused.</summary>
    public static (PluginPackage? Package, RejectedPackage? Refusal) Verify(string path, SigningPolicy policy)
    {
        var (package, _, refusal) = Open(path, policy);
        return (package, refusal);
    }

    /// <summary>
    /// The text of one file of a package, for running it. The package is verified again from the same
    /// bytes that are returned, under the policy of now, and has to be what was locked.
    /// </summary>
    /// <exception cref="InvalidDataException">It is no longer taken, or its content changed.</exception>
    public static string ReadText(PluginPackage package, string file, SigningPolicy policy)
    {
        var (now, files, refusal) = Open(package.Path, policy);
        return now is null ? throw new InvalidDataException(refusal!.Detail)
            : now.Digest != package.Digest ? throw new InvalidDataException("The package changed since it was resolved.")
            : files!.TryGetValue(file, out var content) ? System.Text.Encoding.UTF8.GetString(content)
            : throw new InvalidDataException("The file is not in the package.");
    }

    private static (PluginPackage?, Dictionary<string, byte[]>?, RejectedPackage?) Open(string path, SigningPolicy policy)
    {
        string? id = null;
        (PluginPackage?, Dictionary<string, byte[]>?, RejectedPackage?) Refuse(string category, string detail) =>
            (null, null, new(path, id, category, detail));
        try
        {
            if (new FileInfo(path).Length > MostBytes)
            {
                return Refuse("invalid", "The package is too large.");
            }

            var files = Read(path);
            if (!files.Remove(Checksums, out var listing) || !files.ContainsKey(Manifest))
            {
                return Refuse("invalid", "The package has no manifest or checksum list.");
            }

            files.Remove(Signature, out var signature);
            var listed = JsonSerializer.Deserialize(listing, PackageJson.Default.PackageChecksums)?.Files;
            if (listed is null || listed.Any(f => f is null) || listed.Length != files.Count ||
                listed.DistinctBy(f => f.Path).Count() != listed.Length)
            {
                return Refuse("checksum", "The checksum list and the package differ.");
            }

            foreach (var file in listed)
            {
                if (!files.TryGetValue(file.Path, out var content) || content.Length != file.Size ||
                    Convert.ToHexStringLower(SHA256.HashData(content)) != file.Sha256)
                {
                    return Refuse("checksum", "A file does not match the checksum list.");
                }
            }

            var manifest = ManifestRules.Parse(files[Manifest]);
            id = manifest.Id;
            if (new[] { manifest.Entry.Editor, manifest.Entry.Player }.Any(e => e is not null && !files.ContainsKey(e)))
            {
                return Refuse("invalid", "An entry point is not in the package.");
            }

            // A key counts only for the publisher it was accepted for.
            var keys = policy.Keys.Where(k => k.Publisher == manifest.Publisher).ToArray();
            var signed = signature is not null && keys.Any(k => Signs(k.PublicKey, listing, signature));
            if (!signed && signature is not null && keys.Length > 0)
            {
                return Refuse("signature", "The signature is not that of the publisher.");
            }

            if (!signed && !policy.TakesUnsigned)
            {
                return Refuse("signature", signature is null
                    ? "The package is not signed."
                    : "This device has no key of the publisher.");
            }

            return (new(path, manifest, Convert.ToHexStringLower(SHA256.HashData(listing)), signed), files, null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException
                                          or JsonException)
        {
            return Refuse("invalid", error is InvalidDataException ? error.Message : "The package cannot be read.");
        }
    }

    private static bool Signs(string publicKey, byte[] content, byte[] signature)
    {
        try
        {
            using var key = ECDsa.Create();
            key.ImportFromPem(publicKey);
            return key.VerifyData(content, signature, HashAlgorithmName.SHA256);
        }
        catch (Exception error) when (error is CryptographicException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Every entry in memory, after its name and size are checked.</summary>
    private static Dictionary<string, byte[]> Read(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        if (zip.Entries.Count > MostEntries)
        {
            throw new InvalidDataException("The package has too many files.");
        }

        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long expanded = 0;
        foreach (var entry in zip.Entries)
        {
            var link = ((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000 ||
                (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0;
            if (link || !ManifestRules.IsRelativePath(entry.FullName) || !names.Add(entry.FullName))
            {
                throw new InvalidDataException("The package has an entry that it cannot contain.");
            }

            if (entry.Length > MostBytes - expanded)
            {
                throw new InvalidDataException("The package is too large.");
            }

            expanded += entry.Length;
            // Never more than the entry declares, however much it would yield.
            var content = new byte[entry.Length];
            using var source = entry.Open();
            source.ReadExactly(content);
            if (source.ReadByte() >= 0)
            {
                throw new InvalidDataException("A file is larger than it declares.");
            }

            files.Add(entry.FullName, content);
        }

        return files;
    }
}
