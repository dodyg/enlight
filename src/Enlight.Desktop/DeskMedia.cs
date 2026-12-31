using System.Text.Json;
using Enlight.Application;
using Enlight.Assets;
using Enlight.Contracts;
using Microsoft.Data.Sqlite;

/// <summary>One file in the course's library and the components that show it.</summary>
internal sealed record LibraryItem(Asset Asset, CourseNode[] Uses)
{
    public string Kind => Asset.MediaType switch
    {
        "text/vtt" => "Captions",
        "text/plain" => "Text",
        var document when ResourceFiles.Extension(document) is { } ext => ext.ToUpperInvariant() + " document",
        var type => char.ToUpperInvariant(type[0]) + type[1..type.IndexOf('/')],
    };

    /// <summary>A file has no name of its own, so it goes by the first component that shows it.</summary>
    public string Name => Uses is [var first, ..] ? first.Title : Asset.Sha256[..8];
}

/// <summary>The course's media: one stored file, shown by any number of components.</summary>
internal sealed partial class Desk
{
    public LibraryItem[] Media =>
        [.. course.Assets.Select(a => new LibraryItem(a, Enlight.Assets.Library.Uses(course, a.Id)))];

    public Asset? FindAsset(Guid id) => course.Assets.FirstOrDefault(a => a.Id == id);

    public static string? ModuleFor(string mediaType) => mediaType switch
    {
        _ when mediaType.StartsWith("image/", StringComparison.Ordinal) => LearnerContract.ImageModule,
        _ when mediaType.StartsWith("audio/", StringComparison.Ordinal) => LearnerContract.AudioModule,
        _ when mediaType.StartsWith("video/", StringComparison.Ordinal) => LearnerContract.VideoModule,
        _ => null,
    };

    /// <summary>Copies a file into the course. The same content is stored once. Returns the asset's ID.</summary>
    public Edited Import(string path) => Store(path, null);

    /// <summary>Gives the asset a new file, which every component that shows it then uses.</summary>
    public Edited Replace(Guid asset, string path) => Store(path, asset);

    private Edited Store(string path, Guid? replace)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        try
        {
            var stored = Enlight.Assets.Library.Import(project!, path, replace);
            redo.Clear();
            return new(stored.Id, null);
        }
        catch (Exception error) when (Storage(error) || error is InvalidOperationException or ArgumentException)
        {
            return Edited.Refused(error.Message);
        }
        finally { Refresh(); }
    }

    /// <summary>A component that shows the asset, after the selection. An image starts with its name as its description.</summary>
    public Edited InsertMedia(Guid asset, Guid selected, string name)
    {
        if (FindAsset(asset) is not { } file || ModuleFor(file.MediaType) is not { } module)
            return Edited.Refused("Choose an image, audio or video file.");
        var title = UsableTitle(name) ? name.Trim() : "Media";
        var payload = module == LearnerContract.ImageModule
            ? JsonSerializer.SerializeToUtf8Bytes(new ImageData(title, false, ""), LessonJson.Default.ImageData)
            : JsonSerializer.SerializeToUtf8Bytes(new MediaData("", ""), LessonJson.Default.MediaData);
        return InsertComponent(selected, title, new(module, 1, false, "view", payload), [asset]);
    }

    /// <summary>A video with no stops yet, after the selection.</summary>
    public Edited InsertInteractiveVideo(Guid asset, Guid selected, string name)
    {
        if (FindAsset(asset) is not { } file || ModuleFor(file.MediaType) != LearnerContract.VideoModule)
            return Edited.Refused("Choose a video file.");
        var title = UsableTitle(name) ? name.Trim() : "Interactive video";
        return InsertComponent(selected, title, new(LearnerContract.InteractiveVideoModule, 1, false, "view",
            JsonSerializer.SerializeToUtf8Bytes(new InteractiveVideoData("", "", []),
                LessonJson.Default.InteractiveVideoData)), [asset]);
    }

    /// <summary>An image with one marked place in its middle, after the selection.</summary>
    public Edited InsertHotspots(Guid asset, Guid selected, string name)
    {
        if (FindAsset(asset) is not { } file || ModuleFor(file.MediaType) != LearnerContract.ImageModule)
            return Edited.Refused("Choose an image file.");
        var title = UsableTitle(name) ? name.Trim() : "Image hotspots";
        var data = new HotspotData(title, "", [new("First place", "", 50, 50)]);
        return InsertComponent(selected, title, new(LearnerContract.HotspotsModule, 1, false, "view",
            JsonSerializer.SerializeToUtf8Bytes(data, LessonJson.Default.HotspotData)), [asset]);
    }

    /// <summary>
    /// Adds the lessons of a Markdown import after the course's own, as one change that one undo takes back.
    /// Every image is checked before anything is added; the files stay in the library after an undo.
    /// </summary>
    public Edited ImportMarkdown(ImportPlan plan)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        var assets = new Dictionary<string, Guid>();
        foreach (var path in plan.Images)
        {
            try
            {
                if (!Enlight.Assets.Library.TypeOf(path).StartsWith("image/", StringComparison.Ordinal))
                    return Edited.Refused($"{Path.GetFileName(path)} is not an image. Nothing was imported.");
            }
            catch (Exception error) when (Storage(error))
            {
                return Edited.Refused($"{Path.GetFileName(path)}: {error.Message} Nothing was imported.");
            }
        }
        foreach (var path in plan.Images)
        {
            var stored = Import(path);
            if (stored.Node is not { } id) return stored;
            assets[path] = id;
        }
        var changes = new List<NodeEdit>();
        Guid Add(Guid parent, NodeKind kind, string title, int at, Activity? activity = null, Guid[]? files = null)
        {
            var node = new CourseNode(Guid.NewGuid(), parent, kind, title, 0, [], [], files ?? [], activity);
            changes.Add(new InsertNode(node, at));
            return node.Id;
        }
        var pages = Children(course.Header.Id).Length;
        Guid? first = null;
        foreach (var lesson in plan.Lessons)
        {
            var page = Add(course.Header.Id, NodeKind.Page, lesson.Title, pages++);
            first ??= page;
            foreach (var (article, a) in lesson.Articles.Select((x, i) => (x, i)))
            {
                var section = Add(page, NodeKind.Article, article.Title, a);
                foreach (var (block, b) in article.Blocks.Select((x, i) => (x, i)))
                {
                    var holder = Add(section, NodeKind.Block, article.Title, b);
                    foreach (var (part, c) in block.Parts.Select((x, i) => (x, i)))
                    {
                        if (part.Text is { } text) Add(holder, NodeKind.Component, "Text", c, Templates.Text(text));
                        else
                            Add(holder, NodeKind.Component, "Image", c, new(LearnerContract.ImageModule, 1, false, "view",
                                    JsonSerializer.SerializeToUtf8Bytes(new ImageData(part.Alt, part.Alt.Length == 0, ""),
                                        LessonJson.Default.ImageData)), [assets[part.Image!]]);
                    }
                }
            }
        }
        return first is { } made ? Apply(made, [.. changes]) : Edited.Refused("There is nothing to import.");
    }

    /// <summary>
    /// Writes the course as Markdown with its images below a folder. No file that is there is written over.
    /// </summary>
    /// <returns>The document written, and what the Markdown leaves out.</returns>
    public (string File, string[] Notes) ExportMarkdown(string folder)
    {
        var export = MarkdownExchange.Write(course, Name);
        foreach (var image in export.Images)
        {
            var target = Path.Combine(folder, image.Name);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            // Named by its contents, so one that is there is this one.
            if (!File.Exists(target)) File.Copy(Path.Combine(Folder, image.Asset.RelativePath), target);
        }
        var file = Path.Combine(folder, Name + ".md");
        for (var next = 2; File.Exists(file); next++) file = Path.Combine(folder, $"{Name} {next}.md");
        File.WriteAllText(file, export.Markdown);
        return (file, export.Notes);
    }

    /// <summary>Attaches a caption file to audio or video in place of any it had, or takes it away.</summary>
    public Edited SetCaptions(Guid component, Guid? captions)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        if (Find(component) is not { Activity.ModuleId: LearnerContract.AudioModule or LearnerContract.VideoModule
                or LearnerContract.InteractiveVideoModule } node)
            return Edited.Refused("Only audio and video take captions.");
        if (captions is { } id && FindAsset(id)?.MediaType != "text/vtt")
            return Edited.Refused("Captions are a WebVTT (.vtt) file.");
        var rest = node.AssetIds.Where(a => FindAsset(a)?.MediaType != "text/vtt");
        return Apply(component, new EditNode(node with
            { AssetIds = [.. rest, .. captions is { } added ? new[] { added } : []] }));
    }

    /// <summary>Gives one audio or video component another file. Its captions stay.</summary>
    public Edited SetMediaFile(Guid component, Guid asset)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        if (Find(component) is not { Activity.ModuleId: { } module } node
            || FindAsset(asset) is not { } file || ModuleFor(file.MediaType)
                != (module == LearnerContract.InteractiveVideoModule ? LearnerContract.VideoModule
                : module == LearnerContract.HotspotsModule ? LearnerContract.ImageModule : module))
            return Edited.Refused("That file does not fit this component.");
        // Captions and a video's poster stay.
        var kept = node.AssetIds.Where(a => FindAsset(a)?.MediaType is { } type && (type == "text/vtt"
            || module is LearnerContract.VideoModule or LearnerContract.InteractiveVideoModule
                && type.StartsWith("image/", StringComparison.Ordinal)));
        return Apply(component, new EditNode(node with { AssetIds = [asset, .. kept] }));
    }

    /// <summary>The picture a video shows before it plays. Null takes it off.</summary>
    public Edited SetPoster(Guid component, Guid? poster)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        if (Find(component) is not { Activity.ModuleId: LearnerContract.VideoModule or LearnerContract.InteractiveVideoModule } node)
            return Edited.Refused("Only a video takes a poster.");
        if (poster is { } id && FindAsset(id)?.MediaType.StartsWith("image/", StringComparison.Ordinal) != true)
            return Edited.Refused("A poster is a picture.");
        var rest = node.AssetIds.Where(a => FindAsset(a)?.MediaType.StartsWith("image/", StringComparison.Ordinal) != true);
        return Apply(component, new EditNode(node with { AssetIds = [.. rest, .. poster is { } added ? new[] { added } : []] }));
    }

    /// <summary>
    /// Puts a cut video in place of the whole one, with the captions that go with it, and moves or drops the stops
    /// of an interactive video. One undo brings the whole video back.
    /// </summary>
    public Edited UseTrimmed(Guid component, Guid video, Guid? captions, double start, double end)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        if (Find(component) is not { Activity: { } activity } node || FindAsset(video)?.MediaType != "video/mp4"
            || activity.ModuleId is not (LearnerContract.VideoModule or LearnerContract.InteractiveVideoModule))
            return Edited.Refused("Select the video again.");
        var images = node.AssetIds.Where(a => FindAsset(a)?.MediaType.StartsWith("image/", StringComparison.Ordinal) == true);
        if (activity.ModuleId == LearnerContract.InteractiveVideoModule
            && JsonSerializer.Deserialize(activity.Payload, LessonJson.Default.InteractiveVideoData) is { } data)
            activity = activity with
            {
                Payload = JsonSerializer.SerializeToUtf8Bytes(data with
                {
                    Cues = [.. data.Cues.Where(c => c.At >= start && c.At <= end)
                        .Select(c => c with { At = Math.Round(c.At - start, 3) })],
                }, LessonJson.Default.InteractiveVideoData),
            };
        return Apply(component, new EditNode(node with
        {
            Activity = activity,
            AssetIds = [video, .. captions is { } added ? new[] { added } : [], .. images],
        }));
    }

    /// <summary>The lessons that show the asset.</summary>
    public CourseNode[] LessonsShowing(Guid asset) => [.. Enlight.Assets.Library.Uses(course, asset)
        .Select(n => PageOf(n.Id)).Distinct().Select(page => Find(page!.Value)!)];

    /// <summary>
    /// Takes a file out of the library. One in use needs <paramref name="unlink"/>: captions are taken off their
    /// media, and a component that has nothing left to show is removed.
    /// </summary>
    public Edited RemoveMedia(Guid asset, bool unlink)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        if (FindAsset(asset) is null) return Edited.Refused("That file is not in the library.");
        var uses = Enlight.Assets.Library.Uses(course, asset);
        var logo = Theme.Logo == asset;
        if (logo && !unlink) return Edited.Refused("It is the course logo. Replace it, or unlink it.");
        var cover = Theme.Cover == asset;
        if (cover && !unlink) return Edited.Refused("It is the course cover. Replace it, or unlink it.");
        if (uses.Length > 0 && !unlink)
            return Edited.Refused($"It is shown on {string.Join(", ", LessonsShowing(asset).Select(p => p.Title))}. "
                + "Replace it, or unlink it.");
        bool Primary(CourseNode node) => ModuleFor(FindAsset(asset)!.MediaType) == node.Activity?.ModuleId;
        var gone = uses.Where(Primary).Select(n => n.Id).ToHashSet();
        if (course.Nodes.Any(n => !gone.Contains(n.Id) && n.Links.Concat(n.Prerequisites).Any(gone.Contains)))
            return Edited.Refused("Something links to a component that shows it, or waits for it.");
        // Edits go first: a removal renumbers the components that follow it.
        NodeEdit[] changes =
        [
            .. uses.Where(n => !gone.Contains(n.Id))
                .Select(n => new EditNode(n with { AssetIds = [.. n.AssetIds.Where(a => a != asset)], Activity = Unshown(n.Activity, asset) })),
            .. gone.Select(id => new DeleteNode(id)),
            new RemoveAsset(asset),
        ];
        var removed = Apply(asset, changes);
        if (logo && removed.Problem is null) SetTheme(Theme with { Logo = null, LogoAlt = "" });
        if (cover && removed.Problem is null) SetTheme(Theme with { Cover = null, CoverAlt = "" });
        return removed;
    }

    // Unlinking a file keeps the other parts and all authored descriptions.
    private static Activity? Unshown(Activity? activity, Guid asset) =>
        activity is null || !LearnerContract.HasPartAssets(activity.ModuleId)
        || JsonSerializer.Deserialize(activity.Payload, LessonJson.Default.AccordionData) is not { } data ? activity
        : activity with { Payload = JsonSerializer.SerializeToUtf8Bytes(new AccordionData(
            [.. data.Sections.Select(s => s.Attachment == asset ? s with { Attachment = null } : s.Picture == asset ? s with { Picture = null, Alt = null } : s)]), LessonJson.Default.AccordionData) };

    /// <summary>Adds a template's blocks as one change, after copying in the files the course does not have.</summary>
    public Edited InsertBlocks(BlockTemplate template, Func<Asset, string> file, Guid selected)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        var line = Line(selected).ToArray();
        if (template.Nodes.Length == 0) return Edited.Refused("There is nothing to paste.");
        var inside = template.Nodes.Select(n => n.Id).ToHashSet();
        var kind = template.Nodes[0].Kind;
        // Where this kind of part can go, from what is selected.
        var page = line.FirstOrDefault(n => n.Kind == NodeKind.Page);
        var article = line.FirstOrDefault(n => n.Kind == NodeKind.Article)
            ?? (page is null ? null : Children(page.Id).LastOrDefault());
        var parent = kind switch
        {
            NodeKind.Block => article?.Id,
            NodeKind.Article => page?.Id,
            NodeKind.Component => (line.FirstOrDefault(n => n.Kind == NodeKind.Block)
                ?? (article is null ? null : Children(article.Id).LastOrDefault()))?.Id,
            _ => line.FirstOrDefault(n => n.Kind == NodeKind.Group)?.Id ?? course.Header.Id,
        };
        if (parent is not { } into) return Edited.Refused("Select where it should go first.");
        var assets = new Dictionary<Guid, Guid>();
        foreach (var asset in template.Assets)
        {
            var stored = Import(file(asset));
            if (stored.Node is not { } id) return stored;
            assets[asset.Id] = id;
        }
        var ids = template.Nodes.ToDictionary(n => n.Id, _ => Guid.NewGuid());
        var siblings = Children(into);
        var after = line.FirstOrDefault(n => siblings.Any(s => s.Id == n.Id));
        var at = after is null ? siblings.Length : Array.FindIndex(siblings, n => n.Id == after.Id) + 1;
        // The place of a part among those it was saved with.
        var places = template.Nodes.GroupBy(n => n.ParentId)
            .SelectMany(g => g.Select((n, i) => (n.Id, i))).ToDictionary(x => x.Id, x => x.i);
        var changes = new List<NodeEdit>();
        Guid? first = null;
        var named = ids.Concat(assets).ToDictionary();
        foreach (var node in template.Nodes)
        {
            var root = !inside.Contains(node.ParentId);
            var copy = node with
            {
                Id = ids[node.Id],
                ParentId = root ? into : ids[node.ParentId],
                Links = [.. node.Links.Select(link => ids[link])],
                Prerequisites = [.. node.Prerequisites.Select(wanted => ids[wanted])],
                AssetIds = [.. node.AssetIds.Select(asset => assets[asset])],
                Activity = MarkdownReferences.Remap(node.Activity, named),
            };
            changes.Add(new InsertNode(copy, root ? at++ : places[node.Id]));
            first ??= copy.Id;
        }
        return Apply(first!.Value, [.. changes]);
    }
}
