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
/// Installing works without a network and nothing here runs module code.
/// </summary>
internal sealed class ModuleDesk(
    string preferences, bool releaseBuild, IReadOnlyList<BundledPlugin>? bundled = null)
{
    private readonly IReadOnlyList<BundledPlugin> registry = bundled ?? BundledPlugins.All;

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
        .. registry.Select(b => new AvailableModule(b.Manifest)),
        .. Store.Discover(Policy).Packages.Select(p => new AvailableModule(p.Manifest, p)),
    ];

    /// <summary>Every module installed here or locked by the course, that matches the search.</summary>
    public ModuleRow[] Rows(Desk? desk, string query = "")
    {
        var available = Available();
        var pins = desk?.Pins ?? [];
        var plan = desk is null ? null : Plan(desk, pins);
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

    private CourseModulePlan Plan(Desk desk, ModulePin[] pins) => CourseModules.Plan(
        desk.Folder, desk.Course.Header.Id, pins, registry, Store.Folder, Device, releaseBuild);

    public bool IsTrusted(Desk desk) => Device.IsTrusted(desk.Folder, desk.Course.Header.Id, desk.Pins);

    public void Trust(Desk desk, bool trusted)
    {
        if (trusted) Device.Trust(desk.Folder, desk.Course.Header.Id, desk.Pins);
        else Device.Distrust(desk.Folder, desk.Course.Header.Id, desk.Pins);
    }

    public ModuleChange Use(Desk desk, string moduleId, string version) =>
        ModuleChange.Use(desk.Pins, Available(), desk.Course, moduleId, version);

    public ModuleChange Disable(Desk desk, string moduleId) =>
        ModuleChange.Disable(desk.Pins, Available(), desk.Course, moduleId);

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
