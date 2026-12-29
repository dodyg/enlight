using Enlight.Contracts;
using Enlight.Plugin.Abstractions;

namespace Enlight.Plugin.Hosting;

/// <summary>
/// What the modules of a course say before it is published. Every enabled module that the project locks
/// has to have run its checks, whether or not anything of it was opened; one that could not is an error.
/// </summary>
public static class PublishCheck
{
    public static async Task<IReadOnlyList<Finding>> RunAsync(
        CourseModulePlan plan, PluginHost host, CourseContent course)
    {
        var findings = new List<Finding>();
        foreach (var problem in plan.Resolution.Problems)
        {
            findings.Add(Blocked(problem.ModuleId, problem.Detail));
        }

        var validators = host.Of<ValidatorContribution>();
        var activities = host.Of<ActivityContribution>();
        foreach (var module in plan.Resolution.Order)
        {
            var id = module.Manifest.Id;
            if (plan.Mode == OpenMode.Restricted)
            {
                findings.Add(Blocked(id, CourseModulePlan.Untrusted));
                continue;
            }

            foreach (var declared in module.Manifest.Contributes)
            {
                if (declared.Kind == ContributionKind.Validator)
                {
                    var validator = validators.FirstOrDefault(v => v.ModuleId == id && v.Contribution.Id == declared.Id)
                        ?.Contribution;
                    findings.AddRange(validator is null
                        ? [Blocked(id, "Its validator is not running.")]
                        : await host.RunAsync(
                            validator, () => validator.Validate(course),
                            [Blocked(id, "Its validator failed.")]).ConfigureAwait(false));
                }
            }
        }

        // An activity whose module does not run is never left out quietly.
        foreach (var node in course.Nodes)
        {
            if (node.Activity is not { } activity)
            {
                continue;
            }

            var type = activities.FirstOrDefault(a => a.ModuleId == activity.ModuleId)?.Contribution;
            // The player's own activities have no module to run. The course rules check them.
            if (type is null && LearnerContract.IsBuiltIn(activity.ModuleId))
            {
                continue;
            }

            var found = type is null
                ? [Blocked(activity.ModuleId, "The module of this activity is not running.")]
                : await host.RunAsync(
                    type, () => type.Validate(activity),
                    [Blocked(activity.ModuleId, "The activity could not be checked.")]).ConfigureAwait(false);
            // The type is not told which page it looks at.
            findings.AddRange(found.Select(f => f with { NodeId = node.Id }));
        }

        return findings;
    }

    private static Finding Blocked(string moduleId, string detail) => new(
        FindingSeverity.Error, "module-check-unavailable", null, $"{moduleId}: {detail}",
        "Trust the course, approve what the module asks for, or repair or remove the module.");
}
