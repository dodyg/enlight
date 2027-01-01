using Enlight.Contracts;
using Goo;

namespace Enlight.Tests.A03;

// Named versions of a course.
[NotInParallel]
public sealed class VersionTests : HeadlessEditor
{
    [Test]
    public void A_version_is_compared_and_restored_and_the_present_is_kept()
    {
        Open();
        var lessons = Desk.Course.Nodes.Count(n => n.Kind == NodeKind.Page);
        var id = Desk.Course.Header.Id;
        var assessment = Desk.Course.Assessment!;
        Press(Key.K, KeyModifiers.Primary);
        host!.TypeText("Version history");
        Frame();
        Press(Key.Enter);
        Click(AccessibilityRole.TextInput, "Version name");
        host!.TypeText("Approved");
        Frame();
        Click(AccessibilityRole.Button, "Save version");
        var saved = CourseVersions.List(Desk).Single();
        Must(saved.Name == "Approved", "It is named.");

        // Take away the lesson that holds the graded question.
        var graded = Desk.PageOf(assessment.Questions[0])!.Value;
        Must(Desk.Delete(graded).Problem is null, "The lesson is removed.");
        var changes = CourseVersions.Compare(saved, Desk);
        Must(changes.Any(c => c.Contains("bring back")) && changes.Any(c => c.Contains("assessment")),
            "The difference is told: " + string.Join(" ", changes));

        Must(Desk.Restore(saved).Problem is null, "Restored.");
        Must(Desk.Course.Header.Id == id, "The same course.");
        Must(Desk.Course.Nodes.Count(n => n.Kind == NodeKind.Page) == lessons, "The lesson is back.");
        Must(Desk.Course.Assessment!.Questions.SequenceEqual(assessment.Questions), "And its grading.");
        Must(CourseVersions.Compare(saved, Desk).Length == 0, "Nothing differs.");
        Must(Desk.Undo().Problem is null && Desk.Course.Nodes.Count(n => n.Kind == NodeKind.Page) == lessons - 1,
            "One undo returns what was there.");

        Click(AccessibilityRole.Button, "Back to editor  (Esc)");
        Press(Key.K, KeyModifiers.Primary);
        host!.TypeText("Version history");
        Frame();
        Press(Key.Enter);
        Click(AccessibilityRole.Button, "Restore version 1");
        Click(AccessibilityRole.Button, "Yes, restore");
        Must(CourseVersions.List(Desk).Length == 2, "The course as it was is kept first.");
        Must(Desk.Course.Nodes.Count(n => n.Kind == NodeKind.Page) == lessons, "Restored from the page.");
    }
}
