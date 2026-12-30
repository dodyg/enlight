using Enlight.Contracts;
using Enlight.Plugin.Abstractions;

namespace Enlight.Plugin.Hosting;

/// <summary>
/// What a change to the modules of a course would do, shown before it is made. Nothing is written until
/// <see cref="After"/> replaces <see cref="Before"/>, so that leaving it is cancelling it.
/// </summary>
/// <param name="Modules">Those turned on, off or to another version.</param>
/// <param name="Affected">The activities of the course that stop working or start to work differently.</param>
/// <param name="LostTargets">Publishing targets that no longer are offered.</param>
/// <param name="Blocked">Why it cannot be made, or null.</param>
public sealed record ModuleChange(
    ModulePin[] Before, ModulePin[] After, string[] Modules, Guid[] Affected, string[] LostTargets,
    string? Blocked = null)
{
    /// <summary>
    /// Turns one version of a module on, with what it needs. Upgrading and rolling back are the same
    /// with another version.
    /// </summary>
    public static ModuleChange Use(
        ModulePin[] pins, IReadOnlyList<AvailableModule> available, CourseContent course, string moduleId,
        string version)
    {
        ModuleChange No(string why) => new(pins, pins, [], [], [], why);
        var after = pins.ToDictionary(p => p.ModuleId, StringComparer.Ordinal);
        var changed = new SortedSet<string>(StringComparer.Ordinal);
        var waiting = new Queue<AvailableModule>();
        if (available.FirstOrDefault(a => a.Manifest.Id == moduleId && a.Manifest.Version == version) is not { } chosen)
        {
            return No($"This device does not have {moduleId} {version}.");
        }

        void Take(AvailableModule module)
        {
            var pin = Pin(module);
            if (after.GetValueOrDefault(pin.ModuleId) != pin)
            {
                after[pin.ModuleId] = pin;
                changed.Add(pin.ModuleId);
                waiting.Enqueue(module);
            }
        }

        Take(chosen);
        while (waiting.TryDequeue(out var module))
        {
            foreach (var needed in module.Manifest.Dependencies)
            {
                if (after.TryGetValue(needed.Id, out var there) && there.Enabled &&
                    ModuleVersions.Satisfies(there.Version, needed.Version))
                {
                    continue;
                }

                var fit = available
                    .Where(a => a.Manifest.Id == needed.Id && ModuleVersions.Satisfies(a.Manifest.Version, needed.Version))
                    .OrderByDescending(a => a.Manifest.Version, ModuleVersions.Order)
                    .FirstOrDefault();
                if (fit is null)
                {
                    return No($"{module.Manifest.Id} needs {needed.Id} {needed.Version}, which this device does not have.");
                }

                Take(fit);
            }
        }

        ModulePin[] next = [.. after.Values.OrderBy(p => p.ModuleId, StringComparer.Ordinal)];
        // What was wrong before and is not touched does not stand in the way.
        var known = ModuleResolver.Resolve(pins, available).Problems.Select(p => p.ModuleId).ToHashSet();
        if (ModuleResolver.Resolve(next, available).Problems
            .FirstOrDefault(p => changed.Contains(p.ModuleId) || !known.Contains(p.ModuleId)) is { } problem)
        {
            return No($"{problem.ModuleId}: {problem.Detail}");
        }

        var affected = course.Nodes.Where(n => n.Activity is { } a && changed.Contains(a.ModuleId)).ToArray();
        foreach (var node in affected)
        {
            var manifest = available.First(a => Pin(a) == after[node.Activity!.ModuleId]).Manifest;
            var stored = node.Activity!.SchemaVersion;
            // A migration declaration alone cannot transform a saved payload. Keep the old lock
            // until a migration can commit both the data and the new lock together.
            var declaration = manifest.Contributes.FirstOrDefault(c => c.Kind == ContributionKind.Activity);
            if (declaration is null || declaration.Activity is { } type && type.SchemaVersion != stored)
            {
                return No($"{manifest.Id} {manifest.Version} cannot read the data of version {stored} in \"{node.Title}\".");
            }
        }

        return new(pins, next, [.. changed], [.. affected.Select(n => n.Id)], []);
    }

    /// <summary>Turns a module off, and every module that needs it. Their pins stay, so they can return.</summary>
    public static ModuleChange Disable(
        ModulePin[] pins, IReadOnlyList<AvailableModule> available, CourseContent course, string moduleId)
    {
        var manifests = pins.Where(p => p.Enabled)
            .Select(p => available.FirstOrDefault(a => a.Manifest.Id == p.ModuleId && a.Manifest.Version == p.Version))
            .OfType<AvailableModule>()
            .Select(a => a.Manifest)
            .ToArray();
        var off = new SortedSet<string>(StringComparer.Ordinal) { moduleId };
        while (manifests.FirstOrDefault(m => !off.Contains(m.Id) && m.Dependencies.Any(d => off.Contains(d.Id)))
            is { } dependent)
        {
            off.Add(dependent.Id);
        }

        return new(
            pins,
            [.. pins.Select(p => off.Contains(p.ModuleId) ? p with { Enabled = false } : p)],
            [.. off],
            [.. course.Nodes.Where(n => n.Activity is { } a && off.Contains(a.ModuleId)).Select(n => n.Id)],
            [.. manifests.Where(m => off.Contains(m.Id)).SelectMany(m => m.Targets).Distinct().Order(StringComparer.Ordinal)]);
    }

    /// <summary>What a project locks for a module. A bundled one is identified by its manifest.</summary>
    public static ModulePin Pin(AvailableModule module) => new(
        module.Manifest.Id, module.Manifest.Version,
        module.Package?.Digest ?? Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
            System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(module.Manifest, PluginJson.Default.PluginManifest))),
        true);
}
