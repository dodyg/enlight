using System.Text.Json;
using System.Text.RegularExpressions;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;

namespace Enlight.Plugin.Hosting;

/// <summary>What a manifest can say. Checking it runs no module code.</summary>
public static partial class ManifestRules
{
    public const int MostBytes = 4 * 1024 * 1024;
    private const int MostContributions = 200;
    private const int MostId = 100;
    private const int MostLine = 80;

    /// <summary>Reads and checks the manifest of an archive.</summary>
    /// <exception cref="InvalidDataException">It is too large, not a manifest or breaks a rule.</exception>
    public static PluginManifest Parse(ReadOnlySpan<byte> utf8)
    {
        if (utf8.Length > MostBytes)
        {
            throw new InvalidDataException("The manifest is too large.");
        }

        PluginManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize(utf8, PluginJson.Default.PluginManifest);
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("The manifest does not match its schema.", error);
        }

        return manifest is null ? throw new InvalidDataException("The manifest is empty.")
            : Problem(manifest) is { } problem ? throw new InvalidDataException(problem)
            : manifest;
    }

    /// <summary>Why the manifest cannot be taken, or null. The host API range is checked apart.</summary>
    public static string? Problem(PluginManifest manifest)
    {
        if (manifest.ManifestVersion != PluginManifest.CurrentVersion)
        {
            return "This version of the manifest is not supported.";
        }

        if (!IsId(manifest.Id))
        {
            return "The ID is not a reverse-domain name.";
        }

        if (!IsLine(manifest.Name) || !IsLine(manifest.Publisher) || !IsLine(manifest.License))
        {
            return "The name, publisher and license are each one short line.";
        }

        if (!ModuleVersions.IsVersion(manifest.Version))
        {
            return "The version is not a semantic version.";
        }

        if (manifest.HostApi is null || manifest.HostApi.Min < 1 || manifest.HostApi.Max < manifest.HostApi.Min)
        {
            return "The host API range is empty.";
        }

        if (manifest.Contributes.Any(c => c is null) || manifest.Help.Any(t => t is null) ||
            manifest.Dependencies.Any(d => d is null) || manifest.Migrations.Any(m => m is null))
        {
            return "A list has an empty entry.";
        }

        if (manifest.Contributes.Length > MostContributions)
        {
            return "It declares too many contributions.";
        }

        var seen = new HashSet<(ContributionKind, string)>();
        var shortcuts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var declared in manifest.Contributes)
        {
            if (!Enum.IsDefined(declared.Kind))
            {
                return "A contribution is of an unknown kind.";
            }

            // Its own namespace, so that no module can take a name of another or of the host.
            if (!IsId(declared.Id) || (declared.Id != manifest.Id && !declared.Id.StartsWith(manifest.Id + ".", StringComparison.Ordinal)))
            {
                return "A contribution ID is outside the namespace of its module.";
            }

            if (declared.Kind == ContributionKind.Activity && declared.Id != manifest.Id)
            {
                return "An activity has the ID of its module.";
            }

            if (!IsLine(declared.Title))
            {
                return $"The title of {declared.Id} is not one short line.";
            }

            if (declared.Kind == ContributionKind.Listener
                ? declared.On is not (CourseEvents.CourseOpened or CourseEvents.CourseSaved or CourseEvents.ActivitySelected)
                : declared.On is not null)
            {
                return "A listener, and nothing else, names a known event.";
            }

            if (declared.Activity is { } activity && (declared.Kind != ContributionKind.Activity ||
                activity.SchemaVersion < 1 || activity.MaxStateCharacters < 0 || activity.Triggers is not { Length: > 0 } ||
                !activity.Triggers.All(IsLine)))
            {
                return "Only an activity has a schema version, a state size and completion triggers.";
            }

            if (declared.Activity?.Panel is { } panel)
            {
                if (panel.Version != 1 || panel.Fields is not { Length: > 0 and <= 30 }
                    || declared.Activity.Learner is not { } properties)
                    return "An editor panel needs version 1 and 1 to 30 declared fields.";
                var panelNames = new HashSet<string>(StringComparer.Ordinal);
                foreach (var item in panel.Fields)
                {
                    if (item is null || !IsLine(item.Name) || !panelNames.Add(item.Name)
                        || !properties.TryGetValue(item.Name, out var kind) || !IsLine(item.Label)
                        || item.Hint != null && !IsLine(item.Hint)
                        || item.Transform != null && (kind != "text" ||
                            item.Transform is not ("trim" or "uppercase" or "lowercase")))
                        return "Invalid editor field, duplicate name or unsupported text transformation.";
                }
            }

            if (declared.Activity?.Learner is { } fields && (fields.Count > 30 ||
                fields.Any(f => !FieldName().IsMatch(f.Key) || f.Value is not ("text" or "texts" or "number" or "flag")) ||
                declared.Activity.MaxStateCharacters > LearnerContract.MostModuleState ||
                declared.Activity.Triggers.Any(t => t is not ("view" or "acknowledge" or "completed"))))
            {
                return "A learner activity names typed fields, a player trigger and at most "
                    + $"{LearnerContract.MostModuleState} characters of state.";
            }

            if (!seen.Add((declared.Kind, declared.Id)))
            {
                return $"{declared.Id} is declared twice.";
            }

            if (declared.Shortcut is { } shortcut)
            {
                if (declared.Kind != ContributionKind.Command || !IsLine(shortcut) || shortcut.Length > 40)
                {
                    return "Only a command has a shortcut, of one short line.";
                }

                if (!shortcuts.Add(shortcut))
                {
                    return $"The shortcut {shortcut} is declared twice.";
                }
            }
        }

        if (manifest.Dependencies.Any(d => !IsId(d.Id) || !IsLine(d.Version)) || manifest.Conflicts.Any(c => !IsId(c)))
        {
            return "A dependency or conflict does not name a module.";
        }

        if (manifest.Dependencies.Any(d => !ModuleVersions.IsRequirement(d.Version)))
        {
            return "A dependency asks for an exact version or ^x.y.z.";
        }

        if (manifest.Dependencies.Any(d => d.Id == manifest.Id || manifest.Conflicts.Contains(d.Id)) ||
            manifest.Conflicts.Contains(manifest.Id) ||
            manifest.Dependencies.DistinctBy(d => d.Id).Count() < manifest.Dependencies.Length)
        {
            return "It names a dependency twice, needs what it excludes or names itself.";
        }

        if (manifest.Permissions.Concat(manifest.Targets).Any(value => !IsLine(value)))
        {
            return "A permission or target is not one short line.";
        }

        if (manifest.DataSchemaVersion < 0 ||
            manifest.Migrations.Any(m => m.From < 1 || m.To <= m.From || m.To > manifest.DataSchemaVersion))
        {
            return "A migration does not lead to a later data schema version of this module.";
        }

        if (new[] { manifest.Entry.Editor, manifest.Entry.Player }.Any(path => path is not null && !IsRelativePath(path)))
        {
            return "An entry point is not a relative path within the module.";
        }

        return HelpRules.Problem(manifest.Help);
    }

    internal static bool IsRelativePath(string path) =>
        !string.IsNullOrWhiteSpace(path) && path.Length <= 200 && !path.Any(char.IsControl) &&
        !path.Contains('\\') && !path.Contains(':') && path.Split('/').All(part => part is not ("" or "." or ".."));

    internal static bool IsLine(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= MostLine && !value.Any(char.IsControl);

    private static bool IsId(string? id) => id is not null && id.Length <= MostId && ReverseDomain().IsMatch(id);

    [GeneratedRegex(@"\A[a-z][A-Za-z0-9]{0,39}\z")]
    private static partial Regex FieldName();

    [GeneratedRegex(@"\A[a-z][a-z0-9-]*(\.[a-z][a-z0-9-]*){2,}\z")]
    private static partial Regex ReverseDomain();
}
