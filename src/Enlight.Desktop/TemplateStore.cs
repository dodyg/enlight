// A template keeps a copy of everything it needs, so a later change to the course it came from, or to a copy
// made from it, changes nothing else.
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Enlight.Contracts;

/// <param name="Nodes">Blocks and their components, parents first. The blocks name no parent that travels.</param>
/// <param name="Outside">References that pointed out of the selection, and so were left behind.</param>
internal sealed record BlockTemplate(int Version, Guid Id, string Name, CourseNode[] Nodes, Asset[] Assets,
    string[] Modules, string[] Outside)
{
    /// <summary>What it holds, in reading order, with the descriptions of its media.</summary>
    [JsonIgnore]
    public string[] Preview => [.. Nodes.Where(n => n.Activity is not null).Select(n =>
    {
        var fields = Desk.FieldsOf(n);
        var headings = string.Join(", ", (fields.Sections ?? []).Select(s => s.Title));
        var said = new[] { fields.Question, fields.Text, fields.Alt, fields.Caption, fields.Transcript, headings }
            .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? "";
        said = said.ReplaceLineEndings(" ");
        return $"{n.Title}: {(said.Length > 90 ? said[..90] + "…" : said)}";
    })];
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true,
    RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(BlockTemplate))]
internal sealed partial class TemplateJson : JsonSerializerContext;

/// <summary>The block templates kept on this device, one folder each.</summary>
internal sealed class TemplateStore(string folder)
{
    private const string Manifest = "template.json";

    private string At(BlockTemplate template) => Path.Combine(folder, template.Id.ToString("N"));

    public string FileOf(BlockTemplate template, Asset asset) =>
        Path.Combine(At(template), Path.GetFileName(asset.RelativePath));

    /// <summary>Every template that can be read and whose name or contents hold the query.</summary>
    public BlockTemplate[] List(string query = "")
    {
        if (!Directory.Exists(folder)) return [];
        var found = new List<BlockTemplate>();
        foreach (var each in Directory.EnumerateDirectories(folder))
        {
            try
            {
                var template = JsonSerializer.Deserialize(
                    File.ReadAllBytes(Path.Combine(each, Manifest)), TemplateJson.Default.BlockTemplate);
                if (template is { Version: 1 } && Path.GetFileName(each) == template.Id.ToString("N")
                    && (template.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || template.Preview.Any(line => line.Contains(query, StringComparison.OrdinalIgnoreCase))))
                    found.Add(template);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { }
        }
        return [.. found.OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>Saves a block, or every block of an article, with copies of their files.</summary>
    public BlockTemplate Save(Desk desk, Guid selected, string name)
    {
        var chosen = desk.Find(selected);
        var blocks = chosen?.Kind switch
        {
            NodeKind.Block => [chosen],
            NodeKind.Article => desk.Children(chosen.Id),
            _ => [],
        };
        if (blocks.Length == 0) throw new InvalidOperationException("Select a block, or an article of blocks.");
        return Keep(desk, blocks, name);
    }

    /// <summary>Saves any part of a course with everything under it.</summary>
    public BlockTemplate Keep(Desk desk, CourseNode[] roots, string name)
    {
        IEnumerable<CourseNode> Under(CourseNode node) => desk.Children(node.Id).SelectMany(Under).Prepend(node);
        CourseNode[] nodes = [.. roots.SelectMany(Under)];
        var inside = nodes.Select(n => n.Id).ToHashSet();
        var outside = nodes.SelectMany(n => n.Links.Concat(n.Prerequisites).Where(id => !inside.Contains(id))
            .Select(id => $"{n.Title} → {desk.Find(id)?.Title ?? "a missing node"}")).Distinct().ToArray();
        nodes = [.. nodes.Select(n => n with
        {
            Links = [.. n.Links.Where(inside.Contains)],
            Prerequisites = [.. n.Prerequisites.Where(inside.Contains)],
        })];
        var assets = nodes.SelectMany(n => n.AssetIds).Distinct()
            .Select(id => desk.FindAsset(id) ?? throw new InvalidDataException("A file is missing.")).ToArray();
        var template = new BlockTemplate(1, Guid.NewGuid(), name.Trim(), nodes, assets,
            [.. nodes.Where(n => n.Activity is not null).Select(n => n.Activity!.ModuleId).Distinct()], outside);

        // Written aside and moved into place, so a failed save leaves no half template.
        var staged = At(template) + ".new";
        Directory.CreateDirectory(staged);
        try
        {
            foreach (var asset in assets)
                File.Copy(Path.Combine(desk.Folder, asset.RelativePath),
                    Path.Combine(staged, Path.GetFileName(asset.RelativePath)));
            File.WriteAllBytes(Path.Combine(staged, Manifest),
                JsonSerializer.SerializeToUtf8Bytes(template, TemplateJson.Default.BlockTemplate));
            Directory.Move(staged, At(template));
        }
        finally
        {
            if (Directory.Exists(staged)) Directory.Delete(staged, true);
        }
        return template;
    }

    public void Delete(BlockTemplate template) => Directory.Delete(At(template), true);

    /// <summary>The modules it needs that the course cannot show, to be told before anything changes.</summary>
    public static string[] Missing(Desk desk, BlockTemplate template) => [.. template.Modules.Where(module =>
        !Bundled(module) && !desk.Pins.Any(p => p.ModuleId == module && p.Enabled))];

    private static bool Bundled(string module) => LearnerContract.IsInteraction(module) || module is LearnerContract.TextModule or LearnerContract.QuizModule
        or LearnerContract.MultipleResponseModule or LearnerContract.SurveyModule or LearnerContract.ScenarioModule or LearnerContract.TimelineModule or LearnerContract.ProcessModule
        or LearnerContract.GlossaryModule or LearnerContract.CarouselModule or LearnerContract.AccordionModule or LearnerContract.TabsModule
        or LearnerContract.FlashcardsModule or LearnerContract.ImageModule
        or LearnerContract.AudioModule or LearnerContract.VideoModule or LearnerContract.HotspotsModule
        or LearnerContract.InteractiveVideoModule;

    /// <summary>A copy with its own identities, after the selected block or at the end of the article.</summary>
    public Edited Insert(Desk desk, BlockTemplate template, Guid selected)
    {
        // Every file is checked before the course is touched.
        foreach (var asset in template.Assets)
        {
            try
            {
                using var file = File.OpenRead(FileOf(template, asset));
                if (Convert.ToHexStringLower(SHA256.HashData(file)) != asset.Sha256)
                    return Edited.Refused("The template is damaged: a file does not match it.");
            }
            catch (IOException) { return Edited.Refused("The template is damaged: a file is missing."); }
        }
        return desk.InsertBlocks(template, asset => FileOf(template, asset), selected);
    }
}
