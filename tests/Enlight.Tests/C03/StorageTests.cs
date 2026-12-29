using Enlight.Contracts;
using Enlight.Reactive;
using Enlight.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace Enlight.Tests.C03;

public class StorageTests
{
    private sealed class Immediate : Application.IUiDispatcher
    {
        public void Post(Action action) => action();
    }

    private static string Folder() => Path.Combine(Path.GetTempPath(), $"enlight-{Guid.NewGuid():N}.enlight");
    private static CourseContent Empty() => new(new Course(Guid.NewGuid(), 0, "Lesson"), [], [], null);
    private static EditBatch Page(Guid id, long revision, string title) => new(id, revision, [
        new InsertNode(new CourseNode(Guid.NewGuid(), id, NodeKind.Page, title, 0, [], [], [], null), 0)
    ]);

    [Test]
    public async Task Autosave_keeps_manual_checkpoint_and_replays()
    {
        var folder = Folder();
        try
        {
            var initial = Empty();
            var clock = new FakeTimeProvider();
            using (var project = Project.Create(folder, initial))
            {
                await Assert.That(() => Project.Open(folder)).Throws<IOException>();
                using var save = new SaveCoordinator(project, new Timers(clock, new Immediate()));
                save.Edited(Page(initial.Header.Id, 0, "Saved"));
                await Assert.That(save.Flush(manual: true)).IsTrue();
                save.Edited(Page(initial.Header.Id, 1, "Draft"));
                clock.Advance(TimeSpan.FromSeconds(14));
                save.Edited(Page(initial.Header.Id, 1, "Last edit"));
                await Assert.That(project.HasRecovery).IsFalse();
                clock.Advance(TimeSpan.FromSeconds(1));
                await Assert.That(save.Dirty).IsFalse();
            }
            using var reopened = Project.Open(folder);
            await Assert.That(reopened.HasRecovery).IsTrue();
            await Assert.That(reopened.ManualSave.Nodes.Single().Title).IsEqualTo("Saved");
            await Assert.That(reopened.Session.Snapshot().Nodes[0].Title).IsEqualTo("Last edit");
            await Assert.That(reopened.Session.Undo(2)).IsEqualTo(Rejection.None);
            reopened.Save();
            await Assert.That(reopened.HasRecovery).IsFalse();
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    [Test]
    public async Task Disk_full_retains_draft_for_new_destination()
    {
        var folder = Folder();
        var destination = Folder();
        try
        {
            var initial = Empty();
            using (var project = Project.Create(folder, initial))
            {
                project.Value($"PRAGMA max_page_count={project.Value("PRAGMA page_count")}");
                using var save = new SaveCoordinator(project, new Timers(new FakeTimeProvider(), new Immediate()));
                save.Edited(Page(initial.Header.Id, 0, new string('a', 65536)));
                await Assert.That(save.Flush()).IsFalse();
                await Assert.That((save.Failure as SqliteException)?.SqliteErrorCode).IsEqualTo(13);
                await Assert.That(save.Dirty).IsTrue();
                await Assert.That(project.Session.Snapshot().Header.Revision).IsEqualTo(0L);
                using var saved = save.SaveAs(destination);
                await Assert.That(saved.ManualSave.Nodes.Single().Title.Length).IsEqualTo(65536);
            }
            using var original = Project.Open(folder);
            await Assert.That(original.Session.Snapshot().Nodes.Length).IsEqualTo(0);
            using var copy = Project.Open(destination);
            await Assert.That(copy.Session.Snapshot().Nodes.Single().ParentId).IsEqualTo(copy.ManualSave.Header.Id);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            if (Directory.Exists(destination)) Directory.Delete(destination, true);
        }
    }
}
