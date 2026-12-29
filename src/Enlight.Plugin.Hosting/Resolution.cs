using Enlight.Contracts;
using Enlight.Plugin.Abstractions;

namespace Enlight.Plugin.Hosting;

/// <summary>A module that this device has: compiled in, or a verified package.</summary>
/// <param name="Package">Null for a bundled module.</param>
public sealed record AvailableModule(PluginManifest Manifest, PluginPackage? Package = null);

/// <param name="Category">
/// <c>lock</c>, <c>missing</c>, <c>version</c>, <c>checksum</c>, <c>signature</c>, <c>invalid</c>,
/// <c>denied</c>, <c>incompatible</c>, <c>safe-mode</c>, <c>conflict</c>, <c>cycle</c> or <c>dependency</c>.
/// </param>
/// <param name="Trace">The chain of modules from this one to the cause.</param>
public sealed record ResolutionProblem(string ModuleId, string Category, string Detail, string[] Trace);

/// <param name="Order">What can start, each module after those it needs.</param>
/// <param name="Found">
/// Every locked module that this device has, startable or not, for showing what it needs and asks for.
/// </param>
public sealed record Resolution(AvailableModule[] Order, AvailableModule[] Found, ResolutionProblem[] Problems);

/// <summary>
/// Matches the lock of a project with what a device has. It chooses nothing: only what is pinned and
/// enabled starts, and a dependency has to be pinned too. A module with a problem is left out with all
/// that need it, the rest stay. No module code runs.
/// </summary>
public static class ModuleResolver
{
    /// <param name="denied">Modules that this device does not run whatever a project asks.</param>
    public static Resolution Resolve(
        IEnumerable<ModulePin> pins, IReadOnlyList<AvailableModule> available,
        IReadOnlyList<RejectedPackage>? rejected = null, IReadOnlySet<string>? denied = null, bool safeMode = false)
    {
        var problems = new Dictionary<string, ResolutionProblem>(StringComparer.Ordinal);
        var chosen = new SortedDictionary<string, AvailableModule>(StringComparer.Ordinal);
        var found = new List<AvailableModule>();

        void Fail(string id, string category, string detail, params string[] trace) =>
            problems.TryAdd(id, new(id, category, detail, trace));

        foreach (var same in pins.Where(p => p.Enabled).GroupBy(p => p.ModuleId, StringComparer.Ordinal))
        {
            var pin = same.First();
            var name = $"{pin.ModuleId} {pin.Version}";
            if (same.Skip(1).Any())
            {
                Fail(pin.ModuleId, "lock", "The lock names this module twice.", name);
                continue;
            }

            var candidates = available.Where(a => a.Manifest.Id == pin.ModuleId).ToArray();
            // A bundled ID belongs to the application: no package can stand in for it. Its checksum is not
            // compared, as its code is that of the installed application.
            var bundled = candidates.FirstOrDefault(a => a.Package is null);
            var match = bundled is not null
                ? bundled.Manifest.Version == pin.Version ? bundled : null
                : candidates.FirstOrDefault(a => a.Manifest.Version == pin.Version && a.Package!.Digest == pin.Sha256);
            if (match is null)
            {
                var refused = rejected?.FirstOrDefault(r => r.ModuleId == pin.ModuleId);
                if (bundled is null && candidates.Any(a => a.Manifest.Version == pin.Version))
                {
                    Fail(pin.ModuleId, "checksum", "Its content differs from what the project locked.", name);
                }
                else if (bundled is null && refused is not null)
                {
                    Fail(pin.ModuleId, refused.Category, refused.Detail, name);
                }
                else if (candidates.Length > 0)
                {
                    Fail(pin.ModuleId, "version",
                        $"The project locked {pin.Version}; this device has {string.Join(", ", candidates.Select(c => c.Manifest.Version).Distinct())}.",
                        name);
                }
                else
                {
                    Fail(pin.ModuleId, "missing", "This device does not have the module.", name);
                }

                continue;
            }

            found.Add(match);
            var manifest = match.Manifest;
            if (denied?.Contains(pin.ModuleId) == true)
            {
                Fail(pin.ModuleId, "denied", "This device does not allow the module.", name);
            }
            else if (PluginApi.Current < manifest.HostApi.Min || PluginApi.Current > manifest.HostApi.Max)
            {
                Fail(pin.ModuleId, "incompatible",
                    $"It needs API {manifest.HostApi.Min} to {manifest.HostApi.Max}; this is {PluginApi.Current}.", name);
            }
            else if (safeMode && manifest.Optional)
            {
                Fail(pin.ModuleId, "safe-mode", "Optional modules are off in safe mode.", name);
            }
            else
            {
                chosen.Add(pin.ModuleId, match);
            }
        }

        // Neither side of a conflict is preferred.
        foreach (var (id, module) in chosen)
        {
            foreach (var other in module.Manifest.Conflicts.Where(chosen.ContainsKey))
            {
                var left = $"{id} {module.Manifest.Version}";
                var right = $"{other} {chosen[other].Manifest.Version}";
                Fail(id, "conflict", $"{id} and {other} exclude each other.", left, right);
                Fail(other, "conflict", $"{id} and {other} exclude each other.", right, left);
            }
        }

        var order = new List<AvailableModule>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var path = new List<string>();

        string Name(string id) => $"{id} {chosen[id].Manifest.Version}";

        void Visit(string id)
        {
            if (!seen.Add(id))
            {
                return;
            }

            path.Add(id);
            foreach (var needed in chosen[id].Manifest.Dependencies.OrderBy(d => d.Id, StringComparer.Ordinal))
            {
                var loop = path.IndexOf(needed.Id);
                if (loop >= 0)
                {
                    var ring = path[loop..];
                    for (var at = 0; at < ring.Count; at++)
                    {
                        string[] trace = [.. ring[at..].Concat(ring[..at]).Append(ring[at]).Select(Name)];
                        Fail(ring[at], "cycle", "Its dependencies lead back to itself.", trace);
                    }

                    continue;
                }

                var asked = $"{needed.Id} {needed.Version}";
                if (chosen.ContainsKey(needed.Id))
                {
                    Visit(needed.Id);
                }

                if (problems.TryGetValue(needed.Id, out var cause))
                {
                    Fail(id, "dependency", $"It needs {asked}: {cause.Detail}", [Name(id), .. cause.Trace]);
                }
                else if (!chosen.TryGetValue(needed.Id, out var there))
                {
                    Fail(id, "dependency", $"It needs {asked}, which the project does not lock.",
                        Name(id), asked + " (not locked)");
                }
                else if (!ModuleVersions.Satisfies(there.Manifest.Version, needed.Version))
                {
                    Fail(id, "dependency", $"It needs {asked}; the project locked {there.Manifest.Version}.",
                        Name(id), $"{asked} (locked {there.Manifest.Version})");
                }
            }

            path.RemoveAt(path.Count - 1);
            if (!problems.ContainsKey(id))
            {
                order.Add(chosen[id]);
            }
        }

        foreach (var id in chosen.Keys)
        {
            Visit(id);
        }

        return new([.. order], [.. found], [.. problems.Values.OrderBy(p => p.ModuleId, StringComparer.Ordinal)]);
    }
}
