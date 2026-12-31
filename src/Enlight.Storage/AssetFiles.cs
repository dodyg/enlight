using System.Security.Cryptography;
using System.Text.Json;
using Enlight.Contracts;

namespace Enlight.Storage;

public sealed partial class Project
{
    private readonly string root;
    private Asset[] catalog = [];
    private Asset? pending;
    internal Action<string>? Reached { get; set; }
    private string Originals => Path.Combine(root, "assets", "originals");

    private static string Relative(string hash, string type)
    {
        if (hash.Length != 64 || hash.Any(c => !char.IsAsciiHexDigitLower(c)))
            throw new InvalidDataException("Invalid asset digest.");
        var extension = type switch
        {
            "image/png" => "png", "image/jpeg" => "jpg", "image/webp" => "webp",
            "video/mp4" => "mp4", "audio/mpeg" => "mp3", "audio/wav" => "wav",
            "text/vtt" => "vtt",
            _ when ResourceFiles.Extension(type) is { } document => document,
            _ => throw new InvalidDataException("Unsupported media type.")
        };
        return $"assets/originals/{hash}.{extension}";
    }

    private string Original(Asset asset) => Original(root, asset);

    private static string Original(string root, Asset asset)
    {
        if (asset.RelativePath != Relative(asset.Sha256, asset.MediaType))
            throw new InvalidDataException("Invalid original path.");
        RejectLink(Path.Combine(root, "assets"));
        RejectLink(Path.Combine(root, "assets", "originals"));
        var file = Path.Combine(root, asset.RelativePath);
        if (File.Exists(file)) RejectLink(file);
        return file;
    }

    private static void RejectLink(string path)
    {
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("Linked asset paths are not supported.");
    }

    private void Verify(Asset asset)
    {
        using var file = File.OpenRead(Original(asset));
        if (Convert.ToHexStringLower(SHA256.HashData(file)) != asset.Sha256)
            throw new InvalidDataException("Original does not match its digest.");
    }

    private void VerifyChanges(CourseContent next)
    {
        foreach (var asset in next.Assets.Except(catalog)) Verify(asset);
    }

    private HashSet<Asset> Retained()
    {
        // History can restore a replaced or removed asset. Never collect those originals.
        var retained = new HashSet<Asset>(catalog);
        retained.UnionWith(ManualSave.Assets);
        retained.UnionWith(Decode((byte[])Value("SELECT content FROM checkpoint WHERE kind='baseline'")).Assets);
        foreach (var entry in Entries())
        {
            var batch = JsonSerializer.Deserialize(entry, EditJson.Default.EditBatch)!;
            foreach (var put in batch.Changes.OfType<PutAsset>()) retained.Add(put.Asset);
        }
        return retained;
    }

    private void PrepareAssets(CourseContent current)
    {
        catalog = current.Assets;
        var retained = Retained();
        foreach (var asset in retained) Verify(asset);
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS asset_intent(
                singleton INTEGER PRIMARY KEY CHECK(singleton=1),
                token TEXT NOT NULL, digest TEXT NOT NULL, media TEXT NOT NULL
            ) STRICT;
            CREATE TABLE IF NOT EXISTS module_pin(
                id TEXT PRIMARY KEY, version TEXT NOT NULL, digest TEXT NOT NULL, enabled INTEGER NOT NULL
            ) STRICT;
            CREATE TABLE IF NOT EXISTS setting(name TEXT PRIMARY KEY, value BLOB NOT NULL) STRICT;
            """;
        command.ExecuteNonQuery();
        RecoverImport(retained);
    }

    private void RecoverImport(IEnumerable<Asset> retained)
    {
        using var command = db.CreateCommand();
        command.CommandText = "SELECT token,digest,media FROM asset_intent";
        using var row = command.ExecuteReader();
        if (!row.Read()) return;
        var token = Guid.ParseExact(row.GetString(0), "N");
        var hash = row.GetString(1);
        var media = row.GetString(2);
        row.Close();
        var item = new Asset(token, Relative(hash, media), hash, media);
        var path = Original(item);
        var staged = Path.Combine(Originals, $"{token:N}.pending");
        if (File.Exists(staged)) { RejectLink(staged); File.Delete(staged); }
        if (File.Exists(path) && !retained.Any(a => a.RelativePath == item.RelativePath))
        {
            Verify(item);
            File.Delete(path);
        }
        command.CommandText = "DELETE FROM asset_intent";
        command.ExecuteNonQuery();
    }

    internal Asset ImportOriginal(Stream source, string media, Guid? replace = null)
    {
        if (!source.CanSeek) throw new ArgumentException("A seekable input is required.");
        if (replace.HasValue && !catalog.Any(a => a.Id == replace.Value))
            throw new ArgumentException("Asset to replace is missing.");
        source.Position = 0;
        var hash = Convert.ToHexStringLower(SHA256.HashData(source));
        if (catalog.FirstOrDefault(a => a.Sha256 == hash) is { } duplicate)
        {
            Verify(duplicate);
            if (replace.HasValue && replace.Value != duplicate.Id)
                throw new InvalidOperationException("Relink to the existing asset before removing the other one.");
            return duplicate;
        }

        var item = new Asset(replace ?? Guid.NewGuid(), Relative(hash, media), hash, media);
        var path = Original(item);
        var token = Guid.NewGuid();
        var staged = Path.Combine(Originals, $"{token:N}.pending");
        var header = Session.Snapshot().Header;
        try
        {
            if (!File.Exists(path))
            {
                using (var tx = db.BeginTransaction())
                {
                    Write(tx, "INSERT INTO asset_intent VALUES(1,$token,$hash,$type)",
                        ("$token", token.ToString("N")), ("$hash", hash), ("$type", media));
                    tx.Commit();
                }
                pending = item;
                source.Position = 0;
                using (var output = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    source.CopyTo(output);
                    output.Flush(true);
                }
                Reached?.Invoke("before-promote");
                File.Move(staged, path);
                Reached?.Invoke("after-promote");
            }
            var result = Session.Execute(new(header.Id, header.Revision, [new PutAsset(item)]));
            if (result != Rejection.None) throw new InvalidDataException($"Import rejected: {result}");
            return item;
        }
        finally
        {
            if (pending != null)
            {
                pending = null;
                RecoverImport(catalog);
            }
        }
    }
}
