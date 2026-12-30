using Goo;

namespace Enlight.Tests.QA02;

[NotInParallel]
public sealed class ReviewTests : HeadlessEditor
{
    [Test]
    public void Skipped_headings_and_vague_links_are_found_and_a_manual_check_is_kept()
    {
        Open(height: 2000);
        SelectText();
        var text = Desk.Children(Block.Id)[0];
        Press(Key.Down);
        Frame();
        var fields = Desk.FieldsOf(text) with
        {
            Text = "## One\n\n#### Three\n\n[click here](https://example.com) and `[here](x)`.\n\n[The site rules](https://example.com)",
        };
        Desk.Type(Desk.Compose(text, fields).Node!);
        Must(Desk.Save(), "Saved.");
        var found = Desk.Accessibility(Desk.Course).Where(i => i.Node == text.Id).Select(i => i.Message).ToArray();
        Must(found.Length == 2 && found[0].Contains("Three") && found[1].Contains("click here"), string.Join(' ', found));

        Press(Key.K, KeyModifiers.Primary);
        Frame();
        host!.TypeText("Accessibility review");
        Press(Key.Enter);
        Wait(() => Has(AccessibilityRole.Checkbox, "Keyboard: every activity works with Tab, Shift+Tab, Enter, Space and arrows, in a sensible order"));
        Click(AccessibilityRole.Checkbox, "Keyboard: every activity works with Tab, Shift+Tab, Enter, Space and arrows, in a sensible order");
        var kept = File.ReadAllLines(Path.Combine(Desk.Folder, "accessibility.txt"));
        Must(kept is [var line] && line.StartsWith("keyboard ", StringComparison.Ordinal), string.Join('|', kept));
    }
}
