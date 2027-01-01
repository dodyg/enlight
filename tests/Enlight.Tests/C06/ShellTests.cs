using System.Diagnostics;
using System.Text.Json;
using Enlight.Application;
using Enlight.Assets;
using Enlight.Contracts;
using Enlight.Storage;
using Microsoft.Extensions.Time.Testing;

namespace Enlight.Tests.C06;

// Drives the same launcher and desk the window uses. No window, chooser or second computer is involved.
public sealed class ShellTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("enlight-shell-").FullName;
    private readonly FakeTimeProvider clock = new();
    private string FileAt(string name) => Path.Combine(root, name);
    public void Dispose() => Directory.Delete(root, true);

    private sealed class Immediate : IUiDispatcher
    {
        public void Post(Action action) => action();
    }

    private sealed class Picker : IPicker
    {
        public Queue<string?> Answers { get; } = new();
        private Task<string?> Next() => Task.FromResult(Answers.Dequeue());
        public Task<string?> FolderAsync(string title) => Next();
        public Task<string?> OpenFileAsync(string title, string label, string extensions, string? folder = null) => Next();
        public Task<string?> SaveFileAsync(string title, string suggestedName) => Next();
    }

    private Reactive.Timers Timers => new(clock, new Immediate());
    private Launcher Install(string name, Picker picker) => new(FileAt(name), picker, Timers, clock);

    private static byte[] Canonical(CourseContent course) =>
        JsonSerializer.SerializeToUtf8Bytes(course, ProjectJson.Default.CourseContent);
    private static CourseNode Quiz(CourseContent course) =>
        course.Nodes.Single(n => n.Activity?.ModuleId == Templates.QuizModule);
    private static CourseContent Read(string folder)
    {
        using var project = Project.Open(folder);
        return project.Session.Snapshot();
    }

    [Test]
    public async Task Lesson_and_quiz_move_between_installations()
    {
        var picker = new Picker();
        var folder = FileAt("Induction.enlight");
        var archive = FileAt("Induction.enlight.zip");
        byte[] expected;
        string digest;
        using (var first = Install("first-device", picker))
        {
            picker.Answers.Enqueue(root);
            first.Name = "Induction";
            await first.CreateAsync(Templates.Starter);
            var desk = first.Desk!;
            desk.TypeTitle(desk.Pages[0].Id, "  Protective equipment ");
            await Assert.That(desk.Flush()).IsTrue();
            await Assert.That(desk.Save()).IsTrue();

            var quiz = Quiz(desk.Course);
            var fields = Desk.FieldsOf(quiz) with { Question = "Which route?" };
            desk.Type(Desk.Compose(quiz, fields).Node!);
            await Assert.That(desk.Shift(quiz.Id, -1).Problem).IsNull();
            File.WriteAllText(FileAt("transcript.txt"), "Walk inside the lines.");
            await Assert.That(desk.Import(FileAt("transcript.txt")).Problem).IsNull();
            await Assert.That(desk.Save()).IsTrue();
            expected = Canonical(desk.Course);
            digest = desk.Course.Assets.Single().Sha256;
            first.Close();
            first.Open(folder);
            picker.Answers.Enqueue(archive);
            await first.ExportAsync();
            await Assert.That(File.Exists(archive)).IsTrue();
        }

        var target = Directory.CreateDirectory(FileAt("elsewhere")).FullName;
        using var second = Install("second-device", picker);
        await Assert.That(second.Recent.Projects.Count).IsEqualTo(0);
        picker.Answers.Enqueue(archive);
        picker.Answers.Enqueue(target);
        await second.ImportAsync();
        await Assert.That(second.Desk!.Recovered).IsNull();
        await Assert.That(second.Desk.Pages[0].Title).IsEqualTo("Protective equipment");
        await Assert.That(Canonical(second.Desk.Course).SequenceEqual(expected)).IsTrue();
        await Assert.That(Desk.FieldsOf(Quiz(second.Desk.Course)).Question).IsEqualTo("Which route?");
        await Assert.That(Quiz(second.Desk.Course).ReadingOrder).IsEqualTo(0);
        var media = File.ReadAllBytes(Path.Combine(second.Desk.Folder, second.Desk.Course.Assets.Single().RelativePath));
        await Assert.That(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(media)))
            .IsEqualTo(digest);
        await Assert.That(Install("second-device", picker).Recent.Projects.Single().Folder)
            .IsEqualTo(second.Desk.Folder);
    }

    [Test]
    public async Task Recovered_edits_can_be_kept_or_returned_to_the_last_save()
    {
        var folder = FileAt("course.enlight");
        Project.Create(folder, Templates.Starter("course")).Dispose();
        Guid page;
        using (var desk = Desk.Open(folder, Timers))
        {
            page = desk.Pages[0].Id;
            await Assert.That(desk.Recovered).IsNull();
            desk.TypeTitle(page, "Typed and not saved");
            clock.Advance(TimeSpan.FromSeconds(15));
            await Assert.That(desk.Pages[0].Title).IsEqualTo("Typed and not saved");
        }

        using (var desk = Desk.Open(folder, Timers))
        {
            await Assert.That(desk.Recovered).IsNotNull();
            await Assert.That(desk.Pages[0].Title).IsEqualTo("Typed and not saved");
            await Assert.That(desk.ReturnToLastSave()).IsTrue();
            await Assert.That(desk.Pages[0].Title).IsEqualTo("Safety equipment");
            await Assert.That(desk.Status).IsEqualTo("Saved");
        }

        // The return is a journal revision, so it replays and can still be undone.
        using var project = Project.Open(folder);
        await Assert.That(project.HasRecovery).IsFalse();
        await Assert.That(project.Session.Undo(2)).IsEqualTo(Rejection.None);
        await Assert.That(project.Session.Snapshot().Nodes.Single(n => n.Id == page).Title)
            .IsEqualTo("Typed and not saved");
    }

    [Test]
    public async Task Locked_or_damaged_course_opens_read_only_and_saves_a_copy()
    {
        var picker = new Picker();
        var folder = FileAt("course.enlight");
        Project.Create(folder, Templates.Starter("course")).Dispose();
        File.WriteAllText(FileAt("transcript.txt"), "Walk inside the lines.");
        using var owner = Install("owner", picker);
        using var other = Install("other", picker);
        using (var project = Project.Open(folder)) Library.Import(project, FileAt("transcript.txt"));
        owner.Open(folder);
        other.Open(folder);
        await Assert.That(owner.Desk!.ReadOnly).IsFalse();
        await Assert.That(other.Desk!.ReadOnly).IsTrue();
        other.Desk.TypeTitle(other.Desk.Pages[0].Id, "Ignored");
        await Assert.That(other.Desk.Save()).IsFalse();

        var copy = FileAt("copy.enlight");
        picker.Answers.Enqueue(copy);
        await other.SaveAsAsync();
        await Assert.That(other.Desk!.ReadOnly).IsFalse();
        await Assert.That(other.Desk.Folder).IsEqualTo(copy);
        await Assert.That(other.Desk.Course.Header.Id == owner.Desk.Course.Header.Id).IsFalse();
        await Assert.That(File.ReadAllText(Path.Combine(copy, other.Desk.Course.Assets.Single().RelativePath)))
            .IsEqualTo("Walk inside the lines.");
        owner.Close();

        // A journal that no longer replays is shown from the committed snapshot and left as it was.
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection(
            $"Data Source={Path.Combine(folder, "project.sqlite")};Pooling=False"))
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "DELETE FROM journal";
            command.ExecuteNonQuery();
        }
        owner.Open(folder);
        await Assert.That(owner.Desk!.ReadOnly).IsTrue();
        await Assert.That(owner.Desk.Course.Assets.Length).IsEqualTo(1);

        // A newer format is readable but never copied, which would drop what this build does not know.
        var manifest = Path.Combine(folder, "manifest.json");
        File.WriteAllText(manifest, File.ReadAllText(manifest)
            .Replace("\"requiredFeatures\":[]", "\"requiredFeatures\":[\"later\"]"));
        var refused = FileAt("refused.enlight");
        picker.Answers.Enqueue(refused);
        await owner.SaveAsAsync();
        await Assert.That(Directory.Exists(refused)).IsFalse();
    }

    [Test]
    public async Task Failed_save_keeps_the_course_open_until_copied_or_discarded()
    {
        var picker = new Picker();
        var folder = FileAt("course.enlight");
        Project.Create(folder, Templates.Starter("course")).Dispose();
        using var launcher = Install("device", picker);
        launcher.Open(folder);
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection(
            $"Data Source={Path.Combine(folder, "project.sqlite")};Pooling=False"))
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "CREATE TRIGGER refuse BEFORE INSERT ON journal BEGIN SELECT RAISE(ABORT,'refused'); END";
            command.ExecuteNonQuery();
        }

        launcher.Desk!.TypeTitle(launcher.Desk.Pages[0].Id, "Kept in the copy");
        launcher.Close();
        await Assert.That(launcher.Desk).IsNotNull();
        await Assert.That(launcher.Desk!.Status.StartsWith("Not saved")).IsTrue();

        var copy = FileAt("copy.enlight");
        picker.Answers.Enqueue(copy);
        await launcher.SaveAsAsync();
        await Assert.That(launcher.Desk!.Folder).IsEqualTo(copy);
        await Assert.That(launcher.Desk.Pages[0].Title).IsEqualTo("Kept in the copy");
        await Assert.That(Read(folder).Header.Revision).IsEqualTo(0L);

        // Asking to close a second time gives the edit up and leaves what was written before.
        launcher.Open(folder);
        launcher.Desk!.TypeTitle(launcher.Desk.Pages[0].Id, "Given up");
        launcher.Close();
        // Continuing to type invalidates the previous offer to discard this draft.
        launcher.Desk!.TypeTitle(launcher.Desk.Pages[0].Id, "A different edit");
        launcher.Close();
        await Assert.That(launcher.Desk).IsNotNull();
        launcher.Close();
        await Assert.That(launcher.Desk).IsNull();
        await Assert.That(Read(folder).Header.Revision).IsEqualTo(0L);
    }

    [Test]
    public async Task Killed_quiz_move_reopens_at_the_last_commit()
    {
        foreach (var phase in new[] { "before-commit", "after-commit" })
        {
            var folder = FileAt(phase + ".enlight");
            Project.Create(folder, Templates.Starter("course")).Dispose();
            var before = Read(folder);
            await Interrupt(folder, phase, "move");
            var reopened = Read(folder);
            var moved = phase == "after-commit";
            await Assert.That(reopened.Header.Revision).IsEqualTo(moved ? 1L : 0L);
            await Assert.That(Quiz(reopened).ReadingOrder).IsEqualTo(moved ? 0 : 1);
            await Assert.That(reopened.Nodes.Select(n => n.Id).Order().SequenceEqual(before.Nodes.Select(n => n.Id).Order()))
                .IsTrue();
        }
    }

    [Test]
    public async Task Killed_autosave_offers_recovery_and_preserves_the_manual_checkpoint()
    {
        var folder = FileAt("interrupted.enlight");
        using (var created = Project.Create(folder, Templates.Starter("Induction")))
            created.Save();
        var before = Read(folder);
        await Interrupt(folder, "after-commit", "autosave");
        using var launcher = Install("recovery", new Picker());
        launcher.Open(folder);
        var desk = launcher.Desk!;
        await Assert.That(desk.Recovered).IsNotNull();
        await Assert.That(desk.Pages[0].Title).IsEqualTo("Recovered lesson");
        await Assert.That(desk.ReturnToLastSave()).IsTrue();
        launcher.Close();
        launcher.Open(folder);
        await Assert.That(launcher.Desk!.Recovered).IsNull();
        var restored = launcher.Desk.Course;
        await Assert.That(Canonical(restored with { Header = before.Header }).SequenceEqual(Canonical(before))).IsTrue();
    }

    private static async Task Interrupt(string folder, string phase, string operation)
    {
        var target = new DirectoryInfo(AppContext.BaseDirectory);
        var host = Path.GetFullPath(Path.Combine(target.FullName, "../../../../Enlight.FaultHost/bin",
            target.Parent!.Name, target.Name, "Enlight.FaultHost.dll"));
        using var child = Process.Start(new ProcessStartInfo("dotnet")
        {
            ArgumentList = { host, folder, phase, operation },
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true
        })!;
        try
        {
            var signal = await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(15));
            await Assert.That(signal).IsEqualTo(phase);
        }
        finally
        {
            if (!child.HasExited) child.Kill();
            await child.WaitForExitAsync();
        }
    }
}
