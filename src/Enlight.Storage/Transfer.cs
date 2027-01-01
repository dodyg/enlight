using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Enlight.Contracts;
using Microsoft.Data.Sqlite;

namespace Enlight.Storage;

public sealed partial class Project
{
    public ModulePin[] Pins
    {
        get
        {
            using var command = db.CreateCommand();
            command.CommandText = "SELECT id,version,digest,enabled FROM module_pin ORDER BY id";
            using var rows = command.ExecuteReader();
            var pins = new List<ModulePin>();
            while (rows.Read()) pins.Add(new(rows.GetString(0), rows.GetString(1), rows.GetString(2), rows.GetBoolean(3)));
            return pins.ToArray();
        }
    }

    public void SetPins(IEnumerable<ModulePin> pins)
    {
        var values = pins.ToArray();
        using var tx = db.BeginTransaction();
        Write(tx, "DELETE FROM module_pin");
        foreach (var pin in values)
        {
            if (string.IsNullOrWhiteSpace(pin.ModuleId) || !PinVersion().IsMatch(pin.Version) ||
                pin.Sha256.Length != 64 || !pin.Sha256.All(char.IsAsciiHexDigitLower))
                throw new InvalidDataException("Invalid module resolution.");
            Write(tx, "INSERT INTO module_pin VALUES($id,$version,$hash,$enabled)",
                ("$id", pin.ModuleId), ("$version", pin.Version), ("$hash", pin.Sha256), ("$enabled", pin.Enabled));
        }
        tx.Commit();
    }

    // Modules use semantic versions, prereleases included.
    [System.Text.RegularExpressions.GeneratedRegex(@"\A[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?(\+[0-9A-Za-z.-]+)?\z")]
    private static partial System.Text.RegularExpressions.Regex PinVersion();

    public CourseTheme Theme
    {
        get
        {
            using var command = db.CreateCommand();
            command.CommandText = "SELECT value FROM setting WHERE name='theme'";
            return command.ExecuteScalar() is byte[] value ? DecodeTheme(value) : new();
        }
    }

    public void SetTheme(CourseTheme theme)
    {
        using var tx = db.BeginTransaction();
        Write(tx, "INSERT OR REPLACE INTO setting VALUES('theme',$value)",
            ("$value", JsonSerializer.SerializeToUtf8Bytes(theme, ProjectJson.Default.CourseTheme)));
        tx.Commit();
    }

    private static CourseTheme DecodeTheme(byte[] value) =>
        JsonSerializer.Deserialize(value, ProjectJson.Default.CourseTheme) ?? new();

    private static string Digest(string file)
    {
        using var input = File.OpenRead(file);
        return Convert.ToHexStringLower(SHA256.HashData(input));
    }

    private void SnapshotDatabase(string file)
    {
        using var backup = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString());
        backup.Open();
        db.BackupDatabase(backup);
    }

    public void Archive(string destination, CancellationToken stop = default)
    {
        stop.ThrowIfCancellationRequested();
        if (pending != null) throw new InvalidOperationException("Finish the current import first.");
        var staging = Directory.CreateTempSubdirectory("enlight-backup-").FullName;
        var temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            SnapshotDatabase(Path.Combine(staging, "project.sqlite"));
            File.Copy(Path.Combine(root, "manifest.json"), Path.Combine(staging, "manifest.json"));
            File.WriteAllBytes(Path.Combine(staging, "modules.lock.json"),
                JsonSerializer.SerializeToUtf8Bytes(Pins, ProjectJson.Default.ModulePinArray));
            var inventory = new List<InventoryEntry>();
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                void Add(string source, string name)
                {
                    stop.ThrowIfCancellationRequested();
                    var size = new FileInfo(source).Length;
                    inventory.Add(new(name, size, Digest(source)));
                    zip.CreateEntryFromFile(source, name, CompressionLevel.Fastest);
                }
                foreach (var name in new[] { "manifest.json", "project.sqlite", "modules.lock.json" })
                    Add(Path.Combine(staging, name), name);
                foreach (var item in Retained().DistinctBy(a => a.RelativePath))
                {
                    Verify(item);
                    Add(Original(item), item.RelativePath);
                }
                using var listing = zip.CreateEntry("inventory.json").Open();
                JsonSerializer.Serialize(listing, new Inventory(inventory.ToArray()), ArchiveJson.Default.Inventory);
            }
            using (var check = ZipFile.OpenRead(temp)) Check(check);
            stop.ThrowIfCancellationRequested();
            File.Move(temp, destination);
        }
        finally
        {
            File.Delete(temp);
            Directory.Delete(staging, true);
        }
    }

    private static void Install(string destination, Action<string> build, CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        var target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination));
        if (Directory.Exists(target) || File.Exists(target)) throw new IOException("Choose a fresh destination.");
        var staging = target + "." + Guid.NewGuid().ToString("N") + ".staging";
        try
        {
            build(staging);
            stop.ThrowIfCancellationRequested();
            using (var verified = Open(staging))
                if ((string)verified.Value("PRAGMA integrity_check") != "ok")
                    throw new InvalidDataException("Database integrity check failed.");
            stop.ThrowIfCancellationRequested();
            Directory.Move(staging, target);
        }
        finally { if (Directory.Exists(staging)) Directory.Delete(staging, true); }
    }

    internal Project Fork(string destination, CourseContent copy)
    {
        Install(destination, stage => CreateCopy(stage, copy, root, Pins, Theme).Dispose(), default);
        return Open(destination);
    }

    public static void Restore(string archive, string destination, CancellationToken stop = default) =>
        RestoreCopy(archive, destination, null, stop);

    // Migration runs only in a private copy. Failure leaves the live project and backup intact.
    public void MigrateCopy(string backup, string destination, Action<Project> migrate, CancellationToken stop = default)
    {
        ArgumentNullException.ThrowIfNull(migrate);
        Archive(backup, stop);
        RestoreCopy(backup, destination, migrate, stop);
    }

    private static void RestoreCopy(string archive, string destination, Action<Project>? migrate, CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        using var zip = ZipFile.OpenRead(archive);
        var inventory = Check(zip);
        Install(destination, stage =>
        {
            Directory.CreateDirectory(Path.Combine(stage, "assets", "originals"));
            foreach (var file in inventory.Files)
            {
                stop.ThrowIfCancellationRequested();
                var path = Path.Combine(stage, file.Path);
                using (var output = new FileStream(path, FileMode.CreateNew))
                {
                    Copy(zip.GetEntry(file.Path)!, output, file.Size);
                    output.Flush(true);
                }
                if (Digest(path) != file.Sha256) throw new InvalidDataException("Damaged archive entry.");
            }
            var lockfile = Path.Combine(stage, "modules.lock.json");
            var expected = JsonSerializer.Deserialize(File.ReadAllBytes(lockfile), ProjectJson.Default.ModulePinArray)
                ?? throw new InvalidDataException("Missing module lock.");
            using var project = Open(stage);
            if (!project.Pins.SequenceEqual(expected)) throw new InvalidDataException("Module lock mismatch.");
            var originals = project.Retained().Select(a => a.RelativePath).ToHashSet(StringComparer.Ordinal);
            if (!originals.SetEquals(inventory.Files.Select(f => f.Path).Where(p => p.StartsWith("assets/", StringComparison.Ordinal))))
                throw new InvalidDataException("Archive contains unexpected assets.");
            File.Delete(lockfile);
            migrate?.Invoke(project);
        }, stop);
    }
}
