using Enlight.Contracts;
using Microsoft.Data.Sqlite;

namespace Enlight.Storage;

/// <summary>
/// What a project holds, read without the writer lock or a journal replay. It serves a second window and
/// a project that cannot be opened for writing. Nothing in the source is changed by saving a copy.
/// </summary>
public sealed record ReadOnlyCourse(string Folder, CourseContent Committed, CourseContent ManualSave,
    DateTimeOffset Updated, ModulePin[] Pins, CourseTheme Theme);

public sealed partial class Project
{
    public static ReadOnlyCourse ReadOnly(string folder)
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(folder, "project.sqlite"), Mode = SqliteOpenMode.ReadOnly, Pooling = false
        }.ToString());
        db.Open();
        // One transaction, so a live writer cannot be seen half way between two revisions.
        using var tx = db.BeginTransaction(deferred: true);
        SqliteCommand Query(string sql)
        {
            var command = db.CreateCommand();
            command.Transaction = tx;
            command.CommandText = sql;
            return command;
        }

        CourseContent committed, manual;
        DateTimeOffset updated;
        using (var command = Query("""
            SELECT p.content,c.content,p.updated_utc FROM project p, checkpoint c WHERE c.kind='manual'
            """))
        using (var row = command.ExecuteReader())
        {
            if (!row.Read()) throw new InvalidDataException("Missing project data.");
            committed = Decode((byte[])row[0]);
            manual = Decode((byte[])row[1]);
            updated = DateTimeOffset.Parse(row.GetString(2), System.Globalization.CultureInfo.InvariantCulture);
        }

        var pins = new List<ModulePin>();
        using (var command = Query("SELECT id,version,digest,enabled FROM module_pin ORDER BY id"))
        using (var rows = command.ExecuteReader())
            while (rows.Read())
                pins.Add(new(rows.GetString(0), rows.GetString(1), rows.GetString(2), rows.GetBoolean(3)));
        // A project written before themes has no such table.
        var theme = new CourseTheme();
        using (var command = Query("SELECT 1 FROM sqlite_master WHERE type='table' AND name='setting'"))
            if (command.ExecuteScalar() is not null)
            {
                using var read = Query("SELECT value FROM setting WHERE name='theme'");
                if (read.ExecuteScalar() is byte[] value) theme = DecodeTheme(value);
            }
        return new(Path.GetFullPath(folder), committed, manual, updated, pins.ToArray(), theme);
    }

    /// <summary>Writes the committed course, with a fresh identity and no history, into a new folder.</summary>
    public static void SaveCopy(ReadOnlyCourse source, string destination)
    {
        // A newer format can be read, never rewritten: copying would drop what this build does not know.
        var manifest = System.Text.Json.JsonSerializer.Deserialize(
            File.ReadAllBytes(Path.Combine(source.Folder, "manifest.json")), ProjectJson.Default.ProjectManifest)
            ?? throw new InvalidDataException("Missing manifest.");
        manifest.RequireWritable(source.Committed.Header.Id);
        Install(destination, stage =>
            CreateCopy(stage, FreshIdentity(source.Committed), source.Folder, source.Pins, source.Theme).Dispose(), default);
    }

    internal static CourseContent FreshIdentity(CourseContent current)
    {
        var id = Guid.NewGuid();
        return current with
        {
            Header = current.Header with { Id = id, Revision = 0 },
            Nodes = current.Nodes.Select(node => node.ParentId == current.Header.Id
                ? node with { ParentId = id } : node).ToArray()
        };
    }
}
