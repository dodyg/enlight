using Goo;

namespace Enlight.Tests.D02;

// The writing area after the editor was away.
[NotInParallel]
public sealed class ReturnTests : HeadlessEditor
{
    private void Command(string name)
    {
        Press(Key.K, KeyModifiers.Primary);
        host!.TypeText(name);
        Frame();
        Press(Key.Enter);
    }

    [Test]
    public void A_message_that_goes_away_leaves_the_writing_area_in_use()
    {
        Open();
        SelectText();
        Click(AccessibilityRole.TextEditor, "Text");
        Press(Key.A, KeyModifiers.Primary);
        host!.TypeText("<b>x</b>");
        Wait(() => StoredText() == "<b>x</b>");
        Press(Key.A, KeyModifiers.Primary);
        host!.TypeText("Plain");
        Wait(() => StoredText() == "Plain");
    }

    [Test]
    public void The_writing_area_stays_in_use_when_the_layout_changes()
    {
        Open();
        SelectText();
        Click(AccessibilityRole.Button, "Focus");
        Press(Key.Escape);
        Command("Search and replace");
        Click(AccessibilityRole.Button, "Back to editor  (Esc)");
        Click(AccessibilityRole.Button, "Undo");
        Click(AccessibilityRole.Button, "Focus");
        Click(AccessibilityRole.TextEditor, "Text");
        Press(Key.A, KeyModifiers.Primary);
        host!.TypeText("After");
        Wait(() => StoredText() == "After");
        Press(Key.Escape);
        Click(AccessibilityRole.TextEditor, "Text");
        Press(Key.A, KeyModifiers.Primary);
        host!.TypeText("Later");
        Wait(() => StoredText() == "Later");
    }

    [Test]
    [Arguments("Search and replace")]
    [Arguments("Course Health")]
    [Arguments("Media library")]
    public void The_text_can_be_written_after_another_page(string page)
    {
        Open();
        SelectText();
        Command(page);
        Click(AccessibilityRole.Button, "Back to editor  (Esc)");
        Click(AccessibilityRole.TextEditor, "Text");
        Press(Key.A, KeyModifiers.Primary);
        host!.TypeText("After");
        Wait(() => StoredText() == "After");
    }
}
