using Enlight.Contracts;
using Goo;
using Goo.Widgets;

// Prerequisites, links and objectives of every lesson in one list that can be edited (LEARN01).
internal sealed partial class Workspace
{
    private Guid mapped;

    private void ShowCourseMap()
    {
        if (!Tools.Active(DesktopModules.Map) || shown is not { } open || !Apply()) return;
        mapped = open.PageOf(selected) ?? open.Pages[0].Id;
        var written = open.Objectives();
        OpenTool(new("Course map", desk =>
        {
            var column = new List<Blob>();
            var gaps = desk.CoverageGaps();
            column.Add(Heading($"{gaps.Length} gaps", 15));
            foreach (var gap in gaps.Take(20)) column.Add(Line(gap));
            column.Add(Heading("Lessons", 15));
            var pages = desk.Pages;
            string Named(IEnumerable<Guid> ids) => string.Join(", ", ids.Select(id => desk.Find(id)?.Title ?? "?"));
            foreach (var page in pages)
            {
                var after = pages.Where(p => p.Prerequisites.Contains(page.Id)).Select(p => p.Id).ToArray();
                var links = desk.Course.Nodes.Where(n => desk.PageOf(n.Id) == page.Id).SelectMany(n => n.Links)
                    .Concat(page.Links).Distinct().ToArray();
                var said = page.Title
                    + (page.Prerequisites.Length > 0 ? $"  ·  waits for {Named(page.Prerequisites)}" : "")
                    + (after.Length > 0 ? $"  ·  opens {Named(after)}" : "")
                    + (links.Length > 0 ? $"  ·  links to {Named(links)}" : "");
                column.Add(new ActionButton(said, () => { mapped = page.Id; Rebuild(); },
                    page.Id == mapped ? ButtonVariant.Primary : ButtonVariant.Ghost)
                    { AccessibilityName = $"Lesson {said}", Key = page.Id.ToString(), Pressed = page.Id == mapped });
                if (page.Id != mapped) continue;
                column.Add(new TextField(written.GetValueOrDefault(page.Id, ""), v => written[page.Id] = v, "What a learner can do after it")
                    { Label = "Objective", AccessibilityName = $"Objective of {page.Title}", MaxLength = 300, Key = $"objective-{page.Id}" });
                if (desk.ReadOnly) continue;
                column.Add(Buttons($"objective-save-{page.Id}", new ActionButton("Save the objective", () =>
                {
                    desk.SetObjective(page.Id, written.GetValueOrDefault(page.Id, ""));
                    Rebuild();
                }, ButtonVariant.Outline)));
                column.Add(Hint("This lesson waits for:"));
                foreach (var other in pages.Where(p => p.Id != page.Id))
                    column.Add(new Checkbox(page.Prerequisites.Contains(other.Id), value =>
                    {
                        if (desk.SetLock(page.Id, other.Id, value).Problem is { } problem) launcher.Say(problem);
                        else launcher.Say("");
                        Rebuild();
                    }, other.Title) { Key = $"map-{page.Id}-{other.Id}" });
                column.Add(Buttons($"open-{page.Id}", new ActionButton("Open in the editor", () => GoTo(page.Id), ButtonVariant.Ghost)));
            }
            return column;
        }));
    }
}
