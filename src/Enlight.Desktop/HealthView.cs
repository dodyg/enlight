using Enlight.Application;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Goo;
using Goo.Widgets;

/// <summary>One thing to look at, and the field where it is put right.</summary>
internal sealed record HealthItem(FindingSeverity Severity, Guid? Node, string Field, string Message, string Repair);

// Course Health: what the course rules, the review for accessibility and the publishing check say, in one
// place. It only reports. Publishing runs its own checks whether or not this module is on.
internal sealed partial class Workspace
{
    private bool examining;
    // What the publishing check said of one revision.
    private (long Revision, HealthItem[] Items) checkedHealth = (-1, []);

    private void ShowHealth(bool open)
    {
        if (open && (!Tools.Active(DesktopModules.Health) || !Apply())) return;
        examining = open;
        checkedHealth = (-1, []);
        launcher.Say("");
        ShowPreview(!open && shown is not null ? 1 : 0);
        if (open) Recall();
        Reload();
        Render();
        Rebuild();
        if (!open) FocusSelected();
        else CheckHealth();
    }

    // The same check as before publishing, for the chosen target.
    private void CheckHealth() => Run(async () =>
    {
        if (shown is not { } desk) return;
        var revision = desk.Course.Header.Revision;
        var preset = ChosenTarget;
        string[] editions = [.. chosenEditions.Where(id => Tools.Active(id) && preset.Editions.Contains(id))];
        var taken = await desk.FreezeAsync(PlayerFolder, course => launcher.Modules.CheckAsync(desk, course),
            launcher.Modules.PlayerModules(desk));
        if (!examining || shown != desk) return;
        var reviewed = launcher.Publishing.Prepare(taken, launcher.Modules.CoursePins(desk), preset, editions);
        checkedHealth = (revision, [.. reviewed.Findings.Concat(reviewed.Editions.SelectMany(e => e.Findings))
            .Select(f => new HealthItem(f.Severity, f.NodeId, "", f.Message, f.Repair))]);
        Rebuild();

    });

    private static HealthItem[] Examine(Desk desk)
    {
        var course = desk.Course;
        var items = new List<HealthItem>(desk.Findings.Select(f =>
            new HealthItem(FindingSeverity.Error, f.Node, "", f.Message, "Change the item or the rule that names it.")));
        foreach (var asset in course.Assets.Where(a => !File.Exists(Path.Combine(desk.Folder, a.RelativePath))))
        {
            var use = course.Nodes.FirstOrDefault(n => n.AssetIds.Contains(asset.Id));
            items.Add(new(FindingSeverity.Error, use?.Id, "",
                $"A file of the course is missing{(use is null ? "" : $" from “{use.Title}”")}.",
                "Replace it in the Media library."));
        }
        items.AddRange(Desk.Accessibility(course).Select(i => new HealthItem(FindingSeverity.Warning, i.Node,
            i.Field.ToString(), i.Message, "Add it in the editor.")));
        foreach (var node in course.Nodes.Where(n => n.Activity is
                     { ModuleId: Templates.TextModule, SchemaVersion: MarkdownTextData.Schema }))
        {
            var fields = Desk.FieldsOf(node);
            foreach (var (text, field) in new[] { (fields.Text, "Text"), (fields.Detail, "Detail") })
                // What blocks publishing is among the course rules already.
                items.AddRange(EnlightMarkdown.Parse(text).Diagnostics.Where(d => !d.Blocks).Select(d =>
                    new HealthItem(FindingSeverity.Warning, node.Id, field,
                        $"“{node.Title}”, line {d.Line}: {d.Message}", "Change the text on that line.")));
        }
        return [.. items];
    }

    private void GoToHealth(HealthItem item)
    {
        if (item.Node is not { } node) return;
        (examining, reviewing) = (false, false);
        ShowPreview(1);
        if (mode == ViewMode.Preview) ChangeMode(ViewMode.Edit);
        Select(node, focus: false);
        if (item.Field is "Description" or "Captions" or "Transcript" or "Detail") propertiesOpen = true;
        Render();
        Rebuild();
        if (item.Field == "Description") FocusWhenShown(descriptionBox);
        else if (item.Field == "Text") FocusWhenShown(primaryBox);
        else if (item.Field == "Heading") FocusWhenShown(titleBox);
        else FocusSelected();
    }

    private Blob HealthPage(Desk desk)
    {
        var column = new List<Blob>();
        if (launcher.Message.Length > 0) column.Add(new Banner(launcher.Message, Tone.Info));
        var items = Examine(desk).ToList();
        var checkedNow = checkedHealth.Revision == desk.Course.Header.Revision;
        if (checkedNow)
            items.AddRange(checkedHealth.Items.Where(c => !items.Any(i => i.Node == c.Node && i.Message == c.Message)));
        items = [.. items.DistinctBy(i => (i.Node, i.Message))];
        column.Add(Buttons("health-check",
            new ActionButton("Check again", CheckHealth, ButtonVariant.Outline)));
        column.Add(Hint(checkedNow ? $"Includes the publishing check for {ChosenTarget.Name}."
            : "The publishing check has not finished for this revision."));
        column.Add(Heading(items.Count == 0 ? "Nothing to report" : $"{items.Count} to look at", 15));
        var (number, jumps) = (0, 0);
        string LessonOf(HealthItem item) => item.Node is { } id && desk.PageOf(id) is { } page
            ? desk.Find(page)!.Title : "The course";
        foreach (var severity in items.GroupBy(i => i.Severity).OrderByDescending(g => g.Key))
        {
            column.Add(Heading(severity.Key switch
            {
                FindingSeverity.Error => "Errors", FindingSeverity.Warning => "Warnings", _ => "Notes",
            }, 15));
            foreach (var lesson in severity.GroupBy(LessonOf))
            {
                column.Add(new Text(lesson.Key) { FontWeight = 600, Key = $"{severity.Key}-{lesson.Key}-{number}" });
                foreach (var item in lesson)
                {
                    number++;
                    column.Add(new Banner(item.Message, item.Severity == FindingSeverity.Information
                        ? Tone.Info : Tone.Warning) { Key = $"health-{number}" });
                    column.Add(Hint(item.Repair));
                    if (item.Node is { } node && desk.Find(node) is not null)
                        column.Add(Buttons($"health-go-{number}", new ActionButton("Go to it", () => GoToHealth(item),
                            ButtonVariant.Outline) { AccessibilityName = $"Go to item {++jumps}" }));
                }
            }
        }
        return Page("Course Health", () => ShowHealth(false), column);
    }
}
