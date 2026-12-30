using System.IO.Compression;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Enlight.Plugin.Hosting;
using Enlight.Publishing;
using Enlight.Storage;
using Microsoft.Extensions.Time.Testing;

namespace Enlight.Tests.B05;

// Publishing a course that uses a packaged module, asked as the window asks it.
[SupportedOSPlatform("windows")]
public sealed class ModuleCheckTests : IDisposable
{
    private const string Id = "dev.enlight.house";

    private readonly string root = Directory.CreateTempSubdirectory("enlight-b05m-").FullName;
    private readonly ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public void Dispose()
    {
        key.Dispose();
        Directory.Delete(root, true);
    }

    private static string Worker =>
        Environment.GetEnvironmentVariable("ENLIGHT_WORKER") is { } path && File.Exists(path)
            ? path
            : throw new InvalidOperationException("Run these through tools/Invoke-Checks.ps1 -Task B05.");

    private sealed class Immediate : IUiDispatcher
    {
        public void Post(Action action) => action();
    }

    private ModulePin Install(ModuleDesk modules, string severity)
    {
        var manifest = new PluginManifest(1, Id, "House rules", "Sample", "MIT", "1.0.0", new(1, 1))
        {
            Contributes = [new(ContributionKind.Validator, Id + ".rules", "House rules")],
            Entry = new("editor/main.js"),
        };
        var files = new Dictionary<string, byte[]>
        {
            [PluginPackages.Manifest] = JsonSerializer.SerializeToUtf8Bytes(manifest, PluginJson.Default.PluginManifest),
            ["editor/main.js"] = Encoding.UTF8.GetBytes($$"""
                enlight.validator("{{Id}}.rules", () =>
                    [{ severity: "{{severity}}", code: "house-rule", message: "House rule.", repair: "Follow it." }]);
                """),
        };
        var listing = JsonSerializer.SerializeToUtf8Bytes(
            new PackageChecksums([.. files.Select(f => new Enlight.Plugin.Hosting.PackageFile(
                f.Key, f.Value.Length, Convert.ToHexStringLower(SHA256.HashData(f.Value))))]),
            PackageJson.Default.PackageChecksums);
        files[PluginPackages.Checksums] = listing;
        files[PluginPackages.Signature] = key.SignData(listing, HashAlgorithmName.SHA256);
        Directory.CreateDirectory(modules.Store.Folder);
        var package = Path.Combine(modules.Store.Folder, severity + PluginPackages.Extension);
        using (var zip = ZipFile.Open(package, ZipArchiveMode.Create))
            foreach (var (name, content) in files)
            {
                using var entry = zip.CreateEntry(name).Open();
                entry.Write(content);
            }

        modules.Device.TrustPublisher(new("Sample", key.ExportSubjectPublicKeyInfoPem()));
        return new(Id, "1.0.0", Convert.ToHexStringLower(SHA256.HashData(listing)), true);
    }

    [Test]
    [Arguments("Warning")]
    [Arguments("Error")]
    public async Task A_locked_module_is_asked_when_its_course_is_published(string severity)
    {
        var folder = Path.Combine(root, "course.enlight");
        Project.Create(folder, Templates.Starter("Induction")).Dispose();
        using var desk = Desk.Open(folder, new Reactive.Timers(new FakeTimeProvider(), new Immediate()));
        var modules = new ModuleDesk(Path.Combine(root, "device"), releaseBuild: true, []);
        desk.SetPins([Install(modules, severity)]);

        Task<Preparation> Freeze(string worker) =>
            desk.FreezeAsync(SimulatedLms.Player, course => modules.CheckAsync(desk, course, worker));

        // Not trusted here: nothing of it runs, and that is not a pass.
        var untrusted = await Freeze(Worker);
        await Assert.That(untrusted.Snapshot).IsNull();
        await Assert.That(untrusted.Findings.Single().Message).Contains("not trusted");

        modules.Trust(desk, true);
        var missing = await Freeze(Worker + ".missing");
        await Assert.That(missing.Snapshot).IsNull();
        await Assert.That(missing.Findings.Single().Code).IsEqualTo("module-check-unavailable");

        var asked = await Freeze(Worker);
        await Assert.That(asked.Findings.Single().Code).IsEqualTo("house-rule");
        await Assert.That(asked.Snapshot is null).IsEqualTo(severity == "Error");
        if (asked.Snapshot is null) return;

        var releases = new ReleaseDesk(Path.Combine(root, "device", "publishing"), TimeProvider.System, Desk.Editions());
        var review = releases.Prepare(asked, desk.Pins, Targets.Builtin[0], [Targets.Scorm12]);
        await Assert.That(review.Warnings).IsEquivalentTo(new[] { "house-rule" });
        var report = (await releases.PublishAsync(
            review, Path.Combine(root, "out"), "induction", review.Warnings.ToHashSet())).Single();
        await Assert.That(report.Package).IsNotNull();
        await Assert.That(report.Modules).IsEquivalentTo(desk.Pins);
    }
}
