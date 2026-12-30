using Goo;
using Goo.Widgets;

// Course templates: saved from the open course, used from the courses page.
internal sealed partial class Workspace
{
    private void SaveCourseTemplate()
    {
        if (shown is not { } desk || !Apply()) return;
        try
        {
            var saved = launcher.CourseTemplates.Save(desk, desk.Name);
            launcher.Say($"Saved “{saved.Name}” as a course template on this device. It is offered under New course.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            launcher.Say($"The template was not saved: {error.Message}");
        }
        Rebuild();
    }

    private Blob[] CourseTemplateList()
    {
        var templates = launcher.CourseTemplates.List();
        if (templates.Length == 0) return [];
        var list = new List<Blob> { Heading("Your course templates", 15) };
        foreach (var template in templates)
        {
            var missing = launcher.Modules.Missing(template.Modules);
            var lessons = string.Join(", ", template.Lessons.Take(6)) + (template.Lessons.Length > 6 ? "…" : "");
            var about = new List<Blob> { Heading(template.Name, 14), Hint(template.Summary), Hint(lessons) };
            if (missing.Length > 0)
                about.Add(new Banner($"Needs modules not installed here: {string.Join(", ", missing)}. "
                    + "Their content is kept, and cannot be published until they are installed.", Tone.Warning));
            about.Add(Buttons($"template-{template.Id}",
                new ActionButton("Create from template", () => Run(() => launcher.CreateAsync(template)),
                    ButtonVariant.Outline) { AccessibilityName = $"Create from template {template.Name}" },
                new ActionButton("Delete", () =>
                {
                    launcher.CourseTemplates.Delete(template);
                    Rebuild();
                }, ButtonVariant.Ghost) { AccessibilityName = $"Delete template {template.Name}" }));
            list.Add(new Column([.. about]) { Key = template.Id.ToString(), Gap = 4, FlexShrink = 0 });
        }
        return [.. list];
    }
}
