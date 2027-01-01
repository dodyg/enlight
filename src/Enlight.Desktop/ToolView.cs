using Goo;
using Goo.Widgets;

/// <summary>A full page that a tool module opens over the editor. Closing it goes back to the same selection.</summary>
internal sealed record ToolPageSpec(string Title, Func<Desk, List<Blob>> Content, Action? Closed = null);

internal sealed partial class Workspace
{
    private ToolPageSpec? tool;

    internal string? ToolOpen => tool?.Title;
    internal void RunCommand(string command) => RunTool(command);

    private void OpenTool(ToolPageSpec page)
    {
        if (!Apply()) return;
        CloseTool(rebuild: false);
        tool = page;
        launcher.Say("");
        ShowPreview(0);
        Rebuild();
    }

    private void CloseTool(bool rebuild = true)
    {
        var closing = tool;
        tool = null;
        closing?.Closed?.Invoke();
        if (!rebuild) return;
        ShowPreview(shown is null ? 0 : 1);
        Reload();
        Render();
        Rebuild();
    }

    private void ExportHandout(bool instructor) => Run(async () =>
    {
        if (shown is not { } desk || !Apply()) return;
        var name = $"{desk.Name}{(instructor ? " instructor" : " handout")}.pdf";
        if (await launcher.ChooseSaveAsync("Save the handout", name) is not { } path) return;
        try
        {
            var pages = desk.WritePdf(path, launcher.Modules.EditorModules(desk), instructor);
            launcher.Say($"Saved {Path.GetFileName(path)}, {pages} pages{(instructor ? ", with answers" : ", without answers")}.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            launcher.Say($"Not saved: {error.Message}");
        }
    });

    private Blob ToolPage(Desk desk, ToolPageSpec page)
    {
        var content = page.Content(desk);
        if (launcher.Message.Length > 0) content.Insert(0, new Banner(launcher.Message, Tone.Info));
        return Page(page.Title, () => CloseTool(), content);
    }
}
