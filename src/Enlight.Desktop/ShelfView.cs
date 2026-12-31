using Goo;
using Goo.Widgets;

internal sealed partial class Workspace
{
    private string libraryTab = "", sourceName = "", credit = "", rights = "";
    private LibraryShelf? repository;
    private (ShelfEntry Entry, ImageSource Source)? shelfPreview;
    private ShelfEntry[] published = [], localEntries = [];

    private bool Sharing => libraryTab == DesktopModules.Shared;

    private void RefreshShelves()
    {
        shelfPreview = null;
        if (libraryTab == "") return;
        published = [];
        localEntries = [];
        try
        {
            localEntries = (Sharing ? launcher.Pins : launcher.Sources).Read();
            if (Sharing && repository != null)
            {
                if (!Directory.Exists(repository.Folder))
                    launcher.Say("Shared library unavailable. Pinned copies are available offline.");
                else published = repository.Read();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            launcher.Say($"Cannot refresh library. {ex.Message}");
        }
    }

    private void ShelfRows(List<Blob> column, Desk desk)
    {
        var destination = Sharing ? repository : launcher.Sources;
        var revisions = Sharing ? published : localEntries;
        int Next(string title) => checked(1 + revisions.Where(e =>
            e.Name.Equals(title.Trim(), StringComparison.OrdinalIgnoreCase)).Select(e => e.Revision).DefaultIfEmpty().Max());

        void Done(ShelfEntry entry)
        {
            libraryQuery = "";
            RefreshShelves();
            launcher.Say($"Saved {entry.Display}.");
        }

        var create = new List<Blob> { Section(Icon.Folder, Sharing ? "Team collection" : "Local collection") };
        if (Sharing)
        {
            create.Add(Hint(repository?.Folder ?? "Choose a team folder. Only pinned revisions are needed offline."));
            create.Add(Buttons("repository",
                new ActionButton("Choose folder", () => Run(async () =>
                {
                    if (await launcher.ChooseFolderAsync("Choose the shared library folder") is not { } path) return;
                    var target = Path.GetFileName(path).Equals("Enlight-library", StringComparison.OrdinalIgnoreCase)
                        ? path : Path.Combine(path, "Enlight-library");
                    Directory.CreateDirectory(target);
                    repository = new(target);
                    asked = null;
                    launcher.Say("");
                    RefreshShelves();
                }), ButtonVariant.Primary),
                new ActionButton("Refresh", () => { asked = null; RefreshShelves(); Rebuild(); }, ButtonVariant.Outline)));
        }
        if (destination != null)
        {
            create.Add(new TextField(sourceName, t => sourceName = t, "Asset name")
                { Label = "Asset name", MaxLength = 80, AccessibilityName = "Asset name" });
            create.Add(new TextField(credit, t => credit = t, "Creator and source")
                { Label = "Attribution", MaxLength = 300, AccessibilityName = "Attribution" });
            create.Add(new TextField(rights, t => rights = t, "License and restrictions")
                { Label = "Usage rights", MaxLength = 300, AccessibilityName = "Usage rights" });
            create.Add(Hint("Use only files you have permission to reuse. Include required credits in your lesson."));
            create.Add(new ActionButton("Choose licensed media", () => Choose("Choose a local stock file",
                MediaFiles + ";svg", path =>
                {
                    var name = string.IsNullOrWhiteSpace(sourceName) ? Path.GetFileNameWithoutExtension(path) : sourceName.Trim();
                    var revision = Next(name);
                    var (by, terms) = (credit, rights);
                    Ask($"Add {name} v{revision} by {by} to {destination.Folder} with rights '{terms}'?",
                        () => Done(destination.Add(name, revision, by, terms, path)));
                }), ButtonVariant.Outline));
            if (!Sharing)
            {
                create.Add(Heading("Reusable icons", 16));
                create.Add(Buttons("icons", [.. SourceIcons.Shapes.Keys.Select(icon =>
                    (Blob)new ActionButton(icon, () => Do(() =>
                        Done(destination.Add(icon, Next(icon), "Enlight", "Included icon", icon, true))),
                        ButtonVariant.Outline))]));
                create.Add(Hint("Path-only SVGs are converted to PNG. Scripts, links and external files are refused."));
            }
            else if (Tools.Active(DesktopModules.Templates))
            {
                create.Add(Heading("Publish a saved block layout", 16));
                create.Add(Hint("Save a block or article in Course library first. Use the same name for a new revision."));
                foreach (var template in launcher.Templates.List())
                {
                    var revision = Next(template.Name);
                    create.Add(new ActionButton($"Share {template.Name} v{revision}", () =>
                    {
                        var (by, terms) = (credit, rights);
                        Ask($"Share {template.Name} v{revision} by {by} under {terms}? This copies {template.Nodes.Length} nodes, " +
                            $"including their author data, and {template.Assets.Length} files to {destination.Folder}.",
                            () => Done(destination.Publish(launcher.Templates, template, revision, by, terms)));
                    }, ButtonVariant.Outline));
                }
            }
        }
        var browser = new List<Blob>();
        bool Match(ShelfEntry e) => $"{e.Name} {e.Credit} {e.License}".Contains(libraryQuery.Trim(), StringComparison.OrdinalIgnoreCase);
        void Describe(ShelfEntry entry, LibraryShelf shelf)
        {
            browser.Add(Heading(entry.Display, 16));
            browser.Add(Hint($"{entry.Credit} · {entry.License}"));
            if (entry.Template is { } layout)
            {
                browser.Add(Hint($"{layout.Nodes.Length} nodes · {entry.Files.Length} files"));
                browser.AddRange(layout.Preview.Take(4).Select(line => (Blob)Hint(line)));
                foreach (var repair in layout.Outside) browser.Add(Hint($"Repair after insertion: {repair}"));
            }
            else
            {
                var asset = entry.Files[0];
                browser.Add(Hint($"{asset.MediaType} · {asset.Sha256[..12]}"));
                if (asset.MediaType.StartsWith("image/", StringComparison.Ordinal))
                {
                    if (shelfPreview is { } image && ReferenceEquals(image.Entry, entry))
                        browser.Add(new Image(image.Source) { Width = 180, Height = 140 });
                    browser.Add(new ActionButton("Preview image", () => Do(() =>
                        shelfPreview = (entry, shelf.Preview(entry))), ButtonVariant.Ghost)
                        { AccessibilityName = $"Preview image {entry.Display}" });
                }
            }
        }
        if (Sharing && repository is { } repo)
        {
            browser.Add(Section(Icon.Shelf, "Available revisions"));
            foreach (var entry in published.Where(Match))
            {
                Describe(entry, repo);
                var existing = localEntries.FirstOrDefault(e => e.Key == entry.Key);
                if (existing != null)
                    browser.Add(Hint(existing.Digest == entry.Digest ? "Pinned" : "Conflict. Keep your pin and publish a new revision."));
                else
                {
                    var latest = localEntries.Where(e => e.Name.Equals(entry.Name, StringComparison.OrdinalIgnoreCase))
                        .MaxBy(e => e.Revision);
                    if (latest != null) browser.Add(Hint($"Latest local copy: {latest.Display}. Pinning keeps both."));
                    browser.Add(new ActionButton($"Pin {entry.Display}", () => Do(() => Done(launcher.Pins.Pin(repo, entry))),
                        ButtonVariant.Outline));
                }
            }
        }
        browser.Add(Section(Icon.Picture, Sharing ? "Pinned offline" : "Available offline"));
        if (!localEntries.Any(Match)) browser.Add(Hint("No matching local copies."));
        foreach (var entry in localEntries.Where(Match))
        {
            Describe(entry, Sharing ? launcher.Pins : launcher.Sources);
            var missing = entry.Template == null ? [] : TemplateStore.Missing(desk, entry.Template);
            if (missing.Length > 0) browser.Add(Hint($"Unavailable modules: {string.Join(", ", missing)}"));
            var verb = entry.Template == null ? "Add to course" : "Insert layout";
            browser.Add(new ActionButton(verb, () => Change(() =>
                (Sharing ? launcher.Pins : launcher.Sources).Use(desk, entry, selected), $"Added {entry.Display}."),
                ButtonVariant.Outline) { AccessibilityName = $"{verb} {entry.Display}", Disabled = desk.ReadOnly || missing.Length > 0 });
        }
        if ((destination?.Unreadable ?? 0) > 0 || Sharing && launcher.Pins.Unreadable > 0)
            browser.Add(Hint("Some revisions were unreadable. Check the library files."));
        column.Add(Pair(Panel(create), Panel(browser)));
    }
}
