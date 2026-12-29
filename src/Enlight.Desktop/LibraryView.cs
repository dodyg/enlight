using Enlight.Contracts;
using Goo;
using Goo.Widgets;

// The library page: the course's media and the block templates of this device.
internal sealed partial class Workspace
{
    private const string MediaFiles = "png;jpg;jpeg;webp;mp3;wav;mp4;vtt;txt";

    private bool browsing;
    private string libraryQuery = "";
    private string templateName = "";

    private void ShowLibrary(bool open)
    {
        if (open && !Apply()) return;
        browsing = open;
        asked = null;
        libraryQuery = "";
        templateName = Selected?.Title ?? "";
        launcher.Say("");
        ShowPreview(!open && shown is not null ? 1 : 0);
        Reload();
        Render();
        Rebuild();
        if (!open) FocusSelected();
    }

    // Chooses a file and hands it on. Cancelling the chooser changes nothing.
    private void Choose(string title, string extensions, Action<string> use) => Run(async () =>
    {
        if (await launcher.ChooseFileAsync(title, "Media", extensions) is { } file) use(file);
    });

    private void InsertFile(string kind, string extensions) =>
        Choose($"Choose {kind} to insert", extensions, path => Act(desk =>
        {
            var stored = desk.Import(path);
            return stored.Node is { } asset
                ? desk.InsertMedia(asset, selected, Path.GetFileNameWithoutExtension(path)) : stored;
        }));

    private void ChooseCaptions() => Choose("Choose a caption file", "vtt", path => Act(desk =>
    {
        var component = selected;
        var stored = desk.Import(path);
        return stored.Node is { } asset ? desk.SetCaptions(component, asset) : stored;
    }));

    // Says what happened. The selection moves only when the change made or restored a node.
    private void Change(Func<Edited> change, string done = "") => Do(() =>
    {
        var result = change();
        if (result.Node is { } node && shown?.Find(node) is not null) selected = node;
        launcher.Say(result.Problem ?? done);
        Reload();
        foreach (var above in shown!.Line(selected).Skip(1)) expanded.Add(above.Id);
    });

    private void Ask(string question, Action confirm)
    {
        asked = (question, confirm);
        Rebuild();
    }

    private Blob LibraryPage(Desk desk)
    {
        var column = new List<Blob>
        {
            new Text("Library") { FontSize = 25 },
            new ActionButton("Back (Esc)", () => ShowLibrary(false), ButtonVariant.Outline),
        };
        if (launcher.Message.Length > 0) column.Add(new Banner(launcher.Message, Tone.Info));
        if (asked is { } pending)
        {
            column.Add(new Banner(pending.Text, Tone.Warning));
            column.Add(Buttons("asked",
                new ActionButton("Confirm", () => { asked = null; Do(pending.Confirm); }, ButtonVariant.Primary),
                new ActionButton("Cancel", () => { asked = null; Rebuild(); }, ButtonVariant.Outline)));
        }
        column.Add(new TextField(libraryQuery, text => { libraryQuery = text; Rebuild(); }, "Search")
            { Label = "Search the library", AccessibilityName = "Search the library" });
        TemplateRows(column, desk);
        MediaRows(column, desk);
        return new Column(new Column([.. column]) { Gap = 10, Padding = 24, Width = 640, FlexShrink = 0 })
        {
            FlexGrow = 1, OverflowY = Overflow.Scroll, AlignItems = AlignItems.Center,
            OnKeyDown = key =>
            {
                if (key.IsComposing || key.Key != Goo.Key.Escape) return false;
                ShowLibrary(false);
                return true;
            },
        };
    }

    private void TemplateRows(List<Blob> column, Desk desk)
    {
        var store = launcher.Templates;
        column.Add(new Text("Block templates") { FontSize = 18 });
        if (Selected is { Kind: NodeKind.Block or NodeKind.Article } chosen)
        {
            column.Add(new TextField(templateName, text => templateName = text, "Template name")
                { Label = "Template name", AccessibilityName = "Template name", MaxLength = 80 });
            column.Add(Buttons("save-template", new ActionButton($"Save “{chosen.Title}” as a template", () => Do(() =>
            {
                if (!Desk.UsableTitle(templateName)) { launcher.Say("Enter a template name."); return; }
                var saved = store.Save(desk, selected, templateName);
                launcher.Say(saved.Outside.Length == 0 ? "Saved."
                    : $"Saved without references that point outside it: {string.Join(", ", saved.Outside)}.");
            }), ButtonVariant.Outline)));
        }
        else column.Add(new Text("Select a block or an article in the outline to save it here.") { FontSize = 13 });

        var found = store.List(libraryQuery);
        if (found.Length == 0) column.Add(new Text("No template is saved or matches."));
        foreach (var template in found)
        {
            column.Add(new Text(template.Name) { FontSize = 16 });
            column.AddRange(template.Preview.Select(line => (Blob)new Text(line) { FontSize = 13 }));
            if (template.Outside.Length > 0)
                column.Add(new Text($"To repair after inserting: {string.Join(", ", template.Outside)}") { FontSize = 13 });
            var missing = TemplateStore.Missing(desk, template);
            if (missing.Length > 0)
                column.Add(new Text($"This course cannot show: {string.Join(", ", missing)}") { FontSize = 13 });
            void Insert() => Change(() => store.Insert(desk, template, selected), $"Inserted {template.Name}.");
            column.Add(Buttons(template.Id.ToString(),
                new ActionButton("Insert", () =>
                {
                    if (missing.Length == 0) Insert();
                    else Ask($"{string.Join(", ", missing)} is missing here, so the lesson will not preview. " +
                        "Insert anyway, keeping the content?", Insert);
                }, ButtonVariant.Outline) { AccessibilityName = $"Insert {template.Name}", Disabled = desk.ReadOnly },
                new ActionButton("Delete", () => Ask($"Delete the template {template.Name}? Courses keep their copies.",
                    () => store.Delete(template)), ButtonVariant.Ghost) { AccessibilityName = $"Delete {template.Name}" }));
        }
    }

    private void MediaRows(List<Blob> column, Desk desk)
    {
        column.Add(new Text("Media") { FontSize = 18 });
        if (!desk.ReadOnly)
            column.Add(Buttons("import", new ActionButton("Add a file",
                () => Choose("Add a file to the library", MediaFiles, path => Change(() => desk.Import(path), "Added.")),
                ButtonVariant.Primary)));
        var found = desk.Media.Where(item => $"{item.Kind} {item.Name}"
            .Contains(libraryQuery, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (found.Length == 0) column.Add(new Text("No file is in the library or matches."));
        foreach (var item in found)
        {
            var lessons = string.Join(", ", desk.LessonsShowing(item.Asset.Id).Select(p => p.Title));
            column.Add(new Text($"{item.Kind}: {item.Name}") { FontSize = 16 });
            column.Add(new Text(item.Uses.Length == 0 ? "Not used."
                : $"Used {item.Uses.Length} time{(item.Uses.Length == 1 ? "" : "s")}, on {lessons}.") { FontSize = 13 });
            if (desk.ReadOnly) continue;
            var id = item.Asset.Id;
            var actions = new List<Blob>();
            if (Desk.ModuleFor(item.Asset.MediaType) is not null)
                actions.Add(new ActionButton("Insert", () => Change(() => desk.InsertMedia(id, selected, item.Name),
                    "Inserted."), ButtonVariant.Outline) { AccessibilityName = $"Insert {item.Name}" });
            if (item.Asset.MediaType == "text/vtt"
                && Selected?.Activity?.ModuleId is LearnerContract.AudioModule or LearnerContract.VideoModule)
                actions.Add(new ActionButton("Use as captions",
                    () => Change(() => desk.SetCaptions(selected, id), "Captions set."), ButtonVariant.Outline));
            actions.Add(new ActionButton("Replace", () => Choose($"Replace {item.Name} everywhere it is used",
                    MediaFiles, path => Change(() => desk.Replace(id, path), "Replaced everywhere it is used.")),
                ButtonVariant.Outline) { AccessibilityName = $"Replace {item.Name}" });
            actions.Add(new ActionButton("Remove", () =>
            {
                if (item.Uses.Length == 0) Change(() => desk.RemoveMedia(id, false), "Removed.");
                else Ask($"{item.Name} is shown on {lessons}. Unlink it? A component with nothing else to show is " +
                    "removed; Undo brings both back.", () => Change(() => desk.RemoveMedia(id, true), "Removed."));
            }, ButtonVariant.Ghost) { AccessibilityName = $"Remove {item.Name}" });
            column.Add(Buttons(id.ToString(), [.. actions]));
        }
    }
}
