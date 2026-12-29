using Enlight.Application;
using Enlight.Contracts;
using FsCheck;
using FsCheck.Fluent;

namespace Enlight.Tests.C02;

public class SessionTests
{
    private sealed class Store : IProjectStore
    {
        public bool Fail;
        public readonly List<byte[]> Entries = [];
        public void Commit(ReadOnlyMemory<byte> entry, CourseContent next)
        {
            if (Fail) throw new IOException();
            Entries.Add(entry.ToArray());
        }
    }

    private static Guid Id(int n) => new(n, 0, 0, new byte[8]);
    private static CourseContent Empty() => new(new Course(Id(1), 0, "Demo"), [], [], null);
    private static CourseNode Node(int n, int parent = 1, NodeKind kind = NodeKind.Page) =>
        new(Id(n), Id(parent), kind, $"Node {n}", 0, [], [], [], null);

    [Test]
    public async Task Copy_remaps_internal_links_and_undo_replays()
    {
        var store = new Store();
        var session = new ProjectSession(Empty(), store);
        var page = Node(2) with { Links = [Id(3), Id(4)] };
        var article = Node(3, 2, NodeKind.Article);
        var start = session.Execute(new(Id(1), 0, [
            new InsertNode(page, 0), new InsertNode(article, 0), new InsertNode(Node(4), 1)
        ]));
        await Assert.That(start).IsEqualTo(Rejection.None);
        var copy = new DuplicateNode(page.Id, new() { [page.Id] = Id(5), [article.Id] = Id(6) });
        await Assert.That(session.Execute(new(Id(1), 1, [copy]))).IsEqualTo(Rejection.None);
        var nodes = session.Snapshot().Nodes;
        await Assert.That(nodes.Single(n => n.Id == Id(5)).Links.SequenceEqual([Id(6), Id(4)])).IsTrue();
        await Assert.That(nodes.Single(n => n.Id == Id(6)).ParentId).IsEqualTo(Id(5));
        await Assert.That(session.Execute(new(Id(1), 2, [new DeleteNode(Id(4))]))).IsEqualTo(Rejection.InvalidTree);
        await Assert.That(session.Execute(new(Id(1), 2, [new DeleteNode(Id(5))]))).IsEqualTo(Rejection.None);
        await Assert.That(session.Undo(3)).IsEqualTo(Rejection.None);
        var replay = ProjectSession.Replay(Empty(), store.Entries, store);
        await Assert.That(replay.Snapshot().Header.Revision).IsEqualTo(4L);
        await Assert.That(replay.Snapshot().Nodes.Select(n => n.Id).SequenceEqual(nodes.Select(n => n.Id))).IsTrue();
        await Assert.That(store.Entries.Count).IsEqualTo(4);
        await Assert.That(() => ProjectSession.Replay(Empty(), store.Entries.Skip(1), store)).Throws<InvalidDataException>();
    }

    [Test]
    public async Task Reject_cycles_bad_parents_and_failed_commit()
    {
        var store = new Store();
        var session = new ProjectSession(Empty(), store);
        var first = Node(2, 1, NodeKind.Group);
        var child = Node(3, 2, NodeKind.Group);
        var batch = new EditBatch(Id(1), 0, [new InsertNode(first, 0), new InsertNode(child, 0)]);
        store.Fail = true;
        await Assert.That(() => session.Execute(batch)).Throws<IOException>();
        await Assert.That(session.Snapshot().Header.Revision).IsEqualTo(0L);
        store.Fail = false;
        await Assert.That(session.Execute(batch)).IsEqualTo(Rejection.None);
        await Assert.That(session.Execute(batch)).IsEqualTo(Rejection.StaleRevision);
        await Assert.That(session.Execute(new(Id(1), 1, [new MoveNode(Id(2), Id(3), 0)]))).IsEqualTo(Rejection.InvalidTree);
        await Assert.That(session.Execute(new(Id(1), 1, [
            new EditNode(first with { Prerequisites = [Id(3)] }),
            new EditNode(child with { Prerequisites = [Id(2)] })
        ]))).IsEqualTo(Rejection.InvalidTree);
        await Assert.That(session.Execute(new(Id(1), 1, [
            new InsertNode(Node(4), 1), new InsertNode(Node(5, 4, NodeKind.Block), 0)
        ]))).IsEqualTo(Rejection.InvalidTree);
        await Assert.That(session.Snapshot().Nodes.Length).IsEqualTo(2);
        await Assert.That(store.Entries.Count).IsEqualTo(1);
    }

    [Test]
    public void Generated_edits_replay_in_order() =>
        Prop.ForAll((int[] steps) =>
        {
            var store = new Store();
            var session = new ProjectSession(Empty(), store);
            var model = new List<Guid>();
            long revision = 0;
            foreach (int step in steps.Take(16))
            {
                var n = Node((int)revision + 2);
                int position = (int)((uint)step % (model.Count + 1));
                model.Insert(position, n.Id);
                if (session.Execute(new(Id(1), revision++, [new InsertNode(n, position)])) != Rejection.None)
                    return false;
                var move = new MoveNode(n.Id, Id(1), 0);
                if (session.Execute(new(Id(1), revision, [move, new DeleteNode(Id(-1))])) == Rejection.None)
                    return false;
                if (!session.Snapshot().Nodes.Select(x => x.Id).SequenceEqual(model)) return false;
                if (step < 0)
                {
                    model.RemoveAt(position);
                    model.Insert(0, n.Id);
                    if (session.Execute(new(Id(1), revision++, [move])) != Rejection.None) return false;
                }
            }
            var replay = ProjectSession.Replay(Empty(), store.Entries, store).Snapshot();
            return replay.Header.Revision == revision && replay.Nodes.Select(x => x.Id).SequenceEqual(model);
        }).Check(Config.QuickThrowOnFailure.WithReplay(20261229UL, 1_000_001UL).WithMaxTest(50));
}
