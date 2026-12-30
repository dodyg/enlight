using Enlight.Contracts;
using Enlight.Plugin.Abstractions;

namespace Enlight.Plugin.Hosting;

public enum OpenMode
{
    /// <summary>The course is not trusted here. It can be read; no module runs.</summary>
    Restricted,

    /// <summary>Trusted, with optional modules left out.</summary>
    Safe,

    Trusted,
}

/// <summary>What opening one course would do. Making it runs no module code.</summary>
public sealed record CourseModulePlan(OpenMode Mode, Resolution Resolution, RejectedPackage[] Rejected)
{
    // Only a resolved course carries authority to run packages. A synthetic desktop plan has none.
    internal string? TrustKey { get; init; }
    internal Guid ProjectId { get; init; }
    internal bool ReleaseBuild { get; init; } = true;

    public const string Untrusted = "This course is not trusted on this device, so none of its modules run.";

    /// <summary>Why a module does not run for this course, or null when it can.</summary>
    public string? Unavailable(string moduleId) =>
        Resolution.Problems.FirstOrDefault(p => p.ModuleId == moduleId) is { } problem ? problem.Detail
        : Resolution.Order.All(m => m.Manifest.Id != moduleId) ? "The project does not use this module."
        : Mode == OpenMode.Restricted ? Untrusted
        : null;

    /// <summary>The activities that need a placeholder because their module does not run.</summary>
    public CourseNode[] Placeholders(CourseContent course) =>
        [.. course.Nodes.Where(n => n.Activity is { } activity && Unavailable(activity.ModuleId) is not null)];
}

public static class CourseModules
{
    /// <param name="folder">The folder of the course. Trust belongs to it.</param>
    /// <param name="packages">The folder of installed module packages.</param>
    public static CourseModulePlan Plan(
        string folder, Guid projectId, IReadOnlyList<ModulePin> pins, IReadOnlyList<BundledPlugin> bundled,
        string packages, DeviceModules device, bool releaseBuild, bool safeMode = false)
    {
        var rules = device.Rules;
        var (installed, rejected) = PluginPackages.Discover(
            packages, new(rules.Publishers, rules.DeveloperMode, releaseBuild));
        AvailableModule[] available =
        [
            .. bundled.Select(b => new AvailableModule(b.Manifest)),
            .. installed.Select(p => new AvailableModule(p.Manifest, p)),
        ];
        var resolution = ModuleResolver.Resolve(
            pins, available, rejected, rules.Denied.ToHashSet(StringComparer.Ordinal), safeMode);
        var trustKey = DeviceModules.Course(folder, projectId, pins);
        var mode = !rules.Trusted.Contains(trustKey) ? OpenMode.Restricted
            : safeMode ? OpenMode.Safe
            : OpenMode.Trusted;
        return new(mode, resolution, rejected)
        {
            TrustKey = trustKey, ProjectId = projectId, ReleaseBuild = releaseBuild,
        };
    }

    /// <summary>
    /// A host of this course alone, so that two courses can run different versions. A restricted course
    /// gets a host that knows no module.
    /// </summary>
    /// <param name="installed">
    /// How code of a package is run, see <see cref="PackagedModules"/>. Null leaves packages out.
    /// </param>
    public static async Task<PluginHost> StartAsync(
        CourseModulePlan plan, IReadOnlyList<BundledPlugin> bundled,
        Func<PluginPackage, Func<IEnlightPlugin>?>? installed = null, TimeProvider? time = null)
    {
        var registry = new List<BundledPlugin>();
        foreach (var module in plan.Mode == OpenMode.Restricted ? [] : plan.Resolution.Order)
        {
            var create = module.Package is null
                ? bundled.Single(b => b.Manifest.Id == module.Manifest.Id).Create
                : installed?.Invoke(module.Package);
            if (create is not null)
            {
                registry.Add(new(module.Manifest, create));
            }
        }

        var host = new PluginHost(registry, plan.Mode == OpenMode.Safe, time);
        // In the order of the resolution. Where one does not start, those that need it are refused.
        foreach (var plugin in registry)
        {
            await host.ActivateAsync(plugin.Manifest.Id).ConfigureAwait(false);
        }

        return host;
    }
}
