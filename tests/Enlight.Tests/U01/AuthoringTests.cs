using Enlight.Assets;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Storage;
using Microsoft.Extensions.Time.Testing;

namespace Enlight.Tests.U01;

// The editing the window does, through the same desk. Focus and typing undo belong to the window itself.
public sealed class AuthoringTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("enlight-author-").FullName;
    private readonly FakeTimeProvider clock = new();
    private string Folder => Path.Combine(root, "course.enlight");
    public void Dispose() => Directory.Delete(root, true);

    private sealed class Immediate : IUiDispatcher
    {
        public void Post(Action action) => action();
    }

    private Desk Open()
    {
        if (!Directory.Exists(Folder)) Project.Create(Folder, Templates.Starter("Induction")).Dispose();
        return Desk.Open(Folder, new Reactive.Timers(clock, new Immediate()));
    }

    private static CourseNode Block(Desk desk, int page) =>
        desk.Children(desk.Children(desk.Pages[page].Id)[0].Id)[0];

    private static string Shape(Desk desk)
    {
        string Under(Guid parent) => string.Concat(desk.Children(parent)
            .Select(n => $"({n.Id:N} {n.Title} {n.ReadingOrder}{Under(n.Id)})"));
        return Under(desk.Course.Header.Id);
    }

    [Test]
    public async Task A_block_crosses_lessons_and_returns_with_its_identity_and_references()
    {
        Guid blockId, otherId;
        using (var desk = Open()) (blockId, otherId) = (Block(desk, 0).Id, Block(desk, 1).Id);
        using var again = Linked(blockId, otherId);
        var block = again.Find(blockId)!;
        var other = again.Find(otherId)!;
        var before = Shape(again);

        var moved = again.Shift(block.Id, 1);
        await Assert.That(moved.Problem).IsNull();
        await Assert.That(moved.Node).IsEqualTo(block.Id);
        await Assert.That(again.PageOf(block.Id)).IsEqualTo(again.Pages[1].Id);
        await Assert.That(again.Find(other.Id)!.Links).Contains(block.Id);
        await Assert.That(again.Shift(block.Id, -1).Node).IsEqualTo(block.Id);
        await Assert.That(again.PageOf(block.Id)).IsEqualTo(again.Pages[0].Id);

        await Assert.That(again.MoveToPage(block.Id, again.Pages[1].Id).Problem).IsNull();
        await Assert.That(again.Children(again.Find(block.Id)!.ParentId)[^1].Id).IsEqualTo(block.Id);
        await Assert.That(again.Undo().Problem).IsNull();
        await Assert.That(again.PageOf(block.Id)).IsEqualTo(again.Pages[0].Id);
        await Assert.That(again.Undo().Problem).IsNull();
        await Assert.That(again.Undo().Problem).IsNull();
        await Assert.That(Shape(again)).IsEqualTo(before);
        await Assert.That(again.Shift(again.Pages[0].Id, -1).Problem).IsEqualTo("It is already first.");
    }

    // A link has no window control yet, so it goes through the session.
    private Desk Linked(Guid target, Guid from)
    {
        using (var project = Project.Open(Folder))
        {
            var course = project.Session.Snapshot();
            var node = course.Nodes.Single(n => n.Id == from);
            project.Session.Execute(new(course.Header.Id, course.Header.Revision,
                [new EditNode(node with { Links = [target] })]));
        }
        return Open();
    }

    [Test]
    public async Task Insert_duplicate_and_delete_are_undone_and_redone()
    {
        using var desk = Open();
        var before = Shape(desk);
        var page = desk.Pages[0].Id;

        var lesson = desk.Insert(Insertable.Page, page).Node!.Value;
        await Assert.That(desk.Pages[1].Id).IsEqualTo(lesson);
        var block = Block(desk, 1).Id;
        var text = desk.Insert(Insertable.Text, block).Node!.Value;
        var question = desk.Insert(Insertable.Question, text).Node!.Value;
        await Assert.That(desk.Children(block).Select(n => n.ReadingOrder)).IsEquivalentTo(new[] { 0, 1, 2 });
        var copy = desk.Duplicate(block).Node!.Value;
        await Assert.That(desk.Children(copy).Length).IsEqualTo(3);
        await Assert.That(desk.Children(copy).Any(n => n.Id == question)).IsFalse();

        await Assert.That(desk.Delete(block).Node).IsEqualTo(copy);
        await Assert.That(desk.Find(block)).IsNull();
        var full = Shape(desk);
        // Undo names what came back, so the author is put on it again.
        await Assert.That(desk.Undo().Node).IsEqualTo(block);
        await Assert.That(desk.CanRedo).IsTrue();
        await Assert.That(desk.Redo().Problem).IsNull();
        await Assert.That(Shape(desk)).IsEqualTo(full);

        for (var i = 0; i < 5; i++) await Assert.That(desk.Undo().Problem).IsNull();
        await Assert.That(Shape(desk)).IsEqualTo(before);
        desk.Insert(Insertable.Block, page);
        await Assert.That(desk.CanRedo).IsFalse();
    }

    [Test]
    public async Task Typing_waits_and_is_undone_apart_from_the_structure()
    {
        using var desk = Open();
        var component = desk.Children(Block(desk, 0).Id)[0];
        var (typed, problem) = Desk.Compose(component, Desk.FieldsOf(component) with { Text = "Wear a helmet." });
        await Assert.That(problem).IsNull();
        desk.Type(typed!);
        await Assert.That(Desk.FieldsOf(desk.Find(component.Id)!).Text).IsNotEqualTo("Wear a helmet.");

        // The structural edit writes the typing first, as a change of its own.
        var copy = desk.Duplicate(component.Id).Node!.Value;
        await Assert.That(Desk.FieldsOf(desk.Find(copy)!).Text).IsEqualTo("Wear a helmet.");
        await Assert.That(desk.Undo().Problem).IsNull();
        await Assert.That(desk.Find(copy)).IsNull();
        await Assert.That(Desk.FieldsOf(desk.Find(component.Id)!).Text).IsEqualTo("Wear a helmet.");
        await Assert.That(desk.Undo().Problem).IsNull();
        await Assert.That(Desk.FieldsOf(desk.Find(component.Id)!).Text).IsNotEqualTo("Wear a helmet.");

        desk.Type(typed!);
        clock.Advance(TimeSpan.FromSeconds(15));
        await Assert.That(Desk.FieldsOf(desk.Find(component.Id)!).Text).IsEqualTo("Wear a helmet.");

        var quiz = desk.Course.Nodes.Single(n => n.Activity?.ModuleId == Templates.QuizModule);
        var fields = Desk.FieldsOf(quiz);
        await Assert.That(Desk.Compose(quiz, fields with { Answers = [new("Only one", true)] }).Problem).IsNotNull();
        await Assert.That(Desk.Compose(quiz, fields with { Answers = [new("A"), new("B"), new("", true)] }).Problem).IsNotNull();
        await Assert.That(Desk.Compose(quiz, fields with { Answers = [new("A", true), new("B", true)] }).Problem).IsNotNull();
        await Assert.That(Desk.Compose(quiz, fields with { Title = " " }).Problem).IsNotNull();
    }

    [Test]
    public async Task A_drag_places_a_node_and_unsafe_edits_are_refused()
    {
        using var desk = Open();
        var first = desk.Pages[0].Id;
        var second = desk.Pages[1].Id;
        var block = Block(desk, 0).Id;

        await Assert.That(desk.Drop(second, first, Place.Before).Problem).IsNull();
        await Assert.That(desk.Pages[0].Id).IsEqualTo(second);
        var article = desk.Children(second)[0].Id;
        await Assert.That(desk.Drop(block, article, Place.Into).Problem).IsNull();
        await Assert.That(desk.PageOf(block)).IsEqualTo(second);
        await Assert.That(desk.Drop(second, block, Place.Into).Problem).IsNotNull();
        await Assert.That(desk.Drop(block, first, Place.Into).Problem).IsNotNull();

        var graded = desk.Course.Assessment!.Questions[0];
        // A graded question takes its place in the assessment with it.
        await Assert.That(desk.Delete(graded).Problem).IsNull();
        await Assert.That(desk.Course.Assessment).IsNull();
        desk.Undo();
        await Assert.That(desk.Course.Assessment).IsNotNull();
        await Assert.That(desk.Delete(first).Problem).IsNull();
        await Assert.That(desk.Delete(second).Problem).IsNotNull();

        // What the editor makes is what the preview can show.
        desk.Insert(Insertable.Article, second);
        await Assert.That(PreviewScript.Show(desk.Course, second)).StartsWith("window.enlightPreview.show(");
    }
}
