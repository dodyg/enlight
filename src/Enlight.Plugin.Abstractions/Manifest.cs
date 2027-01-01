using System.Text.Json;
using System.Text.Json.Serialization;

namespace Enlight.Plugin.Abstractions;

/// <summary>The range of host API versions a module was made for, both ends included.</summary>
public sealed record ApiRange(int Min, int Max);

/// <param name="Shortcut">For commands only.</param>
/// <param name="On">For listeners only: the event, one of <see cref="CourseEvents"/>.</param>
/// <param name="Activity">For the activity of a package only, so that it is known without running its code.</param>
public sealed record ContributionDeclaration(
    ContributionKind Kind, string Id, string Title, string? Shortcut = null, string? On = null,
    ActivityDeclaration? Activity = null);

/// <param name="Learner">
/// The payload properties a learner may receive, each as <c>text</c>, <c>texts</c>, <c>number</c> or <c>flag</c>.
/// Without it, or without <see cref="EntryPoints.Player"/>, the player cannot show the activity.
/// </param>
public sealed record ActivityDeclaration(
    int SchemaVersion, string[] Triggers, int MaxStateCharacters, Dictionary<string, string>? Learner = null,
    EditorPanel? Panel = null);

/// <summary>Host-rendered controls for an activity. These hints never enter the learner projection.</summary>
public sealed record EditorPanel(int Version, EditorProperty[] Fields);
public sealed record EditorProperty(string Name, string Label, string? Hint = null, string? Transform = null)
{
    public string Apply(string text) => Transform switch
    {
        "trim" => text.Trim(),
        "uppercase" => text.ToUpperInvariant(),
        "lowercase" => text.ToLowerInvariant(),
        _ => text,
    };
}

public sealed record PluginDependency(string Id, string Version);

public sealed record DataMigration(int From, int To);

/// <summary>Relative paths of the code of an installable module. A bundled module has none.</summary>
public sealed record EntryPoints(string? Editor = null, string? Player = null);

/// <summary>
/// What a module says about itself. It is data: reading and checking it runs none of the module's code.
/// The same shape is described by <c>plugin-manifest.schema.json</c>.
/// </summary>
/// <param name="Id">A reverse-domain name such as <c>dev.enlight.quiz</c>.</param>
/// <param name="Publisher">Who made it.</param>
/// <param name="Version">A semantic version.</param>
public sealed record PluginManifest(
    int ManifestVersion, string Id, string Name, string Publisher, string License, string Version, ApiRange HostApi)
{
    public const int CurrentVersion = 1;

    /// <summary>Optional modules are left out in safe mode.</summary>
    public bool Optional { get; init; }

    public ContributionDeclaration[] Contributes { get; init => field = value ?? []; } = [];

    /// <summary>Help stands here so that it can be read before the module is turned on.</summary>
    public HelpTopic[] Help { get; init => field = value ?? []; } = [];

    public EntryPoints Entry { get; init => field = value ?? new(); } = new();

    public PluginDependency[] Dependencies { get; init => field = value ?? []; } = [];

    public string[] Conflicts { get; init => field = value ?? []; } = [];

    public string[] Permissions { get; init => field = value ?? []; } = [];

    /// <summary>The publishing targets it supports.</summary>
    public string[] Targets { get; init => field = value ?? []; } = [];

    /// <summary>The version of the data it keeps in a course, or zero when it keeps none.</summary>
    public int DataSchemaVersion { get; init; }

    public DataMigration[] Migrations { get; init => field = value ?? []; } = [];
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false,
    RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(PluginManifest))]
public partial class PluginJson : JsonSerializerContext;
