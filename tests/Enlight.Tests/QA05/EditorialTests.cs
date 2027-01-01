using Enlight.Application;
using Goo;

namespace Enlight.Tests.QA05;

[NotInParallel]
public sealed class EditorialTests : HeadlessEditor
{
    private sealed class Speller : ISpeller
    {
        public IEnumerable<(int Start, int Length, string[] Suggestions)> Check(string text)
        {
            var at = text.IndexOf("helmit", StringComparison.Ordinal);
            if (at >= 0) yield return (at, 6, ["helmet"]);
        }
    }

    [Test]
    public void Writing_problems_are_found_outside_code_and_a_suggestion_is_one_undo_step()
    {
        Open();
        SelectText();
        var node = Desk.Find(Desk.Children(Block.Id)[0].Id)!;
        var (changed, problem) = Desk.Compose(node, Desk.FieldsOf(node) with
            { Text = "Wear the the helmit at the e-learning site. Ask in elearning.\n\n`helmit  helmit`" });
        Must(problem is null, problem ?? "");
        Desk.Type(changed!);
        Desk.Flush();

        var issues = Desk.CheckWriting(new Speller());
        Must(issues.Count(i => i.Match == "helmit") == 1, "Code is not read.");
        Must(issues.Any(i => i.Match == "the the"), "A doubled word is found.");
        Must(Editorial.Check(Desk.Course).Any(f => f.Message.Contains("e-learning and elearning")), "Two spellings are reported.");

        Desk.Dictionary = "helmit\nsite => depot";
        issues = Desk.CheckWriting(new Speller());
        Must(issues.All(i => i.Match != "helmit") && issues.Any(i => i.Suggestions.Contains("depot")), "The course words count.");

        var term = issues.First(i => i.Match == "site");
        Must(Desk.Accept(term, "depot").Problem is null, "Accepted.");
        Must(Desk.FieldsOf(Desk.Find(node.Id)!).Text.Contains("depot"), "Written.");
        Desk.Undo();
        Must(Desk.FieldsOf(Desk.Find(node.Id)!).Text.Contains("site"), "Undone.");
    }

    [Test]
    public void Windows_spelling_names_a_wrong_word()
    {
        if (WindowsSpeller.For("en-US") is not { } speller) return;
        var found = speller.Check("A helmett is worn.").ToArray();
        Must(found is [{ Start: 2, Length: 7 }] && found[0].Suggestions.Contains("helmet"), string.Join(' ', found.Select(f => f.Start)));
    }

    [Test]
    public void The_pages_open_over_the_editor()
    {
        Open(height: 1400);
        SelectText();
        workspace!.AnotherPreview = () => new FakePreview();
        workspace.Spellers = _ => new Speller();
        foreach (var (command, title) in new[] { ("consistency", "Editorial consistency"), ("writing", "Writing check"), ("compare", "Compare widths") })
        {
            workspace.RunCommand("org.enlight.editor." + command);
            Frame();
            Must(workspace.ToolOpen == title, $"{title} did not open: {workspace.ToolOpen}");
        }
        Press(Key.Escape);
        Frame();
    }
}
