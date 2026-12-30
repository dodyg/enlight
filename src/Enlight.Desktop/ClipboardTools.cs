using Goo;
using Goo.Widgets;

// Copying a part of one course into another (AUTH05). What is copied is kept on this device until the next copy.
internal sealed partial class Workspace
{
    private void CopyToClipboard()
    {
        if (!Tools.Active(DesktopModules.Clipboard) || shown is not { } desk || !Apply()) return;
        if (desk.Find(selected) is not { } node) { launcher.Say("Select a lesson, section, block or activity to copy."); return; }
        try
        {
            foreach (var old in launcher.Clipboard.List()) launcher.Clipboard.Delete(old);
            var kept = launcher.Clipboard.Keep(desk, [node], node.Title);
            launcher.Say($"Copied “{node.Title}”, {kept.Nodes.Length} parts. Open a course and paste.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            launcher.Say($"Not copied: {error.Message}");
        }
        Rebuild();
    }

    private void ShowPaste()
    {
        if (!Tools.Active(DesktopModules.Clipboard) || !Apply()) return;
        var at = selected;
        OpenTool(new("Paste from the course clipboard", desk =>
        {
            if (launcher.Clipboard.List() is not [var held, ..]) return [Hint("The clipboard is empty.")];
            var column = new List<Blob> { Heading($"“{held.Name}”: {held.Nodes.Length} parts, {held.Assets.Length} files", 15) };
            foreach (var line in held.Preview.Take(20)) column.Add(Line(line));
            var missing = TemplateStore.Missing(desk, held);
            if (missing.Length > 0)
                column.Add(new Banner($"This course does not use {string.Join(", ", missing)}. Those activities are kept "
                    + "but cannot be shown until you turn the module on.", Tone.Warning));
            if (held.Outside.Length > 0)
                column.Add(new Banner($"Left behind, as they point outside what was copied: {string.Join("; ", held.Outside)}.",
                    Tone.Warning));
            column.Add(Hint("Files already in this course are used again. Graded marks and module trust are not copied. "
                + "One undo takes the pasted parts back; their files stay in the media library."));
            if (!desk.ReadOnly)
                column.Add(Buttons("paste", new ActionButton("Paste after the selection", () =>
                {
                    var pasted = launcher.Clipboard.Insert(desk, held, at);
                    launcher.Say(pasted.Problem ?? $"Pasted “{held.Name}”.");
                    if (pasted.Node is { } id) GoTo(id);
                    else Rebuild();
                }, ButtonVariant.Primary)));
            return column;
        }));
    }
}
