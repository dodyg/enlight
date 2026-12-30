using Enlight.Application;
using Enlight.Contracts;
using Goo;

namespace Enlight.Tests.A01;

// Search and replace across a course, and its page in the workspace.
[NotInParallel]
public sealed class SearchTests : HeadlessEditor
{
    private static CourseContent Course()
    {
        var course = Templates.Starter("Induction");
        var text = course.Nodes.First(n => n.Activity is { ModuleId: Templates.TextModule });
        return course with
        {
            Nodes = [.. course.Nodes.Select(n => n.Id != text.Id ? n : n with
            {
                Activity = Templates.Text("Wear a vest. `vest` [vest rules](https://x.test/vest)", "vest?", "A VEST."),
            })],
        };
    }

    [Test]
    public async Task Code_and_addresses_are_skipped_and_replacements_keep_everything_else()
    {
        var course = Course();
        var hits = CourseSearch.Find(course, "vest", kind: SearchKind.Text);
        await Assert.That(hits.Select(h => (h.Field, h.Match)).ToArray()).IsEquivalentTo(new[]
        {
            ("text", "vest"), ("text", "vest"), ("summary", "vest"), ("detail", "VEST"),
        });
        await Assert.That(CourseSearch.Find(course, "VEST", matchCase: true).Length).IsEqualTo(1);
        var (changed, problem) = CourseSearch.Replace(course, hits, "jacket");
        await Assert.That(problem).IsNull();
        var fields = Desk.FieldsOf(changed.Single());
        await Assert.That(fields.Text).IsEqualTo("Wear a jacket. `vest` [jacket rules](https://x.test/vest)");
        await Assert.That((fields.Summary, fields.Detail)).IsEqualTo(("jacket?", "A jacket."));
        await Assert.That(changed.Single().Activity!.SchemaVersion).IsEqualTo(2);

        // The answer key and IDs are never text.
        await Assert.That(CourseSearch.Find(course, "0", kind: SearchKind.Questions)).IsEmpty();
        var stale = CourseSearch.Replace(course with { Nodes = changed }, hits, "x");
        await Assert.That(stale.Problem).IsNotNull();
        var emptied = CourseSearch.Replace(course,
            CourseSearch.Find(course, "Safety equipment", kind: SearchKind.Titles), "");
        await Assert.That(emptied.Problem).Contains("title");
    }

    [Test]
    public void Chosen_matches_are_replaced_and_one_undo_returns_them()
    {
        Open();
        SelectText();
        Press(Key.F, KeyModifiers.Primary | KeyModifiers.Shift);
        Click(AccessibilityRole.TextInput, "Find");
        host!.TypeText("warehouse");
        Frame();
        Click(AccessibilityRole.TextInput, "Replace with");
        host!.TypeText("depot");
        Frame();
        var count = CourseSearch.Find(Desk.Course, "warehouse").Length;
        Must(count > 0, "The starter mentions the warehouse.");
        var revision = Desk.Course.Header.Revision;
        Click(AccessibilityRole.Button, "Replace chosen");
        Must(CourseSearch.Find(Desk.Course, "warehouse").Length == 0, "Every match is replaced.");
        Must(Desk.Course.Header.Revision == revision + 1, "In one change.");
        Click(AccessibilityRole.Button, "Back to editor  (Esc)");
        Click(AccessibilityRole.Button, "Undo");
        Must(CourseSearch.Find(Desk.Course, "warehouse").Length == count, "Undo returns them all.");
    }
}
