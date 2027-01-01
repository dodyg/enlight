using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Enlight.Contracts;
using Enlight.Storage;
using Microsoft.Data.Sqlite;

/// <summary>
/// A course as this device lists it. What an author notes here (owner, tags, language, status, review date) is kept
/// with the list and never in the course, so it cannot reach a learner.
/// </summary>
internal sealed record CatalogEntry(string Folder, string Title = "", int Lessons = 0, string Owner = "", string Language = "",
    string Status = CourseCatalog.Draft, string ReviewBy = "")
{
    public string[] Tags { get; init => field = value ?? []; } = [];

    /// <summary>Found out when the list is rebuilt, never stored.</summary>
    [JsonIgnore]
    public bool Missing { get; init; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(List<CatalogEntry>))]
internal sealed partial class CatalogJson : JsonSerializerContext;

internal sealed class CourseCatalog
{
    public const string Draft = "Draft";
    public static readonly string[] Statuses = [Draft, "In review", "Published", "Retired"];
    private const int Most = 1000;

    private readonly string path;
    private readonly TimeProvider time;
    private readonly bool damaged;
    private List<CatalogEntry> entries = [];

    public CourseCatalog(string preferences, TimeProvider time)
    {
        (path, this.time) = (Path.Combine(preferences, "catalog.json"), time);
        try
        {
            if (File.Exists(path))
                entries = [.. (JsonSerializer.Deserialize(File.ReadAllBytes(path), CatalogJson.Default.ListCatalogEntry) ?? [])
                    .Where(e => e is not null && !string.IsNullOrWhiteSpace(e.Folder))];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            // Left as it is: writing over it would lose what the author noted.
            damaged = true;
        }
    }

    public bool Damaged => damaged;

    public CatalogEntry[] Entries => [.. entries.OrderBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase)];

    public DateOnly Today => DateOnly.FromDateTime(time.GetLocalNow().Date);

    public static DateOnly? Date(string text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    public bool Overdue(CatalogEntry entry) => entry.Status != "Retired" && Date(entry.ReviewBy) is { } due && due < Today;

    /// <summary>Lists a course that has been opened, keeping what was noted about it.</summary>
    public void Remember(string folder, CourseContent course)
    {
        var full = Full(folder);
        var at = entries.FindIndex(e => Same(e.Folder, full));
        var seen = (at < 0 ? new CatalogEntry(full) : entries[at]) with
        {
            Title = course.Header.Title, Lessons = course.Nodes.Count(n => n.Kind == NodeKind.Page), Missing = false,
        };
        if (at >= 0) entries[at] = seen;
        else if (entries.Count < Most) entries.Add(seen);
        Save();
    }

    /// <summary>Adds the courses in a folder and the folders directly in it. Returns how many were new.</summary>
    public int Add(string folder)
    {
        var before = entries.Count;
        foreach (var found in Directory.EnumerateDirectories(folder).Prepend(folder).Where(IsCourse).Take(Most))
            if (!entries.Any(e => Same(e.Folder, Full(found))) && Read(found) is { } course) Remember(found, course);
        return entries.Count - before;
    }

    /// <summary>Reads every listed course again. Nothing in a course is written.</summary>
    public void Rebuild()
    {
        entries = [.. entries.Select(entry => Read(entry.Folder) is { } course
            ? entry with
            {
                Title = course.Header.Title, Lessons = course.Nodes.Count(n => n.Kind == NodeKind.Page), Missing = false,
            }
            : entry with { Missing = true })];
        Save();
    }

    public void Note(CatalogEntry entry)
    {
        var at = entries.FindIndex(e => Same(e.Folder, entry.Folder));
        if (at < 0) return;
        entries[at] = entry;
        Save();
    }

    public void Remove(string folder)
    {
        entries.RemoveAll(e => Same(e.Folder, folder));
        Save();
    }

    private static bool IsCourse(string folder) => File.Exists(Path.Combine(folder, "project.sqlite"));

    private static CourseContent? Read(string folder)
    {
        try { return IsCourse(folder) ? Project.ReadOnly(folder).Committed : null; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException
            or SqliteException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string Full(string folder) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private void Save()
    {
        if (damaged) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var staged = path + ".tmp";
            File.WriteAllBytes(staged, JsonSerializer.SerializeToUtf8Bytes(entries, CatalogJson.Default.ListCatalogEntry));
            File.Move(staged, path, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A course opens without the list.
        }
    }
}
