using Enlight.Application;
using Enlight.Contracts;
using Enlight.Storage;
using Goo;

namespace Enlight.Tests.Y06;

[NotInParallel]
public sealed class SideBySideTests : HeadlessEditor
{
    private string Original => Path.Combine(root, "Induction.enlight");
    private string French => Path.Combine(root, "Induction fr-FR.enlight");

    private TranslationRow[] Rows() =>
        Translations.Rows(Project.ReadOnly(Original).Committed, Desk.Course, Desk.Translation()!.Basis);

    private TranslationRow Row(string key) => Rows().Single(r => r.Key == key);

    private void Side() { workspace!.RunCommand(DesktopModules.Translation); Frame(); }

    [Test]
    public void A_translation_is_written_beside_the_original_and_told_when_it_is_out_of_date()
    {
        Open(height: 1700);
        var (page, title) = (Lesson.Id, Lesson.Title);
        var key = Translations.Key(page, "title");
        Desk.StartTranslation(French, "en-GB", "fr-FR", []);
        launcher!.Open(French);
        Side();
        Must(Rows().All(r => r.State == TranslationState.Missing), "Nothing is translated yet.");

        var box = $"Translation of Lesson title: {title}";
        Click(AccessibilityRole.TextEditor, box);
        host!.TypeText("Bienvenue");
        Wait(() => Desk.Find(page)!.Title == "Bienvenue");
        Must(Row(key).State == TranslationState.Translated, "Typing translates it.");
        var other = Rows().First(r => r.Lesson == page && r.State == TranslationState.Missing
            && Rows().Count(o => o.Lesson == page && o.Label == r.Label && o.Original == r.Original) == 1);
        var same = $"Same in both languages, {other.Label}: {Cut(other.Original)}";
        Click(AccessibilityRole.Button, same);
        Must(Row(other.Key).State == TranslationState.Translated, "A name may stay the same.");

        // The selected part is this lesson: the editor must not write its old title back.
        Press(Key.Escape);
        Must(workspace!.ToolOpen is null && Desk.Find(page)!.Title == "Bienvenue", "It is kept on leaving.");

        launcher.Open(Original);
        Must(Desk.Find(page)!.Title == title, "The original is not changed.");
        Desk.TypeTitle(page, "Welcome aboard");
        Must(Desk.Flush(), "Saved.");
        launcher.Open(French);
        Side();
        Must(Row(key) is { State: TranslationState.Outdated, Was: var was } && was == title, "The change is noticed.");
        if (Environment.GetEnvironmentVariable("ENLIGHT_SHOT") is { } shot) host.Capture().SavePng(shot);
        Click(AccessibilityRole.Button, "texts: Needs work");
        Must(!Has(AccessibilityRole.Button, same), "What is done is out of the way.");
        Click(AccessibilityRole.TextEditor, "Translation of Lesson title: Welcome aboard");
        host.TypeText("!");
        Wait(() => Row(key).State == TranslationState.Translated);
        Must(Has(AccessibilityRole.TextEditor, "Translation of Lesson title: Welcome aboard"), "It stays on view while it is written.");
        Click(AccessibilityRole.Button, "Back to editor  (Esc)");
        Click(AccessibilityRole.Button, "Undo");
        Must(Row(key) is { State: TranslationState.Outdated, Was: var before } && before == title, "An undo makes it outdated again.");
        Side();
        Click(AccessibilityRole.Button, "Still correct, Lesson title: Welcome aboard");
        Must(Row(key).State == TranslationState.Translated && Desk.Find(page)!.Title == "Bienvenue", "It stands as it is.");
    }

    [Test]
    public void An_earlier_copy_is_linked_and_an_unrelated_course_is_not()
    {
        Open();
        var page = Lesson.Id;
        Desk.SaveAs(French);
        var stranger = Path.Combine(root, "Other.enlight");
        Project.Create(stranger, Templates.Starter("Other")).Dispose();
        launcher!.Open(French);
        Desk.TypeTitle(page, "Bienvenue");
        Must(Desk.Flush(), "Saved.");
        Must(Desk.LinkTranslation(Project.ReadOnly(stranger), "en", "fr", []) is not null, "No parts are shared.");
        Must(Desk.LinkTranslation(Project.ReadOnly(French), "en", "fr", []) is not null, "A course is not its own original.");
        Must(Desk.Translation() is null, "Nothing was linked.");
        Must(Desk.LinkTranslation(Project.ReadOnly(Original), "en", "fr", []) is null, "A copy is linked.");
        Must(Row(Translations.Key(page, "title")).State == TranslationState.Translated, "What differs counts as translated.");
        Must(Rows().Count(r => r.State == TranslationState.Missing) == Rows().Length - 1, "The rest is missing.");

        var moved = Path.Combine(root, "Moved.enlight");
        Directory.Move(Original, moved);
        Side();
        Must(Has(AccessibilityRole.Button, "Choose the original…"), "A moved original can be chosen again.");
        Must(Desk.LinkTranslation(Project.ReadOnly(moved), "en", "fr", []) is null && Desk.Translation()!.Folder == moved, "And is.");
    }

    [Test]
    public void States_follow_the_texts_and_answers_keep_their_form()
    {
        Open();
        var original = Desk.Course;
        var text = Block.Id;
        var basis = Translations.Basis(original);
        var gone = original with { Nodes = [.. original.Nodes.Where(n => n.ParentId != text)] };
        Must(Translations.Rows(original, gone, basis).Any(r => r.State == TranslationState.Absent), "A part that is not there is said.");

        var question = Desk.InsertExercise(Desk.Children(text)[0].Id, LearnerContract.MatchingModule).Node!.Value;
        var node = Desk.Find(question)!;
        var source = Translations.Rows(Desk.Course, Desk.Course, basis).Single(r => r.Node == question && r.Field == "source");
        Must(Translations.Write(node, "source", "no answers here").Problem is not null, "Broken answers are refused.");
        Must(Translations.Write(node, "source", source.Original).Changed is not null, "Good ones are not.");
        Must(Translations.Write(node, "title", " ").Problem is not null, "An empty text is refused.");
    }

    private static string Cut(string text) => text.ReplaceLineEndings(" ") is var line && line.Length > 60 ? line[..60] + "…" : line;
}
