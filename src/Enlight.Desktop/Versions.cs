// Named versions of a course, kept in its folder apart from the autosave journal and its recovery. A version
// holds the contents and the theme. The files it shows stay among the course's originals, which are never
// collected.
using System.Text.Json;
using System.Text.Json.Serialization;
using Enlight.Contracts;

internal sealed record CourseVersion(int Format, Guid Id, string Name, DateTimeOffset Saved, CourseContent Course,
    CourseTheme Theme);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true,
    RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(CourseVersion))]
internal sealed partial class VersionJson : JsonSerializerContext;

internal static class CourseVersions
{
    private static string Folder(Desk desk) => Path.Combine(desk.Folder, "versions");
    private static string At(Desk desk, Guid id) => Path.Combine(Folder(desk), $"{id:N}.json");

    /// <summary>Newest first. A file that cannot be read, or is of another course, is passed over.</summary>
    public static CourseVersion[] List(Desk desk)
    {
        if (!Directory.Exists(Folder(desk))) return [];
        var found = new List<CourseVersion>();
        foreach (var file in Directory.EnumerateFiles(Folder(desk), "*.json"))
        {
            try
            {
                var version = JsonSerializer.Deserialize(File.ReadAllBytes(file), VersionJson.Default.CourseVersion);
                if (version is { Format: 1 } && version.Course.Header.Id == desk.Course.Header.Id) found.Add(version);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { }
        }
        return [.. found.OrderByDescending(v => v.Saved)];
    }

    public static CourseVersion Save(Desk desk, string name, DateTimeOffset now)
    {
        if (desk.ReadOnly || !desk.Flush()) throw new IOException("The course cannot be written.");
        var version = new CourseVersion(1, Guid.NewGuid(), name.Trim(), now, desk.Course, desk.Theme);
        Directory.CreateDirectory(Folder(desk));
        var staged = At(desk, version.Id) + ".new";
        File.WriteAllBytes(staged, JsonSerializer.SerializeToUtf8Bytes(version, VersionJson.Default.CourseVersion));
        File.Move(staged, At(desk, version.Id));
        return version;
    }

    public static void Delete(Desk desk, CourseVersion version) => File.Delete(At(desk, version.Id));

    /// <summary>What restoring the version would change, in words.</summary>
    public static string[] Compare(CourseVersion version, Desk desk)
    {
        var (then, now) = (version.Course, desk.Course);
        var lines = new List<string>();
        var before = then.Nodes.ToDictionary(n => n.Id);
        var after = now.Nodes.ToDictionary(n => n.Id);
        static string Kind(CourseNode node) => node.Kind == NodeKind.Page ? "lesson" : $"{node.Kind}".ToLowerInvariant();
        foreach (var node in now.Nodes.Where(n => !before.ContainsKey(n.Id)))
            lines.Add($"Would remove the {Kind(node)} “{node.Title}”, added since.");
        foreach (var node in then.Nodes.Where(n => !after.ContainsKey(n.Id)))
            lines.Add($"Would bring back the {Kind(node)} “{node.Title}”.");
        foreach (var old in then.Nodes)
        {
            if (!after.TryGetValue(old.Id, out var current)) continue;
            if (old.Title != current.Title)
                lines.Add($"Would rename the {Kind(current)} “{current.Title}” to “{old.Title}”.");
            if (old.Activity is { } a && current.Activity is { } b)
            {
                if (!a.Payload.AsSpan().SequenceEqual(b.Payload) || a.SchemaVersion != b.SchemaVersion)
                {
                    var (was, holds) = (Desk.FieldsOf(old), Desk.FieldsOf(current));
                    var prose = was.Text != holds.Text || was.Question != holds.Question;
                    lines.Add($"Would restore the earlier {(prose ? "words" : "content")} of “{current.Title}”.");
                }
                if (a.Required != b.Required || a.Trigger != b.Trigger)
                    lines.Add($"Would restore the completion rule of “{current.Title}”.");
            }
            if (!old.AssetIds.SequenceEqual(current.AssetIds))
                lines.Add($"Would restore the files shown by “{current.Title}”.");
            if (old.ParentId != current.ParentId
                || !old.Prerequisites.SequenceEqual(current.Prerequisites) || !old.Links.SequenceEqual(current.Links))
                lines.Add($"Would restore the place, locks or links of “{current.Title}”.");
        }
        var order = then.Nodes.Select(n => n.Id).Where(after.ContainsKey);
        if (!order.SequenceEqual(now.Nodes.Select(n => n.Id).Where(before.ContainsKey)))
            lines.Add("Would restore the earlier order.");
        if (then.Assessment?.PassPercent != now.Assessment?.PassPercent
            || then.Assessment?.MaxSubmissions != now.Assessment?.MaxSubmissions
            || !(then.Assessment?.Questions ?? []).SequenceEqual(now.Assessment?.Questions ?? []))
            lines.Add("Would restore the assessment settings.");
        static string Banks(Assessment? a) => string.Join(';', (a?.Draws ?? [])
            .Select(d => $"{d.Topic}:{d.Count}:{string.Join(',', d.Questions)}"))
            + string.Join(';', (a?.Tags ?? []).Select(t => t.ToString()));
        if (Banks(then.Assessment) != Banks(now.Assessment)) lines.Add("Would restore the question banks.");
        if (version.Theme != desk.Theme) lines.Add("Would restore the appearance, which Undo does not return.");
        var files = then.Assets.Select(a => a.Sha256).ToHashSet();
        var held = now.Assets.Select(a => a.Sha256).ToHashSet();
        if (files.Except(held).Count() is > 0 and var back) lines.Add($"Would bring back {back} file(s) to the library.");
        if (held.Except(files).Count() is > 0 and var gone) lines.Add($"Would take {gone} file(s) out of the library.");
        return [.. lines];
    }
}
