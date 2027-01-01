using Goo;
using Goo.Widgets;

// The course catalog: every course this device knows, with what is noted about each.
internal sealed partial class Workspace
{
    private bool cataloguing;
    private string catalogQuery = "";
    private string catalogFilter = "All";
    private string catalogOpen = "";

    // It belongs to no course, so only this device's block and safe mode take it away.
    private bool CatalogAllowed => !launcher.Modules.SafeMode
        && !launcher.Modules.Device.Rules.Denied.Contains(DesktopModules.Catalog);

    private void ShowCatalog(bool open)
    {
        cataloguing = open;
        catalogOpen = "";
        launcher.Say("");
        if (open) launcher.Catalog.Rebuild();
        Rebuild();
    }

    private Blob CatalogPage()
    {
        var rows = CatalogRows();
        if (launcher.Message.Length > 0) rows.Insert(0, new Banner(launcher.Message, Tone.Info));
        return Page("Course catalog", () => ShowCatalog(false), rows);
    }

    private List<Blob> CatalogRows()
    {
        var catalog = launcher.Catalog;
        var rows = new List<Blob>();
        if (catalog.Damaged)
            rows.Add(new Banner("The catalog file of this device is damaged. It is left as it is and nothing is saved.", Tone.Warning));
        rows.Add(Hint("Courses you open are listed here. Notes stay on this device and are never published."));
        rows.Add(Buttons("catalog-actions",
            new ActionButton("Add a folder of courses…", () => Run(async () =>
            {
                if (await launcher.ChooseFolderAsync("Choose a folder that holds courses") is { } folder)
                    launcher.Say($"Added {catalog.Add(folder)} courses.");
            }), ButtonVariant.Outline),
            new ActionButton("Read the courses again", () => Do(() => { catalog.Rebuild(); Rebuild(); }), ButtonVariant.Outline)));
        rows.Add(new TextField(catalogQuery, text => { catalogQuery = text; Rebuild(); }, "Title, owner, language or tag")
            { Label = "Search courses", AccessibilityName = "Search courses" });
        rows.Add(Buttons("catalog-filters", [.. CourseCatalog.Statuses.Prepend("All").Append("Overdue").Append("Missing")
            .Select(name => (Blob)new ActionButton(name, () => { catalogFilter = name; Rebuild(); },
                name == catalogFilter ? ButtonVariant.Primary : ButtonVariant.Outline)
            { AccessibilityName = $"Show {name} courses", Key = name, Pressed = name == catalogFilter })]));

        var wanted = catalogQuery.Trim();
        bool Holds(string text) => text.Contains(wanted, StringComparison.CurrentCultureIgnoreCase);
        var all = catalog.Entries;
        var found = all.Where(e => catalogFilter switch
            {
                "All" => true,
                "Overdue" => catalog.Overdue(e),
                "Missing" => e.Missing,
                var status => e.Status == status,
            } && (wanted.Length == 0 || Holds(e.Title) || Holds(e.Owner) || Holds(e.Language) || e.Tags.Any(Holds))).ToArray();
        var overdue = all.Count(catalog.Overdue);
        rows.Add(Line($"{found.Length} of {all.Length} courses.{(overdue > 0 ? $" {overdue} overdue for review." : "")}"));
        foreach (var entry in found) rows.Add(CatalogCard(entry));
        return rows;
    }

    private Blob CatalogCard(CatalogEntry entry)
    {
        var catalog = launcher.Catalog;
        var name = entry.Title.Length > 0 ? entry.Title : Path.GetFileNameWithoutExtension(entry.Folder);
        var facts = new[]
        {
            entry.Status, entry.Owner, entry.Language, string.Join(", ", entry.Tags),
            entry.ReviewBy.Length == 0 ? "" : $"{(catalog.Overdue(entry) ? "Review overdue since" : "Review by")} {entry.ReviewBy}",
            entry.Lessons == 1 ? "1 lesson" : $"{entry.Lessons} lessons",
        }.Where(f => f.Length > 0);
        var rows = new List<Blob> { Heading(name, 16), Hint(string.Join(" · ", facts)), Hint(entry.Folder) };
        if (entry.Missing) rows.Add(new Banner("Folder not found. It may have moved, or its drive is not connected.", Tone.Warning));
        rows.Add(Buttons($"catalog-row-{entry.Folder}",
            new ActionButton("Open", () => OpenFromCatalog(entry), ButtonVariant.Outline)
                { AccessibilityName = $"Open course {name}", Disabled = entry.Missing },
            new ActionButton(catalogOpen == entry.Folder ? "Close notes" : "Notes",
                () => { catalogOpen = catalogOpen == entry.Folder ? "" : entry.Folder; Rebuild(); }, ButtonVariant.Ghost)
                { AccessibilityName = $"Notes on {name}" },
            new ActionButton("Remove from catalog", () => { catalog.Remove(entry.Folder); Rebuild(); }, ButtonVariant.Ghost)
                { AccessibilityName = $"Remove {name} from the catalog" }));
        if (catalogOpen == entry.Folder)
        {
            // Each field is written as it is typed, against what is stored now.
            void Note(Func<CatalogEntry, CatalogEntry> change)
            {
                if (catalog.Entries.FirstOrDefault(e => e.Folder == entry.Folder) is { } now) catalog.Note(change(now));
            }
            Blob Field(string label, string value, Func<CatalogEntry, string, CatalogEntry> with, string placeholder = "") =>
                new TextField(value, text => Note(e => with(e, text)), placeholder)
                    { Key = $"{label}-{entry.Folder}", Label = label, AccessibilityName = $"{label} of {name}", MaxLength = 200 };
            rows.Add(Field("Owner", entry.Owner, (e, text) => e with { Owner = text }));
            rows.Add(Field("Language", entry.Language, (e, text) => e with { Language = text }, "for example en or ar"));
            rows.Add(Field("Tags", string.Join(", ", entry.Tags), (e, text) => e with
                { Tags = [.. text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)] }, "separated by commas"));
            rows.Add(Field("Review date", entry.ReviewBy, (e, text) => e with { ReviewBy = text.Trim() }, "yyyy-mm-dd"));
            if (entry.ReviewBy.Length > 0 && CourseCatalog.Date(entry.ReviewBy) is null)
                rows.Add(Hint("Write the review date as yyyy-mm-dd."));
            rows.Add(Buttons($"status-{entry.Folder}", [.. CourseCatalog.Statuses.Select(status =>
                (Blob)new ActionButton(status, () => { Note(e => e with { Status = status }); Rebuild(); },
                    status == entry.Status ? ButtonVariant.Primary : ButtonVariant.Outline)
                { AccessibilityName = $"Mark {name} {status}", Key = status, Pressed = status == entry.Status })]));
        }
        return new Column([.. rows]) { Key = entry.Folder, Gap = 6, FlexShrink = 0, Padding = 12, BorderRadius = 8, BackgroundColor = Paper };
    }

    private void OpenFromCatalog(CatalogEntry entry) => Do(() =>
    {
        if (!Apply()) return;
        CloseTool(rebuild: false);
        cataloguing = false;
        launcher.OpenRecent(new(entry.Folder, default));
    });
}
