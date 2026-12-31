using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Enlight.Storage;

internal sealed record InventoryEntry(string Path, long Size, string Sha256);
internal sealed record Inventory(InventoryEntry[] Files);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(Inventory))]
internal sealed partial class ArchiveJson : JsonSerializerContext;

public sealed partial class Project
{
    private const long MaximumExpandedBytes = 4L << 30;
    private const int MaximumEntries = 100_000;

    [GeneratedRegex(@"\A(?:manifest\.json|modules\.lock\.json|inventory\.json|project\.sqlite|assets/originals/[a-f0-9]{64}\.(?:png|jpg|webp|mp3|mp4|wav|vtt|txt|pdf|docx|xlsx|pptx))\z")]
    private static partial Regex Allowed();
    private static Inventory Check(ZipArchive zip)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long expanded = 0;
        foreach (var entry in zip.Entries)
        {
            if (entry.Length > MaximumExpandedBytes - expanded) throw new InvalidDataException("Archive too large.");
            expanded += entry.Length;
            var mode = (entry.ExternalAttributes >> 16) & 0xF000;
            var link = mode == 0xA000 || (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0;
            if (link || !Allowed().IsMatch(entry.FullName) || !seen.Add(entry.FullName)
                || expanded > MaximumExpandedBytes || seen.Count > MaximumEntries)
            {
                throw new InvalidDataException("The archive has an entry that a project cannot contain.");
            }
        }

        var listing = zip.GetEntry("inventory.json") ?? throw new InvalidDataException("No inventory.");
        if (listing.Length > 16 << 20) throw new InvalidDataException("Inventory too large.");
        Inventory inventory;
        using (var bytes = new MemoryStream())
        {
            Copy(listing, bytes, listing.Length);
            inventory = JsonSerializer.Deserialize(bytes.ToArray(), ArchiveJson.Default.Inventory) ?? throw new InvalidDataException("Empty inventory.");
        }

        var listed = inventory.Files.Select(file => file.Path).Append("inventory.json").ToHashSet(StringComparer.Ordinal);
        if (listed.Count != inventory.Files.Length + 1 || !listed.SetEquals(zip.Entries.Select(entry => entry.FullName))
            || !seen.Contains("modules.lock.json") || !seen.Contains("manifest.json") || !seen.Contains("project.sqlite"))
        {
            throw new InvalidDataException("The inventory and the archive differ.");
        }

        foreach (var file in inventory.Files)
        {
            using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
            var entry = zip.GetEntry(file.Path)!;
            if (entry.Length != file.Size || Copy(entry, Stream.Null, file.Size, hash) != file.Size
                || Convert.ToHexStringLower(hash.GetHashAndReset()) != file.Sha256)
            {
                throw new InvalidDataException("An archived file does not match the inventory.");
            }
        }

        return inventory;
    }

    /// <summary>Stops as soon as an entry yields more than it declares.</summary>
    private static long Copy(
        ZipArchiveEntry entry, Stream target, long limit, System.Security.Cryptography.IncrementalHash? hash = null)
    {
        using var source = entry.Open();
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = source.Read(buffer)) > 0)
        {
            total += read;
            if (total > limit)
            {
                throw new InvalidDataException("An archived file is larger than it declares.");
            }

            hash?.AppendData(buffer, 0, read);
            target.Write(buffer, 0, read);
        }

        return total;
    }
}
