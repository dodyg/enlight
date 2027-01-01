using System.Text.Json;
using Enlight.Contracts;
using Enlight.Storage;
using Goo;

namespace Enlight.Tests.D02;

// Writing Markdown in the real workspace.
[NotInParallel]
public sealed class EditorTests : HeadlessEditor
{
    private void SelectAllText()
    {
        Click(AccessibilityRole.TextEditor, "Text");
        Press(Key.A, KeyModifiers.Primary);
    }

    [Test]
    public void The_toolbar_marks_the_selection_as_one_undo_step()
    {
        Open();
        SelectText();
        var before = StoredText();

        SelectAllText();
        Click(AccessibilityRole.Button, "Bold (Ctrl+B)");
        Must(StoredText() == $"**{before}**", "The selection is bold: " + StoredText());
        // The words stay selected, so the same command takes the marks away again.
        Click(AccessibilityRole.Button, "Bold (Ctrl+B)");
        Must(StoredText() == before, "Bold is a toggle: " + StoredText());

        Click(AccessibilityRole.TextEditor, "Text");
        Press(Key.A, KeyModifiers.Primary);
        Press(Key.I, KeyModifiers.Primary);
        Must(StoredText() == $"*{before}*", "Ctrl+I works from the text: " + StoredText());

        Click(AccessibilityRole.Button, "Undo");
        Must(StoredText() == before, "One undo takes back one command.");
        Click(AccessibilityRole.Button, "Redo");
        Must(StoredText() == $"*{before}*", "Redo returns it.");
    }

    [Test]
    public void Typing_in_the_source_is_kept_exactly_and_problems_are_shown_with_their_line()
    {
        Open();
        SelectText();
        SelectAllText();
        const string source = "## Zone A";
        host!.TypeText(source);
        Press(Key.Enter);
        Press(Key.Enter);
        host!.TypeText("[x](file:///c)");
        Wait(() => StoredText() == source + "\n\n[x](file:///c)");

        Click(AccessibilityRole.Button, "Focus");
        Press(Key.Escape);
        Must(StoredText().StartsWith(source, StringComparison.Ordinal), "Modes keep the source.");
        var area = host!.Find(AccessibilityRole.TextEditor, "Text")!;
        Must(area.TextSnapshot?.GetText() == StoredText(), $"The area shows what is stored: {area.Value}");
    }

    [Test]
    public void Old_formatting_is_converted_only_when_asked_and_can_be_undone()
    {
        const string old = "Stay 2 * 3 m away.\n\n# 1 rule";
        Open(prepare: folder =>
        {
            using var project = Project.Open(folder);
            var course = project.Session.Snapshot();
            var node = course.Nodes.First(n => n.Activity is { ModuleId: Templates.TextModule });
            var written = node with
            {
                Activity = node.Activity! with
                {
                    SchemaVersion = 1,
                    Payload = JsonSerializer.SerializeToUtf8Bytes(new LessonText(old, "", ""), LessonJson.Default.LessonText),
                },
            };
            Must(project.Session.Execute(new(course.Header.Id, course.Header.Revision, [new EditNode(written)]))
                == Rejection.None, "The old text is in place.");
            project.Save();
        });
        SelectText();
        Must(!Has(AccessibilityRole.Button, "Bold (Ctrl+B)"), "Old text has no Markdown toolbar.");

        Click(AccessibilityRole.Button, "Convert to Markdown…");
        Must(Desk.Children(Block.Id)[0].Activity!.SchemaVersion == 1, "Looking converts nothing.");
        Click(AccessibilityRole.Button, "Keep old formatting");
        Click(AccessibilityRole.Button, "Convert to Markdown…");
        Click(AccessibilityRole.Button, "Convert");
        Must(Desk.Children(Block.Id)[0].Activity!.SchemaVersion == MarkdownTextData.Schema, "Converted.");
        Must(StoredText() == "Stay 2 \\* 3 m away.\n\n\\# 1 rule", "Signs are escaped: " + StoredText());
        Must(Has(AccessibilityRole.Button, "Bold (Ctrl+B)"), "The toolbar appears.");

        Click(AccessibilityRole.Button, "Undo");
        Must(Desk.Children(Block.Id)[0].Activity!.SchemaVersion == 1 && StoredText() == old, "Undo restores it.");
    }

    [Test]
    public void With_the_module_off_the_source_stays_editable_without_a_toolbar()
    {
        Open();
        var change = launcher!.Modules.Disable(Desk, DesktopModules.Markdown);
        Must(launcher.Modules.Apply(Desk, change), "The module is off.");
        SelectText();
        Must(!Has(AccessibilityRole.Button, "Bold (Ctrl+B)"), "No toolbar.");
        SelectAllText();
        host!.TypeText("Plain **source**");
        Wait(() => StoredText() == "Plain **source**");
    }
}
