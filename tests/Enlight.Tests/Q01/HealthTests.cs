using Enlight.Contracts;
using Enlight.Storage;
using Goo;

namespace Enlight.Tests.Q01;

// Course Health in the workspace.
[NotInParallel]
public sealed class HealthTests : HeadlessEditor
{
    [Test]
    public void Problems_are_listed_lead_to_the_item_and_go_once_it_is_put_right()
    {
        Open(prepare: folder =>
        {
            using var project = Project.Open(folder);
            var course = project.Session.Snapshot();
            var node = course.Nodes.First(n => n.Activity is { ModuleId: Templates.TextModule });
            var broken = node with { Activity = Templates.Text("<b>bold</b>") };
            Must(project.Session.Execute(new(course.Header.Id, course.Header.Revision, [new EditNode(broken)]))
                == Rejection.None, "The text is in place.");
            project.Save();
        });
        Press(Key.K, KeyModifiers.Primary);
        host!.TypeText("Course Health");
        Frame();
        Press(Key.Enter);
        Wait(() => Has(AccessibilityRole.Button, "Go to item 1"));

        Click(AccessibilityRole.Button, "Go to item 1");
        Must(Has(AccessibilityRole.TextEditor, "Text"), "The editor shows the text.");
        Click(AccessibilityRole.TextEditor, "Text");
        Press(Key.A, KeyModifiers.Primary);
        host!.TypeText("Plain words");
        Wait(() => StoredText() == "Plain words");

        Press(Key.K, KeyModifiers.Primary);
        host!.TypeText("Course Health");
        Frame();
        Press(Key.Enter);
        Wait(() => Has(AccessibilityRole.Button, "Check again"));
        Must(!Has(AccessibilityRole.Button, "Go to item 1"), "The warning is gone.");
    }
}
