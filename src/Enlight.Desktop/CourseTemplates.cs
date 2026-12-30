// A course template holds what makes a new course: its structure and contents, the files they show, the theme,
// the assessment policy and the module versions it needs. Nothing about who may do what, no history and no
// learner data travels with it.
using Enlight.Application;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Enlight.Contracts;
using Enlight.Storage;

internal sealed record CourseTemplate(int Version, Guid Id, string Name, CourseContent Course, CourseTheme Theme,
    ModulePin[] Modules)
{
    [JsonIgnore]
    public string[] Lessons => [.. Course.Nodes.Where(n => n.Kind == NodeKind.Page).Select(n => n.Title)];

    [JsonIgnore]
    public string Summary => $"{Lessons.Length} lesson(s), {Course.Assets.Length} file(s), "
        + (Course.Assessment is { } a ? $"{a.Questions.Length} graded question(s), pass at {a.PassPercent}%" : "ungraded");
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true,
    RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(CourseTemplate))]
internal sealed partial class CourseTemplateJson : JsonSerializerContext;

/// <summary>The course templates kept on this device, one folder each, laid out as far as needed like a course.</summary>
internal sealed class CourseTemplateStore(string folder)
{
    private const string Manifest = "course-template.json";

    public string FolderOf(CourseTemplate template) => Path.Combine(folder, template.Id.ToString("N"));

    public CourseTemplate[] List()
    {
        if (!Directory.Exists(folder)) return [];
        var found = new List<CourseTemplate>();
        foreach (var each in Directory.EnumerateDirectories(folder))
        {
            try
            {
                var template = JsonSerializer.Deserialize(
                    File.ReadAllBytes(Path.Combine(each, Manifest)), CourseTemplateJson.Default.CourseTemplate);
                if (template is { Version: 1 } && Path.GetFileName(each) == template.Id.ToString("N")) found.Add(template);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { }
        }
        return [.. found.OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    public CourseTemplate Save(Desk desk, string name)
    {
        if (!desk.Flush()) throw new IOException("The last edit could not be saved.");
        var template = new CourseTemplate(1, Guid.NewGuid(), name.Trim(), desk.Course, desk.Theme, desk.Pins);
        // Written aside and moved into place, so a failed save leaves no half template.
        var staged = FolderOf(template) + ".new";
        Directory.CreateDirectory(Path.Combine(staged, "assets", "originals"));
        try
        {
            foreach (var asset in template.Course.Assets)
                File.Copy(Path.Combine(desk.Folder, asset.RelativePath), Path.Combine(staged, asset.RelativePath));
            File.WriteAllBytes(Path.Combine(staged, Manifest),
                JsonSerializer.SerializeToUtf8Bytes(template, CourseTemplateJson.Default.CourseTemplate));
            Directory.Move(staged, FolderOf(template));
        }
        finally
        {
            if (Directory.Exists(staged)) Directory.Delete(staged, true);
        }
        return template;
    }

    public void Delete(CourseTemplate template) => Directory.Delete(FolderOf(template), true);

    /// <summary>A new course from the template, with identities of its own and references that follow them.</summary>
    public void Create(CourseTemplate template, string target, string title)
    {
        foreach (var asset in template.Course.Assets)
        {
            using var file = File.OpenRead(Path.Combine(FolderOf(template), asset.RelativePath));
            if (Convert.ToHexStringLower(SHA256.HashData(file)) != asset.Sha256)
                throw new InvalidDataException("The template is damaged: a file does not match it.");
        }
        var course = template.Course;
        var ids = course.Nodes.ToDictionary(n => n.Id, _ => Guid.NewGuid());
        ids[course.Header.Id] = Guid.NewGuid();
        var assets = course.Assets.ToDictionary(a => a.Id, _ => Guid.NewGuid());
        // Text refers to lessons by ID.
        Activity? Followed(Activity? activity)
        {
            if (activity is null) return null;
            var payload = Encoding.UTF8.GetString(activity.Payload);
            var changed = payload;
            foreach (var (old, made) in ids)
                changed = changed.Replace($"enlight://lesson/{old:D}", $"enlight://lesson/{made:D}",
                    StringComparison.OrdinalIgnoreCase);
            return changed == payload ? activity : activity with { Payload = Encoding.UTF8.GetBytes(changed) };
        }
        var copy = new CourseContent(new(ids[course.Header.Id], 0, title),
            [.. course.Nodes.Select(n => n with
            {
                Id = ids[n.Id], ParentId = ids[n.ParentId],
                Links = [.. n.Links.Select(l => ids[l])], Prerequisites = [.. n.Prerequisites.Select(p => ids[p])],
                AssetIds = [.. n.AssetIds.Select(a => assets[a])],
                Activity = MarkdownReferences.Remap(Followed(n.Activity), ids.Concat(assets).ToDictionary()),
            })],
            [.. course.Assets.Select(a => a with { Id = assets[a.Id] })],
            course.Assessment is { } graded ? graded with
            {
                Questions = [.. graded.Questions.Select(q => ids[q])],
                Draws = graded.Draws?.Select(d => d with { Questions = [.. d.Questions.Select(q => ids[q])] }).ToArray(),
                Tags = graded.Tags?.Select(t => t with { Question = ids[t.Question] }).ToArray(),
            } : null);
        var theme = template.Theme with
        {
            Logo = template.Theme.Logo is { } logo ? assets[logo] : null,
            Cover = template.Theme.Cover is { } cover ? assets[cover] : null,
        };
        Project.Create(target, copy, template.Modules, FolderOf(template), theme).Dispose();
    }
}
