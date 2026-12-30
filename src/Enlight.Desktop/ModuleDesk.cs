using System.Security.Cryptography;
using System.Text;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Enlight.Plugin.Hosting;
using Enlight.Storage;
using Microsoft.Data.Sqlite;

/// <summary>One module as this device and the open course know it.</summary>
/// <param name="Installed">The packages of it here, newest first. Empty for a bundled module.</param>
/// <param name="Pin">What the course locks, or null.</param>
/// <param name="State">What it does for the open course, or why it does nothing.</param>
internal sealed record ModuleRow(
    string Id, string Name, string Publisher, PluginPackage[] Installed, string[] Versions, ModulePin? Pin,
    string State, string[] Permissions, string[] Unapproved, string[] Needs, string[] Dependents, int Activities,
    bool Denied);

/// <summary>
/// The module manager behind the window: what is installed on this device and what the open course uses.
/// Discovery is offline. Only the compiled tools are activated when opening the editor.
/// </summary>
internal sealed class ModuleDesk(
    string preferences, bool releaseBuild, IReadOnlyList<BundledPlugin>? bundled = null)
{
    public bool SafeMode { get; set; }
    public DesktopModules Tools { get; } = new();
    private IReadOnlyList<BundledPlugin> Registry => bundled ?? Tools.Registry;
    public bool BuiltIn(string id) => bundled is null && Tools.Owns(id);

    // The editor already treats absent built-in pins as on. Store only explicit opt-outs.
    public ModulePin[] NewCoursePins()
    {
        var off = Device.Rules.OffForNewCourses;
        return [.. Tools.Effective([]).Where(p => BuiltIn(p.ModuleId) && off.Contains(p.ModuleId))
            .Select(p => p with { Enabled = false })];
    }

    // Only course code participates in package trust. Changing an editor preference never grants it.
    public ModulePin[] CoursePins(Desk desk) => [.. desk.Pins.Where(p => !BuiltIn(p.ModuleId))];
    public bool UsesPackages(Desk desk) => CoursePins(desk).Any(p => p.Enabled);

    public void Refresh(Desk desk)
    {
        if (bundled is null) Tools.Refresh(desk.Pins, Device.Rules.Denied, SafeMode);
    }

    public void SetBlocked(Desk? desk, string id, bool blocked)
    {
        if (blocked) Device.Deny(id);
        else Device.Allow(id);
        if (desk is not null && BuiltIn(id)) Refresh(desk);
    }

    /// <summary>The worker that runs the code of installed packages, as the installation ships it.</summary>
    public static string Worker { get; } =
        Path.Combine(AppContext.BaseDirectory, "scripts", "Enlight.Scripting.Worker.exe");

    public ModuleStore Store { get; } = new(Path.Combine(preferences, "modules"));
    public DeviceModules Device { get; } = new(Path.Combine(preferences, "modules.json"));
    public bool ReleaseBuild => releaseBuild;

    public SigningPolicy Policy
    {
        get
        {
            var rules = Device.Rules;
            return new(rules.Publishers, rules.DeveloperMode, releaseBuild);
        }
    }

    public AvailableModule[] Available() =>
    [
        .. Registry.Select(b => new AvailableModule(b.Manifest)),
        .. Store.Discover(Policy).Packages.Where(p => !BuiltIn(p.Manifest.Id)).Select(p => new AvailableModule(p.Manifest, p)),
    ];

    /// <summary>Every module installed here or locked by the course, that matches the search.</summary>
    public ModuleRow[] Rows(Desk? desk, string query = "")
    {
        var available = Available();
        var pins = desk is null ? [] : bundled is null ? Tools.Effective(desk.Pins) : desk.Pins;
        var plan = desk is null ? null : Plan(desk);
        var denied = Device.Rules.Denied;
        return
        [
            .. available.Select(a => a.Manifest.Id).Concat(pins.Select(p => p.ModuleId)).Distinct()
                .Select(id =>
                {
                    var versions = available.Where(a => a.Manifest.Id == id)
                        .OrderByDescending(a => a.Manifest.Version, ModuleVersions.Order).ToArray();
                    var pin = pins.FirstOrDefault(p => p.ModuleId == id);
                    // What the course locks is described, or else the newest there is.
                    var manifest = (versions.FirstOrDefault(a => a.Manifest.Version == pin?.Version)
                        ?? versions.FirstOrDefault())?.Manifest;
                    var state = desk is null ? (denied.Contains(id) ? "Blocked on this device" : "Installed")
                        : pin is null ? "Not used by this course"
                        : !pin.Enabled ? $"Off in this course ({pin.Version} kept)"
                        : denied.Contains(id) ? "Blocked on this device"
                        : BuiltIn(id) && SafeMode ? $"Paused in safe mode, {pin.Version}"
                        : BuiltIn(id) ? Tools.Active(id) ? $"On, {pin.Version}" : $"Unavailable, {pin.Version}"
                        : plan!.Unavailable(id) is { } why ? $"{pin.Version} not running: {why}"
                        : $"On, {pin.Version}";
                    return new ModuleRow(
                        id, manifest?.Name ?? id, manifest?.Publisher ?? "Unknown",
                        [.. versions.Where(v => v.Package is not null).Select(v => v.Package!)],
                        [.. versions.Select(v => v.Manifest.Version)], pin, state,
                        manifest?.Permissions ?? [],
                        desk is not null && versions.FirstOrDefault(v => v.Manifest == manifest)?.Package is { } package
                            ? PackagedModules.Unapproved(Device, desk.Course.Header.Id, package)
                            : [],
                        [.. manifest?.Dependencies.Select(d => $"{d.Id} {d.Version}") ?? []],
                        [.. available.Where(a => a.Manifest.Dependencies.Any(d => d.Id == id))
                            .Select(a => a.Manifest.Name).Distinct()],
                        desk?.Course.Nodes.Count(n => n.Activity?.ModuleId == id) ?? 0,
                        denied.Contains(id));
                })
                .Where(row => $"{row.Name} {row.Id} {row.Publisher}".Contains(query.Trim(), StringComparison.OrdinalIgnoreCase))
                .OrderBy(row => row.Name, StringComparer.OrdinalIgnoreCase).ThenBy(row => row.Id, StringComparer.Ordinal),
        ];
    }

    private CourseModulePlan Plan(Desk desk) => CourseModules.Plan(
        desk.Folder, desk.Course.Header.Id, CoursePins(desk), bundled ?? [], Store.Folder, Device, releaseBuild, SafeMode);

    /// <summary>
    /// What the course's modules say of it before it is published. Their code runs only for a course that is
    /// trusted here; one that cannot be checked is an error. Reads the desk before its first await.
    /// </summary>
    public async Task<IReadOnlyList<Finding>> CheckAsync(Desk desk, CourseContent course, string? worker = null)
    {
        var plan = Plan(desk);
        var runtime = new PackageRuntime(worker ?? Worker, plan, Device, () => course);
        var host = await CourseModules.StartAsync(
            plan, bundled ?? [], OperatingSystem.IsWindows() ? PackagedModules.Over(runtime) : null).ConfigureAwait(false);
        await using (host.ConfigureAwait(false))
        {
            return await PublishCheck.RunAsync(plan, host, course).ConfigureAwait(false);
        }
    }

    private (string Key, LearnerModule[] Modules)? player;

    /// <summary>The player code of the course's modules that this device may run, verified as it is read.</summary>
    public LearnerModule[] PlayerModules(Desk desk) =>
        UsesPackages(desk) ? global::Enlight.Plugin.Hosting.PlayerModules.Of(Plan(desk), Device) : [];

    /// <summary>
    /// The same for the editor, which asks after every edit: read once for each lock, and again after
    /// <see cref="ForgetPreviewModules"/>. None when they cannot be read.
    /// </summary>
    public LearnerModule[] EditorModules(Desk desk)
    {
        var key = $"{desk.Folder}|{SafeMode}|{string.Join('|', CoursePins(desk).Select(p => p.ToString()))}";
        if (player?.Key != key)
        {
            try { player = (key, PlayerModules(desk)); }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                return [];
            }
        }
        return player.Value.Modules;
    }

    /// <summary>For the preview: the modules and a folder of their files, named for their content.</summary>
    public (LearnerModule[] Modules, string Folder) PreviewModules(Desk desk)
    {
        var modules = EditorModules(desk);
        var files = PlayerDelivery.ModuleFiles(modules);
        if (files.Count == 0) return (modules, "");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var (path, content) in files)
        {
            hash.AppendData(Encoding.UTF8.GetBytes($"{path}\n{content.Length}\n"));
            hash.AppendData(content);
        }
        var folder = Path.Combine(preferences, "preview-modules", Convert.ToHexStringLower(hash.GetHashAndReset())[..16]);
        Directory.CreateDirectory(folder);
        foreach (var (path, content) in files)
        {
            var file = Path.Combine(folder, Path.GetFileName(path));
            // Never more trusted than what was just verified.
            if (!File.Exists(file) || !File.ReadAllBytes(file).AsSpan().SequenceEqual(content))
                File.WriteAllBytes(file, content);
        }
        return (modules, folder);
    }

    public void ForgetPreviewModules() => player = null;

    public bool IsTrusted(Desk desk) => Device.IsTrusted(desk.Folder, desk.Course.Header.Id, CoursePins(desk));

    public void Trust(Desk desk, bool trusted)
    {
        if (trusted) Device.Trust(desk.Folder, desk.Course.Header.Id, CoursePins(desk));
        else Device.Distrust(desk.Folder, desk.Course.Header.Id, CoursePins(desk));
    }

    public ModuleChange Use(Desk desk, string moduleId, string version)
    {
        // A package cannot acquire desktop entry points through a dependency.
        var available = Available().Where(m => BuiltIn(m.Manifest.Id) == BuiltIn(moduleId)).ToArray();
        return ModuleChange.Use(desk.Pins, available, desk.Course, moduleId, version);
    }

    public ModuleChange Disable(Desk desk, string moduleId)
    {
        var pins = desk.Pins;
        if (BuiltIn(moduleId) && !pins.Any(p => p.ModuleId == moduleId))
        {
            var implicitPin = Tools.Effective(pins).Single(p => p.ModuleId == moduleId);
            return ModuleChange.Disable([.. pins, implicitPin], Available(), desk.Course, moduleId)
                with { Before = pins };
        }
        return ModuleChange.Disable(pins, Available(), desk.Course, moduleId);
    }

    /// <summary>Writes a change that the author has seen. False when the course is not as it was then.</summary>
    public bool Apply(Desk desk, ModuleChange change)
    {
        if (change.Blocked is not null || desk.ReadOnly || !desk.Pins.SequenceEqual(change.Before))
        {
            return false;
        }

        // Trust belongs to the lock. The author changed it here, so a trusted course stays trusted.
        var trusted = IsTrusted(desk);
        desk.SetPins(change.After);
        if (change.Modules.Any(BuiltIn)) Refresh(desk);
        if (trusted) Trust(desk, true);
        return true;
    }

    /// <summary>The known courses that lock this package. Courses never opened here cannot be listed.</summary>
    public static string[] UsedBy(PluginPackage package, IEnumerable<string> courses) =>
    [
        .. courses.Where(folder =>
        {
            try
            {
                return Project.ReadOnly(folder).Pins.Any(p => p.ModuleId == package.Manifest.Id &&
                    p.Sha256 == package.Digest);
            }
            catch (Exception error) when (error is IOException or InvalidDataException or SqliteException
                                              or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
                return false;
            }
        }),
    ];
}
