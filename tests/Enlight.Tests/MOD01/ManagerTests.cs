namespace Enlight.Tests.MOD01;

[NotInParallel]
public sealed class ManagerTests : HeadlessEditor
{
    [Test]
    public void Modules_are_filtered_explained_and_have_help()
    {
        Open(height: 2000);
        Click(Goo.AccessibilityRole.Button, "Modules");
        Must(Has(Goo.AccessibilityRole.Button, "Details of Question banks"), "A row for each module.");
        Click(Goo.AccessibilityRole.Button, "Show Publishing modules");
        Must(!Has(Goo.AccessibilityRole.Button, "Details of Question banks") && Has(Goo.AccessibilityRole.Button, "Details of SCORM 1.2"), "Filtered.");
        Click(Goo.AccessibilityRole.Button, "Show All modules");
        Click(Goo.AccessibilityRole.Button, "Details of Question banks");
        Click(Goo.AccessibilityRole.Button, "Help for Question banks");
        Must(!Has(Goo.AccessibilityRole.Button, "Show All modules"), "Help is open.");
        Must(Workspace.HelpTopicOf("org.enlight.editor.clipboard") == "clipboard", "Mapped.");
    }
}
