using System.Text;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;

namespace Enlight.Plugin.Hosting;

/// <summary>
/// The player code of a course's packages. Reading it runs none of it: it takes a trusted course, a locked and
/// enabled module and a package that still has the locked content under the signing rules of now.
/// </summary>
public static class PlayerModules
{
    public static LearnerModule[] Of(CourseModulePlan plan, DeviceModules device)
    {
        var rules = device.Rules;
        if (plan.Mode == OpenMode.Restricted || plan.TrustKey is null || !rules.Trusted.Contains(plan.TrustKey))
        {
            return [];
        }

        var found = new List<LearnerModule>();
        var policy = new SigningPolicy(rules.Publishers, rules.DeveloperMode, plan.ReleaseBuild);
        foreach (var module in plan.Resolution.Order)
        {
            var manifest = module.Manifest;
            var activity = manifest.Contributes.FirstOrDefault(c => c.Kind == ContributionKind.Activity)?.Activity;
            if (module.Package is not { } package || activity?.Learner is not { } fields ||
                manifest.Entry.Player is not { } entry || rules.Denied.Contains(manifest.Id))
            {
                continue;
            }

            try
            {
                var code = Encoding.UTF8.GetBytes(PluginPackages.ReadText(package, entry, policy));
                found.Add(new(
                    manifest.Id, manifest.Name, manifest.Version, manifest.Publisher, manifest.License,
                    activity.SchemaVersion, activity.Triggers, activity.MaxStateCharacters, fields, code));
            }
            catch (InvalidDataException)
            {
                // Changed, unsigned or unreadable now: the activity is shown as unavailable.
            }
        }

        return [.. found];
    }
}
