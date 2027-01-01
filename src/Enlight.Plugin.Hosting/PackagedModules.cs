using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Enlight.Scripting.Hosting;

namespace Enlight.Plugin.Hosting;

/// <summary>What the worker side of a course needs.</summary>
/// <param name="Worker">The worker executable of this installation.</param>
/// <param name="Course">The committed course, for a module that may read it. Null when none is open.</param>
/// <param name="Notify">Text that a module wants the author to see.</param>
public sealed record PackageRuntime(
    string Worker, CourseModulePlan Plan, DeviceModules Device,
    Func<CourseContent?>? Course = null, Action<string, string>? Notify = null)
{
    public WorkerLimits Limits { get; init; } = new();
}

/// <summary>
/// Puts the code of an installed package behind the same contributions that a bundled module registers.
/// Activation runs nothing: what is registered comes from the manifest, and a worker starts only when a
/// contribution is used. Each use runs the code afresh, after the package is verified again.
/// </summary>
public static class PackagedModules
{
    /// <summary>What a module can ask for. Each has to be approved for the project and package content.</summary>
    public const string ReadCourse = "course.read";

    private const int MostFindings = 100;
    private const int MostText = 1000;
    private const int MostNotes = 20;

    /// <summary>For <see cref="CourseModules.StartAsync"/>.</summary>
    [SupportedOSPlatform("windows")]
    public static Func<PluginPackage, Func<IEnlightPlugin>?> Over(PackageRuntime runtime) =>
        package => () => new Proxy(runtime, package);

    /// <summary>What a module asks for and has not been given.</summary>
    public static string[] Unapproved(DeviceModules device, Guid projectId, PluginPackage package) =>
        [.. package.Manifest.Permissions.Where(p => !device.Approved(projectId, package.Digest, p))];

    [SupportedOSPlatform("windows")]
    private sealed class Proxy(PackageRuntime runtime, PluginPackage package) : IEnlightPlugin
    {
        private CancellationToken lifetime;

        private PluginManifest Manifest => package.Manifest;

        public ValueTask ActivateAsync(IPluginContext context, CancellationToken cancellation)
        {
            lifetime = context.Lifetime;
            if (Manifest.Permissions.Any(p => p != ReadCourse))
            {
                throw new NotSupportedException("It asks for a permission that this build does not have.");
            }

            if (Manifest.Entry.Editor is null && Manifest.Contributes.Length > 0)
            {
                throw new NotSupportedException("It has contributions and no code.");
            }

            foreach (var declared in Manifest.Contributes)
            {
                context.Add(For(declared));
            }

            return ValueTask.CompletedTask;
        }

        public ValueTask DeactivateAsync() => ValueTask.CompletedTask;

        private Contribution For(ContributionDeclaration declared) => declared switch
        {
            { Kind: ContributionKind.Command } => new CommandContribution(
                declared.Id,
                () => Run("command", declared.Id, "null", runtime.Course?.Invoke()),
                () => Refusal()),
            { Kind: ContributionKind.Validator } => new ValidatorContribution(
                declared.Id, course => Validate(declared.Id, course)),
            { Kind: ContributionKind.Activity, Activity: { } activity } => new ActivityContribution(
                declared.Id, activity.SchemaVersion, activity.Triggers, activity.MaxStateCharacters,
                one => Findings(Run("activity", declared.Id, Json(w => Write(w, null, one)), null), null)),
            { Kind: ContributionKind.Listener, On: { } on } => new ListenerContribution(
                declared.Id, on, raised =>
                {
                    // Not approved is the author's choice and no failure of the module.
                    if (Refusal() is null)
                    {
                        Run("listener", declared.Id, Json(w =>
                        {
                            w.WriteStartObject();
                            w.WriteString("kind", raised.Kind);
                            w.WriteString("nodeId", raised.NodeId?.ToString("D"));
                            w.WriteEndObject();
                        }), runtime.Course?.Invoke());
                    }
                }),
            _ => throw new NotSupportedException($"This build does not run a {declared.Kind} from a package."),
        };

        private string? Refusal() => Refusal(runtime.Device.Rules);

        private string? Refusal(DeviceRules rules)
        {
            var plan = runtime.Plan;
            if (plan.Mode == OpenMode.Restricted || plan.TrustKey is null || !rules.Trusted.Contains(plan.TrustKey))
                return CourseModulePlan.Untrusted;
            if (rules.Denied.Contains(Manifest.Id) || !plan.Resolution.Order.Any(m => m.Package == package))
                return $"{Manifest.Name} is unavailable on this device.";
            if (!package.Signed && (plan.ReleaseBuild || !rules.DeveloperMode))
                return "Unsigned modules require developer mode in a development build.";
            var missing = Manifest.Permissions.Where(p => !rules.Grants.Contains(
                new(plan.ProjectId, package.Digest, p))).ToArray();
            return missing.Length > 0 ? $"Approve {string.Join(", ", missing)} for {Manifest.Name} first." : null;
        }

        private Finding NotApproved(string reason) => new(
            FindingSeverity.Error, "module-not-approved", null, reason, "Review what the module asks for, then approve or remove it.");

        /// <summary>A validator sees the activities of its own module; the rest it has to ask for.</summary>
        private IReadOnlyList<Finding> Validate(string id, CourseContent course)
        {
            if (Refusal() is { } reason)
            {
                return [NotApproved(reason)];
            }

            var argument = Json(writer =>
            {
                writer.WriteStartObject();
                writer.WriteStartArray("activities");
                foreach (var node in course.Nodes.Where(n => n.Activity?.ModuleId == Manifest.Id))
                {
                    Write(writer, node, node.Activity!);
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            });
            return Findings(Run("validator", id, argument, course), course);
        }

        private string Run(string kind, string id, string argument, CourseContent? course)
        {
            var rules = runtime.Device.Rules;
            if (Refusal(rules) is { } reason)
            {
                throw new InvalidOperationException(reason);
            }

            // Verified again from the bytes that are run.
            var policy = new SigningPolicy(rules.Publishers, rules.DeveloperMode, runtime.Plan.ReleaseBuild);
            var code = PluginPackages.ReadText(package, Manifest.Entry.Editor!, policy);
            void CheckAccess()
            {
                var current = runtime.Device.Rules;
                if (Refusal(current) is { } refusal) throw new BrokerDeniedException(refusal);
                if (package.Signed && rules.Publishers.Any(key =>
                    key.Publisher == Manifest.Publisher && !current.Publishers.Contains(key)))
                    throw new BrokerDeniedException("Publisher trust changed during execution.");
            }

            var notes = 0;
            var result = ModuleWorker.Run(
                runtime.Worker, code, Manifest.Entry.Editor!, kind, id, argument,
                (method, arguments) =>
                {
                    CheckAccess();
                    switch (method)
                    {
                        case "course.outline":
                            if (!Manifest.Permissions.Contains(ReadCourse))
                            {
                                throw new BrokerDeniedException($"The module has no {ReadCourse} permission.");
                            }

                            return course is null ? "[]" : Outline(course);
                        case "ui.notify" when ++notes <= MostNotes:
                            runtime.Notify?.Invoke(Manifest.Id, Text(arguments));
                            return "null";
                        default:
                            throw new BrokerDeniedException($"The host does not do {method}.");
                    }
                },
                runtime.Limits, lifetime);
            CheckAccess();
            return result;
        }

        private static string Text(string arguments)
        {
            using var document = JsonDocument.Parse(arguments);
            var first = document.RootElement.EnumerateArray().FirstOrDefault();
            var text = first.ValueKind == JsonValueKind.String ? first.GetString()! : "";
            return text.Length <= MostText ? text : text[..MostText];
        }

        private static string Outline(CourseContent course) => Json(writer =>
        {
            writer.WriteStartArray();
            foreach (var node in course.Nodes)
            {
                writer.WriteStartObject();
                writer.WriteString("id", node.Id);
                writer.WriteString("parentId", node.ParentId);
                writer.WriteString("kind", node.Kind.ToString());
                writer.WriteString("title", node.Title);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        });

        private static void Write(Utf8JsonWriter writer, CourseNode? node, Activity activity)
        {
            writer.WriteStartObject();
            if (node is not null)
            {
                writer.WriteString("nodeId", node.Id);
                writer.WriteString("title", node.Title);
            }

            writer.WriteNumber("schemaVersion", activity.SchemaVersion);
            writer.WriteBoolean("required", activity.Required);
            writer.WriteString("trigger", activity.Trigger);
            writer.WriteString("payload", Encoding.UTF8.GetString(activity.Payload));
            writer.WriteEndObject();
        }

        private static string Json(Action<Utf8JsonWriter> write)
        {
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream))
            {
                write(writer);
            }

            return Encoding.UTF8.GetString(stream.ToArray());
        }

        /// <summary>What a module returned as findings. Anything else is a failure of the module.</summary>
        private static Finding[] Findings(string json, CourseContent? course)
        {
            using var document = JsonDocument.Parse(json);
            var list = document.RootElement;
            if (list.ValueKind != JsonValueKind.Array || list.GetArrayLength() > MostFindings)
            {
                throw new InvalidDataException("The findings are not a short list.");
            }

            return [.. list.EnumerateArray().Select(item =>
            {
                string Line(string name) =>
                    item.GetProperty(name).GetString() is { } value && value.Length <= MostText
                        ? value
                        : throw new InvalidDataException("A finding has a missing or long text.");
                Guid? node = item.TryGetProperty("nodeId", out var at) && at.ValueKind != JsonValueKind.Null
                    ? at.GetGuid()
                    : null;
                return !Enum.TryParse<FindingSeverity>(Line("severity"), out var severity) || !Enum.IsDefined(severity) ||
                    (node is not null && course?.Nodes.Any(n => n.Id == node) != true)
                    ? throw new InvalidDataException("A finding has an unknown severity or node.")
                    : new Finding(severity, Line("code"), node, Line("message"), Line("repair"));
            })];
        }
    }
}
