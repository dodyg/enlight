// Adapted from Larik's Recents.cs (MIT, see third-party/Larik/LICENSE).
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

internal sealed record RecentProject(string Folder, DateTimeOffset Opened)
{
    [JsonIgnore]
    public string Name => Path.GetFileNameWithoutExtension(Folder);
}

[JsonSerializable(typeof(List<RecentProject>))]
internal sealed partial class RecentsJson : JsonSerializerContext;

/// <summary>The courses opened last on this device, the newest first. Only their folders are kept, and only here.</summary>
internal sealed class Recents
{
    private const int Most = 10;

    private readonly string path;
    private readonly TimeProvider time;
    private List<RecentProject> projects;

    public Recents(string preferencesDirectory, TimeProvider time)
    {
        (path, this.time) = (Path.Combine(preferencesDirectory, "recent.json"), time);
        projects = Load();
    }

    public IReadOnlyList<RecentProject> Projects => projects;

    public void Add(string folder)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        Save([new(full, time.GetUtcNow()), .. projects.Where(p => !Same(p.Folder, full)).Take(Most - 1)]);
    }

    public void Remove(string folder) => Save([.. projects.Where(p => !Same(p.Folder, folder))]);

    /// <summary>When it was opened, in the words of someone looking at the list now.</summary>
    public string When(RecentProject project)
    {
        var (now, then) = (time.GetLocalNow().Date, TimeZoneInfo.ConvertTime(project.Opened, time.LocalTimeZone).Date);
        return (now - then).Days switch
        {
            0 => "Today",
            1 => "Yesterday",
            _ => then.ToString("d MMM yyyy", CultureInfo.CurrentCulture),
        };
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private void Save(List<RecentProject> next)
    {
        projects = next;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var staged = path + ".tmp";
            File.WriteAllBytes(staged, JsonSerializer.SerializeToUtf8Bytes(next, RecentsJson.Default.ListRecentProject));
            File.Move(staged, path, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The list is only convenience. A course opens without it.
        }
    }

    private List<RecentProject> Load()
    {
        try
        {
            return File.Exists(path)
                ? [.. (JsonSerializer.Deserialize(File.ReadAllBytes(path), RecentsJson.Default.ListRecentProject) ?? [])
                    .Where(p => p is not null && !string.IsNullOrWhiteSpace(p.Folder)).Take(Most)]
                : [];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }
}
