using System.IO.Compression;
using System.Text.Json;
using Enlight.Application;
using Enlight.Assets;
using Enlight.Contracts;
using Enlight.Storage;

namespace Enlight.Tests.C05;

public sealed class TransferTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("enlight-transfer-").FullName;
    private string FileAt(string name) => Path.Combine(root, name);
    public void Dispose() => Directory.Delete(root, true);
    private static readonly ModulePin Pin = new("org.example.quiz", "1.0.2", new string('a', 64), true);
    private Project Source()
    {
        var project = Project.Create(FileAt("source.enlight"), new(new Course(Guid.NewGuid(), 0, "Demo"), [], [], null));
        project.SetPins([Pin]);
        File.WriteAllText(FileAt("text.txt"), "Accessible transcript");
        Library.Import(project, FileAt("text.txt"));
        project.Save();
        return project;
    }

    private sealed class NoTimers : ITimers
    {
        public IDisposable After(TimeSpan due, Action callback) => throw new NotSupportedException();
    }

    [Test]
    public async Task Restore_preserves_history_and_fork_copies_media()
    {
        using var source = Source();
        var original = source.Session.Snapshot();
        File.WriteAllText(FileAt("source.enlight/trust.json"), "local only");
        var zip = FileAt("course.enlight.zip");
        var media = original.Assets.Single();
        File.WriteAllText(FileAt("text.txt"), "Revised transcript");
        Library.Import(source, FileAt("text.txt"), media.Id);
        source.Archive(zip);
        Project.Restore(zip, FileAt("restored"));
        using var restored = Project.Open(FileAt("restored"));
        await Assert.That(File.Exists(FileAt("restored/trust.json"))).IsFalse();
        await Assert.That(restored.Pins.Single()).IsEqualTo(Pin);
        await Assert.That(restored.Session.Snapshot().Header.Id).IsEqualTo(original.Header.Id);
        await Assert.That(restored.Session.Undo(2)).IsEqualTo(Rejection.None);
        await Assert.That(restored.Session.Snapshot().Assets.Single()).IsEqualTo(media);
        using var save = new SaveCoordinator(restored, new NoTimers());
        using var copy = save.SaveAs(FileAt("copy"));
        await Assert.That(copy.Pins.Single()).IsEqualTo(Pin);
        await Assert.That(copy.Session.Snapshot().Header.Id == original.Header.Id).IsFalse();
        await Assert.That(File.ReadAllText(FileAt("copy/" + media.RelativePath))).IsEqualTo("Accessible transcript");
        await Assert.That(() => Project.Restore(zip, FileAt("copy"))).Throws<IOException>();
    }

    [Test]
    public async Task Migration_failure_and_cancellation_keep_source()
    {
        using var source = Source();
        var target = FileAt("new");
        void Change(Project p) => p.SetPins([Pin with { Version = "2.0.0" }]);
        await Assert.That(() => source.MigrateCopy(FileAt("failed.zip"), target, p =>
        {
            Change(p);
            throw new InvalidDataException("Synthetic failure");
        })).Throws<InvalidDataException>();
        await Assert.That(Directory.Exists(target)).IsFalse();
        using var cancel = new CancellationTokenSource();
        await Assert.That(() => source.MigrateCopy(FileAt("cancel.zip"), target, p =>
        {
            Change(p);
            cancel.Cancel();
        }, cancel.Token)).Throws<OperationCanceledException>();
        await Assert.That(Directory.Exists(target)).IsFalse();
        Project.Restore(FileAt("failed.zip"), FileAt("rollback"));
        using var rollback = Project.Open(FileAt("rollback"));
        await Assert.That(rollback.Pins.Single()).IsEqualTo(Pin);
        source.MigrateCopy(FileAt("success.zip"), target, Change);
        using var migrated = Project.Open(target);
        await Assert.That(migrated.Pins.Single().Version).IsEqualTo("2.0.0");
        await Assert.That(source.Pins.Single()).IsEqualTo(Pin);
    }

    [Test]
    public async Task Invalid_archive_never_installs()
    {
        using var source = Source();
        var good = FileAt("source.zip");
        source.Archive(good);
        var target = FileAt("restored");
        foreach (var name in new[] { "../outside", "/rooted", "manifest.json", "Manifest.json", "bad-link", "oversized", "corrupt", "lock" })
        {
            var path = FileAt(Guid.NewGuid().ToString("N") + ".zip");
            File.Copy(good, path);
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Update))
            {
                if (name == "bad-link") zip.GetEntry("manifest.json")!.ExternalAttributes = unchecked((int)0xa0000000);
                else if (name == "oversized")
                {
                    zip.GetEntry("inventory.json")!.Delete();
                    using var stream = zip.CreateEntry("inventory.json").Open();
                    stream.Write(new byte[(16 << 20) + 1]);
                }
                else if (name == "corrupt") zip.GetEntry("project.sqlite")!.Delete();
                else if (name == "lock")
                {
                    var entry = zip.GetEntry("inventory.json")!;
                    Inventory listing;
                    using (var input = entry.Open()) listing = JsonSerializer.Deserialize(input, ArchiveJson.Default.Inventory)!;
                    entry.Delete();
                    zip.GetEntry("modules.lock.json")!.Delete();
                    using (var output = zip.CreateEntry("modules.lock.json").Open()) output.Write("[]"u8);
                    var i = Array.FindIndex(listing.Files, f => f.Path == "modules.lock.json");
                    listing.Files[i] = new("modules.lock.json", 2,
                        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData("[]"u8)));
                    using var listingOutput = zip.CreateEntry("inventory.json").Open();
                    JsonSerializer.Serialize(listingOutput, listing, ArchiveJson.Default.Inventory);
                }
                else zip.CreateEntry(name);
            }
            await Assert.That(() => Project.Restore(path, target)).Throws<InvalidDataException>();
            await Assert.That(Directory.Exists(target)).IsFalse();
        }
        await Assert.That(File.Exists(FileAt("outside"))).IsFalse();
    }
}
