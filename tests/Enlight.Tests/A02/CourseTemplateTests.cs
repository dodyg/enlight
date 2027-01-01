using Enlight.Contracts;
using Enlight.Storage;
using Goo;

namespace Enlight.Tests.A02;

// New courses from an approved one.
[NotInParallel]
public sealed class CourseTemplateTests : HeadlessEditor
{
    [Test]
    public void Two_courses_from_one_template_are_independent_and_keep_their_references()
    {
        Guid linked = default;
        Open(prepare: folder =>
        {
            using var project = Project.Open(folder);
            var course = project.Session.Snapshot();
            linked = course.Nodes.Last(n => n.Kind == NodeKind.Page).Id;
            var node = course.Nodes.First(n => n.Activity is { ModuleId: Templates.TextModule });
            var changed = node with { Activity = Templates.Text($"[next](enlight://lesson/{linked:D})") };
            Must(project.Session.Execute(new(course.Header.Id, course.Header.Revision, [new EditNode(changed)]))
                == Rejection.None, "The link is in place.");
            project.Save();
        });
        var saved = launcher!.CourseTemplates.Save(Desk, "Approved");

        CourseContent Make(string name)
        {
            var target = Path.Combine(root, name + ".enlight");
            launcher.CourseTemplates.Create(saved, target, name);
            using var project = Project.Open(target);
            return project.Session.Snapshot();
        }
        var (first, second) = (Make("One"), Make("Two"));

        Must(first.Header.Id != second.Header.Id && first.Header.Title == "One", "Two identities.");
        Must(!first.Nodes.Select(n => n.Id).Intersect(second.Nodes.Select(n => n.Id)).Any()
            && !first.Nodes.Select(n => n.Id).Contains(linked), "No ID is shared.");
        var page = first.Nodes.Last(n => n.Kind == NodeKind.Page).Id;
        var text = Desk.FieldsOf(first.Nodes.First(n => n.Activity is { ModuleId: Templates.TextModule })).Text;
        Must(text == $"[next](enlight://lesson/{page:D})", "The link follows: " + text);
        Must(first.Assessment!.Questions.All(q => first.Nodes.Any(n => n.Id == q)), "Graded questions follow.");
        Must(CourseRulesOf(first) == CourseRulesOf(Desk.Course), "As sound as the original.");

        static int CourseRulesOf(CourseContent course) => Enlight.Application.CourseRules.Check(course).Length;
    }

    [Test]
    public void The_command_saves_the_course_as_a_template()
    {
        Open();
        Press(Key.K, KeyModifiers.Primary);
        host!.TypeText("Save course as template");
        Frame();
        Press(Key.Enter);
        Wait(() => launcher!.CourseTemplates.List().Length == 1);
        Must(launcher!.CourseTemplates.List()[0].Lessons.Length > 0, "It lists its lessons.");
    }
}
