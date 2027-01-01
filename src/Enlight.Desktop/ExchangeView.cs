using Enlight.Application;
using Goo;
using Goo.Widgets;

// Markdown import and export: an import is shown in full before it changes anything.
internal sealed partial class Workspace
{
    private ImportPlan? importing;

    private void ImportMarkdown(bool folder) => Run(async () =>
    {
        var chosen = folder
            ? await launcher.ChooseFolderAsync("Choose a folder of Markdown files")
            : await launcher.ChooseFileAsync("Choose a Markdown document", "Markdown", "md");
        if (chosen is null) return;
        try { ShowImport(MarkdownExchange.Read(chosen)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            launcher.Say(error.Message);
            Rebuild();
        }
    });

    private void ShowImport(ImportPlan? plan)
    {
        if (plan is not null && !Apply()) return;
        importing = plan;
        launcher.Say("");
        ShowPreview(plan is null && shown is not null ? 1 : 0);
        Reload();
        Render();
        Rebuild();
        if (plan is null) FocusSelected();
    }

    private void ConfirmImport(ImportPlan plan)
    {
        if (shown is not { } desk) return;
        var result = desk.ImportMarkdown(plan);
        if (result.Problem is { } problem)
        {
            launcher.Say(problem);
            Rebuild();
            return;
        }
        importing = null;
        ShowPreview(1);
        Change(() => result, $"Imported {plan.Lessons.Length} lesson(s). One undo removes them.");
        Render();
        Rebuild();
        FocusSelected();
    }

    private void ExportMarkdown() => Run(async () =>
    {
        if (shown is null || !Apply()) return;
        if (await launcher.ChooseFolderAsync("Choose a folder for the Markdown") is not { } folder) return;
        if (shown is not { } desk) return;
        try
        {
            var (file, notes) = desk.ExportMarkdown(folder);
            launcher.Say($"Wrote {file}." + (notes.Length == 0 ? "" : " Not all of the course: "
                + string.Join(" ", notes.Take(6)) + (notes.Length > 6 ? $" And {notes.Length - 6} more." : "")));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            launcher.Say($"Not exported: {error.Message}");
        }
        Rebuild();
    });

    private Blob ImportPage(ImportPlan plan)
    {
        var column = new List<Blob>();
        if (launcher.Message.Length > 0) column.Add(new Banner(launcher.Message, Tone.Info));
        column.Add(Hint("These lessons are added after the ones in the course. The course keeps its title"
            + (plan.Title.Length > 0 ? $"; the document is called “{plan.Title}”." : ".")));
        if (plan.Notes.Length > 0)
            column.Add(new Banner(string.Join("\n", plan.Notes.Take(20))
                + (plan.Notes.Length > 20 ? $"\nAnd {plan.Notes.Length - 20} more." : ""), Tone.Warning));
        column.Add(Heading($"{plan.Lessons.Length} lesson(s), {plan.Images.Length} image(s)", 15));
        foreach (var (lesson, i) in plan.Lessons.Take(50).Select((l, i) => (l, i)))
        {
            column.Add(new Text(lesson.Title) { Key = $"lesson-{i}", FontWeight = 600 });
            foreach (var (article, a) in lesson.Articles.Select((x, a) => (x, a)))
                column.Add(new Text($"    {article.Title}: {article.Blocks.Count} block(s)")
                    { Key = $"article-{i}-{a}", Color = Slate });
        }
        foreach (var (image, i) in plan.Images.Take(50).Select((p, i) => (p, i)))
            column.Add(new Text(Path.GetFileName(image)) { Key = $"image-{i}", Color = Slate });
        column.Add(Buttons("import",
            new ActionButton("Import", () => ConfirmImport(plan), ButtonVariant.Primary),
            new ActionButton("Cancel import", () => ShowImport(null), ButtonVariant.Outline)));
        return Page("Import Markdown", () => ShowImport(null), column);
    }
}
