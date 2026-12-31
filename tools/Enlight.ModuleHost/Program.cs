using System.Security.Cryptography;
using System.Text.Json;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Enlight.Plugin.Hosting;

// The local test host of the module SDK, see docs/module-sdk.md.
return args switch
{
    ["pack", var source, var package] => Pack(source, package, null),
    ["pack", var source, var package, "--key", var key] => Pack(source, package, key),
    ["console", var source, "--worker", var worker] when OperatingSystem.IsWindows() =>
        await Sandbox(source, worker),
    ["test", var source, "--worker", var worker] when OperatingSystem.IsWindows() => await Test(source, worker),
    ["new", var folder, var id] => Development.Run(() => Development.Create(folder, id)),
    ["lint", var source] => Development.Run(() => Development.Lint(source)),
    ["catalog", var folder, var publisher, "--key", var key] =>
        Development.Run(() => Development.Catalog(folder, publisher, key, true)),
    ["verify", var folder, var publisher, "--public", var key] =>
        Development.Run(() => Development.Catalog(folder, publisher, key, false)),
    _ => Usage(),
};

static int Usage()
{
    Console.Error.WriteLine("""
        new <new folder> <reverse.domain.id>
        lint <module folder>
        catalog <repository folder> <publisher> --key <private key.pem>
        verify <repository folder> <publisher> --public <public key.pem>
        pack <module folder> <file.enlplugin> [--key <private key.pem>]
        console <module folder> --worker <Enlight.Scripting.Worker.exe>
        test <module folder> --worker <Enlight.Scripting.Worker.exe>
        """);
    return 2;
}

static int Pack(string source, string package, string? keyFile)
{
    try
    {
        if (keyFile is null)
        {
            ModuleStore.Pack(source, package);
            Console.WriteLine("Unsigned: it loads only in developer mode, never in a release build.");
        }
        else
        {
            using var key = ECDsa.Create();
            key.ImportFromPem(File.ReadAllText(keyFile));
            ModuleStore.Pack(source, package, listing => key.SignData(listing, HashAlgorithmName.SHA256));
        }

        return 0;
    }
    catch (Exception error) when (error is IOException or InvalidDataException or CryptographicException
                                      or ArgumentException)
    {
        Console.Error.WriteLine(error.Message);
        return 1;
    }
}

[System.Runtime.Versioning.SupportedOSPlatform("windows")]
static async Task<int> Sandbox(string source, string worker)
{
    Console.WriteLine("Local sandbox. Commands: lint, test, quit. Each test reloads the folder on a fresh temporary device.");
    while (true)
    {
        Console.Write("> ");
        switch (Console.ReadLine()?.Trim())
        {
            case null or "quit": return 0;
            case "lint": Development.Run(() => Development.Lint(source)); break;
            case "test": Console.WriteLine(await Test(source, worker) == 0 ? "Passed." : "Failed."); break;
            default: Console.WriteLine("Use lint, test or quit."); break;
        }
    }
}

// Installs the folder into a throwaway device, puts one activity of it in a course and runs what publishing
// runs, then its commands.
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
static async Task<int> Test(string source, string worker)
{
    var root = Directory.CreateTempSubdirectory("enlight-module-").FullName;
    try
    {
        var file = Path.Combine(root, "module.enlplugin");
        ModuleStore.Pack(source, file);
        var policy = new SigningPolicy([], DeveloperMode: true, ReleaseBuild: false);
        var store = new ModuleStore(Path.Combine(root, "store"));
        var package = store.Install(file, policy);
        var manifest = package.Manifest;
        var device = new DeviceModules(Path.Combine(root, "device.json"));
        device.SetDeveloperMode(true);

        var project = Guid.NewGuid();
        var page = Guid.NewGuid();
        var sample = Path.Combine(source, "sample.json");
        var course = new CourseContent(new(project, 0, "Module test"),
        [
            new(page, project, NodeKind.Page, "Page", 0, [], [], [], null),
        ], [], null);
        if (manifest.Contributes.FirstOrDefault(c => c.Kind == ContributionKind.Activity)?.Activity is { } type)
        {
            var article = Guid.NewGuid();
            var block = Guid.NewGuid();
            course = course with
            {
                Nodes =
                [
                    .. course.Nodes,
                    new(article, page, NodeKind.Article, "Article", 0, [], [], [], null),
                    new(block, article, NodeKind.Block, "Block", 0, [], [], [], null),
                    new(Guid.NewGuid(), block, NodeKind.Component, "Sample", 0, [], [], [],
                        new(manifest.Id, type.SchemaVersion, true, type.Triggers[0],
                            File.Exists(sample) ? File.ReadAllBytes(sample) : "{}"u8.ToArray())),
                ],
            };
        }

        ModulePin[] pins = [ModuleChange.Pin(new(manifest, package))];
        foreach (var permission in manifest.Permissions)
        {
            device.Approve(project, package.Digest, permission);
            Console.WriteLine($"Approved for this test: {permission}");
        }

        device.Trust(root, project, pins);
        var plan = CourseModules.Plan(root, project, pins, [], store.Folder, device, releaseBuild: false);
        if (manifest.Entry.Player is not null ||
            manifest.Contributes.Any(c => c.Activity?.Learner is not null))
        {
            var modules = PlayerModules.Of(plan, device);
            if (modules.Length != 1)
                throw new InvalidDataException("No verified player file and learner field declaration for this activity.");
            var projected = LearnerProjection.Create(course, modules);
            var activity = projected.Nodes.Single(n => n.Activity is not null).Activity!;
            Console.WriteLine($"Verified player file. Projected learner fields = {activity.Data.EnumerateObject().Count()}.");
        }

        await using var host = await CourseModules.StartAsync(plan, [], PackagedModules.Over(new(
            Path.GetFullPath(worker), plan, device, () => course,
            (_, text) => Console.WriteLine($"Notice: {text}"))));

        var findings = await PublishCheck.RunAsync(plan, host, course);
        foreach (var finding in findings)
        {
            Console.WriteLine($"{finding.Severity} {finding.Code}: {finding.Message} {finding.Repair}");
        }

        foreach (var command in host.Commands)
        {
            Console.WriteLine($"{command.Contribution.Id}: {await host.InvokeAsync(command.Contribution.Id) ?? "ran"}");
        }

        foreach (var failure in host.Failures)
        {
            Console.Error.WriteLine($"Failed: {failure.Category} {failure.Detail}");
        }

        return host.Failures.Count == 0 && !findings.Any(f => f.Severity == FindingSeverity.Error) ? 0 : 1;
    }
    catch (Exception error) when (error is IOException or InvalidDataException or JsonException)
    {
        Console.Error.WriteLine(error.Message);
        return 1;
    }
    finally
    {
        Directory.Delete(root, true);
    }
}
