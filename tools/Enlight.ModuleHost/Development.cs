using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Enlight.Plugin.Abstractions;
using Enlight.Plugin.Hosting;

internal static class Development
{
    internal static int Run(Action command)
    {
        try { command(); return 0; }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException
            or ArgumentException or JsonException or CryptographicException)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
    }

    internal static void Create(string folder, string id)
    {
        var manifest = new PluginManifest(1, id, "Note", "Sample", "MIT", "1.0.0", new(1, 1))
        {
            DataSchemaVersion = 1, Optional = true, Entry = new("editor/main.js", "player/main.js"),
            Contributes = [new(ContributionKind.Activity, id, "Note", Activity: new(
                1, ["completed"], 0, new() { ["note"] = "text" },
                new(1, [new("note", "Note text", "Write a message for the learner.", "trim")])))]
        };
        if (ManifestRules.Problem(manifest) is { } issue) throw new InvalidDataException(issue);
        if (Directory.Exists(folder) || File.Exists(folder)) throw new IOException("Choose a new folder.");
        Directory.CreateDirectory(Path.Combine(folder, "editor"));
        Directory.CreateDirectory(Path.Combine(folder, "player"));
        File.WriteAllBytes(Path.Combine(folder, "manifest.json"),
            JsonSerializer.SerializeToUtf8Bytes(manifest, PluginJson.Default.PluginManifest));
        File.WriteAllText(Path.Combine(folder, "editor", "main.js"), $"enlight.activity(\"{id}\", () => []);");
        File.WriteAllText(Path.Combine(folder, "player", "main.js"),
            "enlightComponent(({root, data, complete}) => { root.textContent = data.note; complete(); });");
        File.WriteAllText(Path.Combine(folder, "sample.json"), """{"note":"Welcome"}""");
        Lint(folder);
    }

    internal static void Lint(string source)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine(root.FullName, "check.enlplugin");
            ModuleStore.Pack(source, file);
            var (package, error) = PluginPackages.Verify(file, new([], DeveloperMode: true, ReleaseBuild: false));
            if (package == null) throw new InvalidDataException(error!.Detail);
            Report(package);
        }
        finally { root.Delete(true); }
    }

    private static void Report(PluginPackage package)
    {
        var m = package.Manifest;
        Console.WriteLine($"{m.Id} {m.Version} | API {m.HostApi.Min}..{m.HostApi.Max} | permissions {string.Join(", ", m.Permissions)}");
        foreach (var c in m.Contributes) Console.WriteLine($"  {c.Kind} {c.Id}");
        foreach (var dep in m.Dependencies) Console.WriteLine($"  requires {dep.Id} {dep.Version}");
        if (PluginApi.Current < m.HostApi.Min || PluginApi.Current > m.HostApi.Max)
            throw new InvalidDataException($"Incompatible with API {PluginApi.Current}.");
    }

    // One publisher per repository. Verification recomputes the complete inventory before displaying it.
    internal static void Catalog(string folder, string publisher, string pem, bool sign)
    {
        using var key = ECDsa.Create();
        key.ImportFromPem(File.ReadAllText(pem));
        var policy = new SigningPolicy([new(publisher, key.ExportSubjectPublicKeyInfoPem())], false, true);
        var (packages, errors) = PluginPackages.Discover(folder, policy);
        if (errors.Length > 0) throw new InvalidDataException(errors[0].Detail);
        if (packages.Length == 0) throw new InvalidDataException("No signed packages found.");
        var entries = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var package in packages)
        {
            var m = package.Manifest;
            if (!entries.TryAdd($"{m.Id}@{m.Version}", package.Digest))
                throw new InvalidDataException("Duplicate package identity.");
        }
        var listing = Encoding.UTF8.GetBytes("enlight-catalog-v1\n" +
            string.Join("\n", entries.Select(p => $"{p.Key} {p.Value}")));
        var signature = Path.Combine(folder, "catalog.sig");
        if (!sign && !key.VerifyData(listing, File.ReadAllBytes(signature), HashAlgorithmName.SHA256))
            throw new InvalidDataException("Catalog signature does not match the package set.");
        foreach (var package in packages) Report(package);
        if (sign) File.WriteAllBytes(signature, key.SignData(listing, HashAlgorithmName.SHA256));
        Console.WriteLine($"{entries.Count} packages. No installation or permission changes.");
    }
}
