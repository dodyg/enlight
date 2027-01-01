using Enlight.Application;
using Enlight.Contracts;
using Enlight.Storage;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Playwright;
using static Enlight.Tests.L02.Browser;

namespace Enlight.Tests.U03;

// Completion, grading, locks and the theme through the desk the window uses.
public sealed class RulesTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("enlight-rules-").FullName;
    private readonly FakeTimeProvider clock = new();
    public void Dispose() => Directory.Delete(root, true);

    private sealed class Immediate : IUiDispatcher
    {
        public void Post(Action action) => action();
    }

    private Desk Open(string name = "course")
    {
        var folder = Path.Combine(root, name + ".enlight");
        if (!Directory.Exists(folder)) Project.Create(folder, Templates.Starter("Induction")).Dispose();
        return Desk.Open(folder, new Reactive.Timers(clock, new Immediate()));
    }

    private static CourseNode Named(Desk desk, string title) => desk.Course.Nodes.First(n => n.Title == title);

    private static CourseNode Block(Desk desk, int page) =>
        desk.Children(desk.Children(desk.Pages[page].Id)[0].Id)[0];

    [Test]
    public async Task Graded_and_practice_questions_change_the_assessment_and_what_is_expected()
    {
        Guid added;
        using (var desk = Open())
        {
            var first = Named(desk, "Walkway check").Id;
            added = desk.Insert(Insertable.Question, Block(desk, 0).Id).Node!.Value;
            await Assert.That(desk.IsGraded(added)).IsFalse();
            await Assert.That(CourseRules.Expected(desk.Course)).Contains("1 practice question: never changes the score.");

            await Assert.That(desk.SetGraded(added, true).Problem).IsNull();
            // In the order the learner meets them, not the order they were marked.
            await Assert.That(desk.Course.Assessment!.Questions).IsEquivalentTo(new[] { added, first });
            await Assert.That(desk.Course.Assessment.Questions[0]).IsEqualTo(added);
            await Assert.That(desk.SetPassing(80, 2).Problem).IsNull();
            await Assert.That(CourseRules.Expected(desk.Course)).Contains("Pass: at least 2 of 2 correct (pass mark 80%).");
            await Assert.That(desk.SetPassing(101, 2).Problem).IsNotNull();
            await Assert.That(desk.SetPassing(80, 6).Problem).IsNotNull();

            await Assert.That(desk.SetMultiple(added, true).Problem).IsNull();
            var node = desk.Find(added)!;
            var both = Desk.Compose(node, Desk.FieldsOf(node) with { Answers = [new("A", true), new("B", true)] });
            desk.Type(both.Node!);
            desk.Flush();
            await Assert.That(desk.SetMultiple(added, false).Problem).IsNull();
            await Assert.That(Desk.FieldsOf(desk.Find(added)!).Answers!.Count(a => a.Correct)).IsEqualTo(1);

            // A graded question takes its place in the assessment with it, and undo brings both back.
            await Assert.That(desk.Delete(added).Problem).IsNull();
            await Assert.That(desk.Course.Assessment!.Questions).IsEquivalentTo(new[] { first });
            desk.Undo();
            await Assert.That(desk.Course.Assessment!.Questions.Length).IsEqualTo(2);
            desk.Redo();
            await Assert.That(desk.Course.Assessment!.Questions.Length).IsEqualTo(1);

            // With none left the course is ungraded, never an empty quiz.
            await Assert.That(desk.SetGraded(first, false).Problem).IsNull();
            await Assert.That(desk.Course.Assessment).IsNull();
            desk.Undo();
            await Assert.That(desk.SetCompletion(Named(desk, "Text").Id, true, "acknowledge").Problem).IsNull();
            await Assert.That(desk.SetCompletion(Named(desk, "Text").Id, true, "ended").Problem).IsNotNull();
        }

        using var again = Open();
        await Assert.That(again.Course.Assessment!.MaxSubmissions).IsEqualTo(2);
        await Assert.That(Named(again, "Text").Activity!.Trigger).IsEqualTo("acknowledge");
        await Assert.That(again.Findings).IsEmpty();
    }

    [Test]
    public async Task Locks_that_can_never_open_are_refused_and_problems_name_their_node()
    {
        using var desk = Open();
        var (first, second) = (desk.Pages[0].Id, desk.Pages[1].Id);
        var text = desk.Children(Block(desk, 0).Id)[0].Id;
        await Assert.That(desk.SetCompletion(text, true, "view").Problem).IsNull();
        await Assert.That(desk.SetLock(second, first, true).Problem).IsNull();
        await Assert.That(desk.SetLock(first, second, true).Problem).IsNotNull();
        await Assert.That(desk.SetLock(first, first, true).Problem).IsNotNull();
        // A part cannot wait for what holds it.
        await Assert.That(desk.SetLock(Block(desk, 1).Id, second, true).Problem).IsNotNull();
        await Assert.That(desk.Find(first)!.Prerequisites).IsEmpty();
        await Assert.That(desk.Findings).IsEmpty();

        var stuck = desk.Course with
        {
            Nodes = [.. desk.Course.Nodes.Select(n => n.Id == first ? n with { Prerequisites = [second] } : n)],
        };
        await Assert.That(CourseRules.Check(stuck).Any(f => f.Message.Contains("never be unlocked"))).IsTrue();
        // Moving locked work can still make a circle. It is reported where it is.
        var quiz = Named(desk, "Walkway check");
        await Assert.That(desk.Drop(quiz.Id, text, Place.After).Problem).IsNull();
        await Assert.That(desk.Findings.Any(f => f.Node == quiz.Id)).IsFalse();
        await Assert.That(desk.SetLock(first, quiz.Id, true).Problem).IsNotNull();

        await Assert.That(desk.SetLock(second, first, false).Problem).IsNull();
        await Assert.That(desk.Find(second)!.Prerequisites).IsEmpty();
    }

    [Test]
    public async Task The_theme_is_kept_with_the_project_and_is_no_part_of_the_course()
    {
        var chosen = new CourseTheme("dark", Accent: "#ffcc00", Font: "serif", Spacing: "roomy");
        var archive = Path.Combine(root, "course.enlight.zip");
        using (var desk = Open())
        {
            var revision = desk.Course.Header.Revision;
            await Assert.That(desk.SetTheme(chosen).Problem).IsNull();
            await Assert.That(desk.Course.Header.Revision).IsEqualTo(revision);
            await Assert.That(desk.SetTheme(chosen with { Accent = "url(x)" }).Problem).IsNotNull();
            await Assert.That(desk.SetTheme(chosen with { Logo = Guid.NewGuid() }).Problem).IsNotNull();
            await Assert.That(desk.Theme).IsEqualTo(chosen);
            desk.SaveAs(Path.Combine(root, "copy.enlight"));
            desk.Export(archive);
        }

        using (var copy = Open("copy")) await Assert.That(copy.Theme).IsEqualTo(chosen);
        Project.Restore(archive, Path.Combine(root, "restored.enlight"));
        using (var restored = Open("restored")) await Assert.That(restored.Theme).IsEqualTo(chosen);
        using var view = Desk.OpenReadOnly(Path.Combine(root, "course.enlight"), "Test.");
        await Assert.That(view.Theme).IsEqualTo(chosen);
        await Assert.That(PreviewScript.Theme(view.Course, view.Theme)).Contains("\"accentText\":\"#000000\"");
        await Assert.That(CourseRules.Contrast(new("light", Text: "#eeeeee")).Length).IsEqualTo(1);
    }

    [Test]
    public async Task A_new_theme_restyles_the_preview_and_keeps_the_attempt()
    {
        await using var preview = await L03.PreviewTests.Fixture.Open();
        await preview.Show(Lesson(), Id(10));
        var player = preview.Player;
        await player.Locator(".enl-disclosure").First.ClickAsync();
        await preview.Until("window.enlightPreview.state.moduleStates.length > 0");
        var attempt = await preview.Page.EvaluateAsync<string>("() => window.enlightPreview.state.attemptId");
        await preview.Frame().EvaluateAsync("() => { window.untouched = true; }");

        var chosen = new CourseTheme("dark", Accent: "#ffcc00", Font: "serif", Spacing: "roomy");
        await preview.Page.EvaluateAsync(PreviewScript.Theme(Templates.Starter("x"), chosen));
        var shell = player.Locator(".enl-player");
        await Assertions.Expect(shell).ToHaveCSSAsync("background-color", "rgb(20, 23, 28)");
        await Assertions.Expect(player.Locator(".enl-disclosure").First).ToHaveAttributeAsync("aria-expanded", "true");
        // The same document, so nothing in it was lost.
        await Assert.That(await preview.Frame().EvaluateAsync<bool>("() => window.untouched === true")).IsTrue();
        await Assert.That(await preview.Page.EvaluateAsync<string>("() => window.enlightPreview.state.attemptId"))
            .IsEqualTo(attempt);

        // Another language makes the player again, with the same attempt.
        await preview.Page.EvaluateAsync(PreviewScript.Theme(Templates.Starter("x"), chosen with { Language = "fr" }));
        await Assertions.Expect(player.Locator(".enl-skip")).ToHaveTextAsync("Aller à la leçon");
        await Assertions.Expect(player.Locator(".enl-disclosure").First).ToHaveAttributeAsync("aria-expanded", "true");
        await preview.Until("window.enlightPreview.ready");
        await Assert.That(await preview.Page.EvaluateAsync<string>("() => window.enlightPreview.state.attemptId"))
            .IsEqualTo(attempt);

        // The theme also holds when the player is launched again.
        await preview.Click("Reset attempt");
        await preview.Until("window.enlightPreview.ready");
        await Assertions.Expect(shell).ToHaveCSSAsync("background-color", "rgb(20, 23, 28)");
        await preview.Page.EvaluateAsync(PreviewScript.Theme(Templates.Starter("x"), new()));
        await Assertions.Expect(shell).ToHaveCSSAsync("background-color", "rgb(255, 255, 255)");
        await Assert.That(preview.Errors).IsEmpty();
    }
}
