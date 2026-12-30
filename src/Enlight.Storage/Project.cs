using System.Text.Json;
using Enlight.Application;
using Enlight.Contracts;
using Microsoft.Data.Sqlite;

namespace Enlight.Storage;

// One owner and one synchronous commit path per session.
public sealed partial class Project : IProjectStore, IDisposable
{
    private readonly FileStream writer;
    private readonly SqliteConnection db;
    private static readonly System.Text.Json.Serialization.Metadata.JsonTypeInfo<CourseContent> Codec =
        ProjectJson.Default.CourseContent;
    public ProjectSession Session { get; private set; } = null!;
    public CourseContent ManualSave => Decode((byte[])Value("SELECT content FROM checkpoint WHERE kind='manual'"));
    public bool HasRecovery => (long)Value("SELECT revision FROM project") !=
        (long)Value("SELECT revision FROM checkpoint WHERE kind='manual'");
    public DateTimeOffset Updated => DateTimeOffset.Parse((string)Value("SELECT updated_utc FROM project"),
        System.Globalization.CultureInfo.InvariantCulture);

    private Project(string folder, bool create)
    {
        root = Path.GetFullPath(folder);
        writer = Lock(folder, create);
        try
        {
            db = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = Path.Combine(folder, "project.sqlite"),
                Mode = create ? SqliteOpenMode.ReadWriteCreate : SqliteOpenMode.ReadWrite,
                Pooling = false
            }.ToString());
            db.Open();
        }
        catch { writer.Dispose(); throw; }
    }

    public static Project Create(string folder, CourseContent initial) => CreateCopy(folder, initial, null, [], null);

    public static Project Create(string folder, CourseContent initial, ModulePin[] pins) =>
        CreateCopy(folder, initial, null, pins, null);

    /// <summary>A new project whose media is copied from a folder laid out like a project.</summary>
    public static Project Create(string folder, CourseContent initial, ModulePin[] pins, string mediaSource,
        CourseTheme theme) => CreateCopy(folder, initial, mediaSource, pins, theme);

    // A source folder and its pins are given when the new project is a copy that keeps media.
    private static Project CreateCopy(string folder, CourseContent initial, string? source, ModulePin[] pins,
        CourseTheme? theme)
    {
        var manifest = new ProjectManifest("enlight", 1, 1, initial.Header.Id, []);
        manifest.RequireWritable(initial.Header.Id);
        if (initial.Header.Revision != 0) throw new ArgumentException("Expected baseline revision zero.");
        if (Directory.Exists(folder)) throw new IOException("Choose a new project folder.");
        Directory.CreateDirectory(folder);
        var project = new Project(folder, true);
        try
        {
            project.Configure();
            using var schema = new StreamReader(typeof(Project).Assembly.GetManifestResourceStream("v1.sql")!);
            using var transaction = project.db.BeginTransaction();
            var content = JsonSerializer.SerializeToUtf8Bytes(initial, Codec);
            project.Write(transaction, schema.ReadToEnd());
            project.Write(transaction, "INSERT INTO project VALUES(1,$id,0,$content,$time)",
                ("$id", initial.Header.Id.ToString()), ("$content", content), ("$time", Now()));
            project.Write(transaction, "INSERT INTO checkpoint VALUES('baseline',0,$content),('manual',0,$content)",
                ("$content", content));
            transaction.Commit();
            Directory.CreateDirectory(Path.Combine(folder, "assets", "originals"));
            if (source != null)
                foreach (var item in initial.Assets)
                    File.Copy(Original(source, item), project.Original(item));
            project.PrepareAssets(initial);
            project.SetPins(pins);
            if (theme != null) project.SetTheme(theme);
            using var file = new FileStream(Path.Combine(folder, "manifest.json"), FileMode.CreateNew);
            JsonSerializer.Serialize(file, manifest, ProjectJson.Default.ProjectManifest);
            file.Flush(true);
            project.Session = new ProjectSession(initial, project);
            return project;
        }
        catch { project.Dispose(); throw; }
    }

    public static Project Open(string folder) => WhileMappingLingers(() => OpenOnce(folder));

    private static Project OpenOnce(string folder)
    {
        var manifest = JsonSerializer.Deserialize(File.ReadAllBytes(Path.Combine(folder, "manifest.json")),
            ProjectJson.Default.ProjectManifest) ?? throw new InvalidDataException("Missing manifest.");
        manifest.RequireWritable(manifest.ProjectId);
        var project = new Project(folder, false);
        try
        {
            if ((long)project.Value("PRAGMA user_version") != 1) throw new InvalidDataException("Unknown database version.");
            manifest.RequireWritable(Guid.Parse((string)project.Value("SELECT id FROM project")));
            var baseline = Decode((byte[])project.Value("SELECT content FROM checkpoint WHERE kind='baseline'"));
            if (baseline.Header.Id != manifest.ProjectId || baseline.Header.Revision != 0)
                throw new InvalidDataException("Invalid baseline.");
            project.Session = ProjectSession.Replay(baseline, project.Entries(), project);
            var recovered = project.Session.Snapshot();
            var stored = (byte[])project.Value("SELECT content FROM project");
            if (recovered.Header.Revision != (long)project.Value("SELECT revision FROM project") ||
                !JsonSerializer.SerializeToUtf8Bytes(recovered, Codec).SequenceEqual(stored))
                throw new InvalidDataException("Course journal disagrees with the committed snapshot.");
            project.Configure();
            project.PrepareAssets(recovered);
            return project;
        }
        catch { project.Dispose(); throw; }
    }

    private IEnumerable<byte[]> Entries()
    {
        using var command = db.CreateCommand();
        command.CommandText = "SELECT revision,entry FROM journal ORDER BY revision";
        using var reader = command.ExecuteReader();
        long revision = 0;
        while (reader.Read())
        {
            if (reader.GetInt64(0) != ++revision) throw new InvalidDataException("Missing journal revision.");
            yield return (byte[])reader[1];
        }
    }

    void IProjectStore.Commit(ReadOnlyMemory<byte> journalEntry, CourseContent next)
    {
        VerifyChanges(next);
        using var tx = db.BeginTransaction();
        long revision = next.Header.Revision;
        Write(tx, "INSERT INTO journal VALUES($revision,$entry)",
            ("$revision", revision), ("$entry", journalEntry.ToArray()));
        if (Write(tx, """
            UPDATE project SET revision=$revision,content=$content,updated_utc=$time
            WHERE id=$id AND revision=$revision-1
            """, ("$revision", revision), ("$content", JsonSerializer.SerializeToUtf8Bytes(next, Codec)),
            ("$time", Now()), ("$id", next.Header.Id.ToString())) != 1)
            throw new InvalidDataException("Stale database revision.");
        if (pending != null) Write(tx, "DELETE FROM asset_intent WHERE singleton=1");
        Reached?.Invoke("before-commit");
        tx.Commit();
        catalog = next.Assets;
        Reached?.Invoke("after-commit");
    }

    public void Save()
    {
        using var tx = db.BeginTransaction();
        Write(tx, "INSERT OR REPLACE INTO checkpoint SELECT 'manual',revision,content FROM project");
        tx.Commit();
    }

    // The last explicit Save replaces recovered edits. Undo can bring them back.
    public Rejection RevertToManualSave()
    {
        var saved = ManualSave;
        var header = Session.Snapshot().Header;
        return Session.Execute(new(header.Id, header.Revision, [new RevertContent(saved.Nodes, saved.Assets), new SetAssessment(saved.Assessment)]));
    }

    private static CourseContent Decode(byte[] content) =>
        JsonSerializer.Deserialize(content, Codec) ?? throw new InvalidDataException("Missing course.");
    private static string Now() => DateTimeOffset.UtcNow.ToString("O");

    private void Configure()
    {
        if ((string)Value("PRAGMA journal_mode=WAL") != "wal")
            throw new IOException("WAL journaling unavailable.");
        using var command = db.CreateCommand();
        command.CommandText = "PRAGMA synchronous=FULL";
        command.ExecuteNonQuery();
    }

    internal object Value(string sql)
    {
        using var command = db.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar() ?? throw new InvalidDataException("Missing project data.");
    }

    private int Write(SqliteTransaction tx, string sql, params (string Name, object Value)[] fields)
    {
        using var command = db.CreateCommand();
        command.Transaction = tx;
        command.CommandText = sql;
        foreach (var (name, value) in fields) command.Parameters.AddWithValue(name, value);
        return command.ExecuteNonQuery();
    }

    public void Dispose()
    {
        try { db.Dispose(); }
        finally { writer.Dispose(); }
    }
}
