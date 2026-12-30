using Enlight.Contracts;
using Goo;

namespace Enlight.Tests.U01;

[NotInParallel]
public sealed class WorkspaceTests : HeadlessEditor
{
    [Test]
    public void Modes_hide_panes_and_keep_the_editor()
    {
        Open();
        SelectText();
        var title = Lesson.Title;
        Must(preview.Visible, "Split shows the preview.");

        Click(AccessibilityRole.Button, "Focus");
        Must(!preview.Visible && !Has(AccessibilityRole.Button, $"Lesson 1, {title}"), "Focus shows the editor alone.");
        Press(Key.Escape);
        Must(preview.Visible && Has(AccessibilityRole.Button, $"Lesson 1, {title}"), "Escape returns from Focus.");

        Click(AccessibilityRole.Button, "Preview");
        Must(preview.Visible && !Has(AccessibilityRole.TextEditor, "Text"), "Preview shows the learner view alone.");
        Click(AccessibilityRole.Button, "Back to editing");
        Must(Has(AccessibilityRole.TextEditor, "Text"), "The same item is still being edited.");

        Click(AccessibilityRole.Button, "Edit");
        Must(!preview.Visible && Has(AccessibilityRole.TextEditor, "Text"), "Edit hides the preview.");
    }

    [Test]
    public void Typing_is_kept_without_apply_and_is_one_undo_step()
    {
        Open();
        SelectText();
        var before = StoredText();

        Replace(AccessibilityRole.TextEditor, "Text", "Wear the vest.");
        Must(!Has(AccessibilityRole.Button, "Apply changes"), "There is no Apply step.");
        Wait(() => StoredText() == "Wear the vest.");

        Click(AccessibilityRole.Button, "Undo");
        Must(StoredText() == before, "One undo takes back the burst of typing.");
    }

    [Test]
    public void An_invalid_title_stays_in_the_editor_until_discarded()
    {
        Open();
        var title = Lesson.Title;
        Click(AccessibilityRole.Button, $"Lesson 1, {title}");

        Replace(AccessibilityRole.TextInput, "Lesson title", "");
        Must(Has(AccessibilityRole.Button, "Discard invalid edit"), "The problem is offered for discarding.");
        Click(AccessibilityRole.Button, $"Lesson 2, {Desk.Pages[1].Title}");
        Must(Has(AccessibilityRole.Button, "Discard invalid edit"), "The selection stays until it is corrected.");

        Click(AccessibilityRole.Button, "Discard invalid edit");
        Must(!Has(AccessibilityRole.Button, "Discard invalid edit") && Lesson.Title == title, "The title is restored.");
    }

    [Test]
    public void Add_content_inserts_at_the_selection()
    {
        Open();
        SelectText();
        var count = Desk.Children(Block.Id).Length;

        Click(AccessibilityRole.Button, "Add content");
        Click(AccessibilityRole.MenuItem, "Insert question");

        var children = Desk.Children(Block.Id);
        Must(children.Length == count + 1 && children[1].Activity?.ModuleId == Templates.QuizModule,
            "A question follows the selected text.");
    }

    [Test]
    public void The_outline_menu_opens_by_keyboard_and_duplicates()
    {
        Open();
        var count = Desk.Pages.Length;
        Click(AccessibilityRole.Button, $"Lesson 1, {Lesson.Title}");

        Press(Key.F10, KeyModifiers.Shift);
        Click(AccessibilityRole.MenuItem, "Duplicate");

        Must(Desk.Pages.Length == count + 1, "The lesson was duplicated.");
    }

    [Test]
    public void Properties_and_completion_rules_start_closed()
    {
        Open();
        SelectText();
        Must(!Has(AccessibilityRole.TextInput, "Disclosure heading"), "Properties start closed.");

        Click(AccessibilityRole.Button, "Properties");
        Must(Has(AccessibilityRole.TextInput, "Disclosure heading"), "Properties open.");
        Click(AccessibilityRole.Button, "Completion rules");
        Must(Has(AccessibilityRole.Checkbox, "Required to complete"), "Completion rules open.");
    }

    [Test]
    public void A_narrow_window_shows_the_outline_for_a_moment()
    {
        Open(width: 860);
        var row = $"Lesson 1, {Lesson.Title}";
        Must(preview.Visible && !Has(AccessibilityRole.Button, row), "The outline gives way first.");

        Click(AccessibilityRole.Button, "Show outline");
        Must(preview.Visible && Has(AccessibilityRole.Button, row), "The preview stays beside the outline.");
        Click(AccessibilityRole.Button, row);
        Must(!Has(AccessibilityRole.Button, row) && Has(AccessibilityRole.TextInput, "Lesson title"),
            "Choosing a row returns to the editor.");
    }

    [Test]
    public void The_preview_detaches_and_docks()
    {
        Open();
        Click(AccessibilityRole.Button, "Detach preview");
        Must(preview.Detached && preview.Visible, "The preview is away and still shown.");

        Click(AccessibilityRole.Button, "Dock preview");
        Must(!preview.Detached && preview.Visible, "The preview is back.");

        Click(AccessibilityRole.Button, "Detach preview");
        Click(AccessibilityRole.Button, "Preview");
        Must(!preview.Detached, "Testing at full width docks the preview.");
    }
}
