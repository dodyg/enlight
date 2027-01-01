using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Enlight.Contracts;

internal sealed record ShelfEntry(string Name, int Revision, string Credit, string License,
    Asset[] Files, BlockTemplate? Template = null)
{
    [JsonIgnore] public string Key => Convert.ToHexStringLower(SHA256.HashData(
        Encoding.UTF8.GetBytes(Name.Trim().Normalize().ToUpperInvariant()))) + "-" + Revision;
    [JsonIgnore] public string Digest => Convert.ToHexStringLower(SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(this, ShelfJson.Default.ShelfEntry)));
    [JsonIgnore] public string Display => $"{Name} v{Revision}";
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true,
    RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true, AllowDuplicateProperties = false)]
[JsonSerializable(typeof(ShelfEntry))]
internal partial class ShelfJson : JsonSerializerContext;

// Each revision is an immutable folder. Concurrent writers race only on the final rename.
// A course always imports a local copy, so going offline or updating the shelf cannot change it.
internal sealed class LibraryShelf(string folder)
{
    private const string Index = "revision.json";
    public string Folder { get; } = Path.GetFullPath(folder);
    public int Unreadable { get; private set; }

    private static void Validate(ShelfEntry entry)
    {
        if (!Desk.UsableTitle(entry.Name) || entry.Name.Length > 80 || entry.Revision < 1 ||
            string.IsNullOrWhiteSpace(entry.Credit) || string.IsNullOrWhiteSpace(entry.License) ||
            entry.Credit.Length > 300 || entry.License.Length > 300 ||
            entry.Files.Length > 1000 || entry.Files.Any(a => a == null || a.Sha256.Length != 64 ||
                !a.Sha256.All(char.IsAsciiHexDigit)) ||
            entry.Files.Select(a => a.Id).Distinct().Count() != entry.Files.Length)
            throw new InvalidDataException("Provide a title, attribution and license for each revision.");
        if (entry.Template is not { } template)
        {
            if (entry.Files.Length != 1) throw new InvalidDataException("Expected one media file.");
            return;
        }
        if (template.Version != 1 || template.Name != entry.Name ||
            template.Modules.Any(m => string.IsNullOrEmpty(m)) || template.Outside.Any(s => s == null) ||
            !template.Assets.SequenceEqual(entry.Files) ||
            template.Nodes is not { Length: > 0 and <= 10000 } || template.Nodes.Any(n => n == null) ||
            template.Nodes[0].Kind != NodeKind.Block ||
            template.Nodes.Select(n => n.Id).Distinct().Count() != template.Nodes.Length ||
            template.Nodes.SelectMany(n => n.AssetIds).Except(entry.Files.Select(a => a.Id)).Any())
            throw new InvalidDataException("Invalid block layout or missing media references.");
        var ids = template.Nodes.Select(n => n.Id).ToHashSet();
        var blocks = new HashSet<Guid>();
        if (entry.Files.Any(f => ids.Contains(f.Id))) throw new InvalidDataException("Duplicate item identity.");
        foreach (var node in template.Nodes)
        {
            if (node.Kind == NodeKind.Block && !ids.Contains(node.ParentId)) blocks.Add(node.Id);
            else if (node.Kind != NodeKind.Component || !blocks.Contains(node.ParentId) || node.Activity == null)
                throw new InvalidDataException("Expected blocks followed by their components.");
            if (node.Links.Concat(node.Prerequisites).Any(id => !ids.Contains(id)))
                throw new InvalidDataException("Unresolved layout reference.");
        }
    }

    public ShelfEntry[] Read()
    {
        Unreadable = 0;
        if (!Directory.Exists(Folder)) return [];
        var entries = new List<ShelfEntry>();
        foreach (var path in Directory.EnumerateDirectories(Folder))
        {
            if (Path.GetFileName(path).StartsWith('.')) continue;
            try
            {
                var file = Path.Combine(path, Index);
                if (new FileInfo(file).Length > 16 << 20) throw new InvalidDataException();
                var entry = JsonSerializer.Deserialize(File.ReadAllBytes(file), ShelfJson.Default.ShelfEntry)
                    ?? throw new InvalidDataException();
                Validate(entry);
                if (Path.GetFileName(path) != entry.Key) throw new InvalidDataException();
                entries.Add(entry);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException
                or JsonException or ArgumentException) { Unreadable++; }
        }
        return [.. entries.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ThenByDescending(e => e.Revision)];
    }

    private static string FileName(Asset asset) => asset.Id.ToString("N") + (asset.MediaType switch
    {
        "text/vtt" => ".vtt", _ => "." + (ResourceFiles.Extension(asset.MediaType) ?? "bin")
    });

    private string FileOf(ShelfEntry entry, Asset asset) => Path.Combine(Folder, entry.Key, FileName(asset));

    private static void Verify(string file, Asset asset)
    {
        using var input = File.OpenRead(file);
        if (Convert.ToHexStringLower(SHA256.HashData(input)) != asset.Sha256 ||
            Enlight.Assets.Library.TypeOf(file) != asset.MediaType)
            throw new InvalidDataException("Media changed or is damaged. Nothing was imported.");
    }

    private ShelfEntry Write(ShelfEntry entry, Func<Asset, string> source)
    {
        Validate(entry);
        var destination = Path.Combine(Folder, entry.Key);
        if (Directory.Exists(destination)) throw new IOException("Revision already exists. Refresh and compare before continuing.");
        var temporary = Path.Combine(Folder, "." + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporary);
        try
        {
            foreach (var file in entry.Files)
            {
                var copy = Path.Combine(temporary, FileName(file));
                File.Copy(source(file), copy);
                Verify(copy, file);
            }
            var index = JsonSerializer.SerializeToUtf8Bytes(entry, ShelfJson.Default.ShelfEntry);
            if (index.Length > 16 << 20) throw new InvalidDataException("This layout is too large to share.");
            File.WriteAllBytes(Path.Combine(temporary, Index), index);
            Directory.Move(temporary, destination);
            return entry;
        }
        finally { if (Directory.Exists(temporary)) Directory.Delete(temporary, true); }
    }

    public ShelfEntry Pin(LibraryShelf source, ShelfEntry entry) =>
        Write(entry, file => source.FileOf(entry, file));

    public ShelfEntry Publish(TemplateStore store, BlockTemplate template, int revision, string credit, string license) =>
        Write(new(template.Name, revision, credit, license, template.Assets, template), file => store.FileOf(template, file));

    public ShelfEntry Add(string name, int revision, string credit, string license, string source, bool icon = false)
    {
        var temporary = Directory.CreateTempSubdirectory("enlight-source-");
        try
        {
            if (icon || Path.GetExtension(source).Equals(".svg", StringComparison.OrdinalIgnoreCase))
            {
                if (!icon && new FileInfo(source).Length > 65536) throw new InvalidDataException("SVG exceeds 64 KiB.");
                var svg = icon ? $"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 24 24'><path d='{SourceIcons.Shapes[source]}' fill='#2453B9'/></svg>"
                    : File.ReadAllText(source);
                source = Path.Combine(temporary.FullName, "icon.png");
                SourceIcons.Render(svg, source);
            }
            var type = Enlight.Assets.Library.TypeOf(source);
            using var input = File.OpenRead(source);
            var digest = Convert.ToHexStringLower(SHA256.HashData(input));
            return Write(new(name.Trim(), revision, credit.Trim(), license.Trim(),
                [new(Guid.NewGuid(), "", digest, type)]), _ => source);
        }
        finally { temporary.Delete(true); }
    }

    public Goo.ImageSource Preview(ShelfEntry entry)
    {
        var asset = entry.Files.Single();
        var path = FileOf(entry, asset);
        Verify(path, asset);
        using var stream = File.OpenRead(path);
        return Goo.ImageSource.FromStream(stream);
    }

    public Edited Use(Desk desk, ShelfEntry entry, Guid selected)
    {
        Validate(entry);
        foreach (var file in entry.Files) Verify(FileOf(entry, file), file);
        return entry.Template is { } layout
            ? desk.InsertBlocks(layout, file => FileOf(entry, file), selected)
            : desk.Import(FileOf(entry, entry.Files[0]));
    }
}
