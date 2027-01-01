using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Enlight.Plugin.Hosting;
using Enlight.Publishing;
using Enlight.Storage;

namespace Enlight.Tests;

// The SDK sample as an author has it: signed, installed, locked by a trusted course and holding one activity.
internal sealed class Checklist
{
    public const string Id = "dev.enlight.sample.checklist";

    /// <summary>In the payload, and declared by nobody: it may reach no learner.</summary>
    public const string Private = "PRIVATE-note";

    private readonly string root;
    private readonly ModuleStore store;

    public DeviceModules Device { get; }
    public TrustedPublisher Publisher { get; }
    public CourseContent Course { get; }
    public ModulePin[] Pins { get; }
    public Guid Node { get; } = Guid.NewGuid();
    public Guid Page { get; }
    public string Folder => Path.Combine(root, "course.enlight");

    private Checklist(string root, int? maxState)
    {
        this.root = root;
        var source = Path.Combine(root, "module");
        var sample = Path.Combine(AppContext.BaseDirectory, "sdk", "checklist");
        foreach (var file in Directory.EnumerateFiles(sample, "*", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(source, Path.GetRelativePath(sample, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
        if (maxState is { } most)
        {
            var path = Path.Combine(source, PluginPackages.Manifest);
            var manifest = JsonNode.Parse(File.ReadAllText(path))!;
            manifest["contributes"]![0]!["activity"]!["maxStateCharacters"] = most;
            File.WriteAllText(path, manifest.ToJsonString());
        }

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var archive = Path.Combine(root, "checklist.enlplugin");
        ModuleStore.Pack(source, archive, listing => key.SignData(listing, HashAlgorithmName.SHA256));
        Publisher = new("Sample", key.ExportSubjectPublicKeyInfoPem());
        Device = new(Path.Combine(root, "device.json"));
        Device.TrustPublisher(Publisher);
        store = new(Path.Combine(root, "store"));
        var package = store.Install(archive, new([Publisher], DeveloperMode: false, ReleaseBuild: true));
        Pins = [ModuleChange.Pin(new(package.Manifest, package))];

        var starter = Templates.Starter("Induction");
        Page = starter.Nodes.Single(n => n.Kind == NodeKind.Page && n.Title == "Marked walkways").Id;
        var quiz = starter.Nodes.Single(n => n.Activity?.ModuleId == Templates.QuizModule);
        Course = starter with
        {
            Nodes =
            [
                .. starter.Nodes,
                new(Node, quiz.ParentId, NodeKind.Component, "Before you start", 2, [], [], [],
                    new(Id, 1, true, "completed", Encoding.UTF8.GetBytes(
                        $$"""{"items":["Wear a helmet","Check the forklift"],"authorNote":"{{Private}}"}"""))),
            ],
        };
        Device.Trust(root, Course.Header.Id, Pins);
        Project.Create(Folder, Course).Dispose();
    }

    public static Checklist Install(string root, int? maxState = null) => new(root, maxState);

    public CourseModulePlan Plan(ModulePin[]? pins = null, bool safeMode = false) => CourseModules.Plan(
        root, Course.Header.Id, pins ?? Pins, [], store.Folder, Device, releaseBuild: true, safeMode);

    public LearnerModule[] Modules() => PlayerModules.Of(Plan(), Device);

    /// <summary>A snapshot of the course, with its modules' editor checks taken as passed.</summary>
    public Task<Preparation> Take(LearnerModule[]? modules = null, CourseContent? course = null) =>
        Snapshot.TakeAsync(new(course ?? Course, new(), Pins, Folder, SimulatedLms.Player,
            _ => Task.FromResult<IReadOnlyList<Finding>>([])) { Modules = modules ?? Modules() });

    public async Task<(PublishReport Report, Dictionary<string, byte[]> Files)> Publish(PublisherContribution publisher)
    {
        var taken = await Take();
        var output = Path.Combine(root, "out");
        var report = (await Enlight.Publishing.Publisher.PublishAsync(new(taken.Snapshot!, taken.Findings, Pins,
            [new(publisher, "1.0.0", new(publisher.Id, Guid.NewGuid(), 1, "{}"u8.ToArray()), "course.zip")],
            output, new HashSet<string>()), TimeProvider.System)).Single();
        if (report.Package is null) return (report, []);
        using var zip = ZipFile.OpenRead(Path.Combine(output, "course.zip"));
        return (report, zip.Entries.ToDictionary(e => e.FullName, e =>
        {
            using var stream = e.Open();
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            return bytes.ToArray();
        }));
    }
}
