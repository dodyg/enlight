using System.Text.Json;
using System.Text.Json.Serialization;

namespace Enlight.Contracts;

public sealed record ProjectManifest(string Format, int FormatVersion, int MinimumReaderVersion,
    Guid ProjectId, string[] RequiredFeatures)
{
    public void RequireWritable(Guid databaseId)
    {
        if (Format != "enlight" || FormatVersion != 1 || MinimumReaderVersion != 1 ||
            ProjectId == Guid.Empty || ProjectId != databaseId ||
            RequiredFeatures is not { Length: 0 })
            throw new InvalidDataException("Unsupported project format, required feature or project identity.");
    }
}

public enum NodeKind { Group, Page, Article, Block, Component }

// Siblings are ordered by their position in the nodes array.
public sealed record CourseNode(Guid Id, Guid ParentId, NodeKind Kind, string Title,
    int ReadingOrder, Guid[] Prerequisites, Guid[] Links, Guid[] AssetIds, Activity? Activity)
{
    /// <summary>A block that shows its components in two columns where there is room. Written only when set.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Paired { get; init; }
}

public sealed record Activity(string ModuleId, int SchemaVersion, bool Required, string Trigger,
    byte[] Payload);

public sealed record Assessment(Guid[] Questions, int PassPercent, int MaxSubmissions)
{
    /// <summary>Graded questions of which an attempt takes only some, by topic. Written only when set.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public QuestionDraw[]? Draws { get; init; }
    /// <summary>What authors note about graded questions. No learner receives it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public QuestionTag[]? Tags { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AssessmentRules? Rules { get; init; }
}

/// <summary>A graded question that counts for more than one point.</summary>
public sealed record QuestionWeight(Guid Question, int Points);

/// <summary>How the assessment is taken and scored beyond the pass mark. The learner receives all of it.</summary>
/// <param name="Partial">Part of a question right earns part of its points.</param>
/// <param name="Shuffle">The choices are shown in another order in each attempt.</param>
/// <param name="Minutes">The time for one submission, and 0 for no limit.</param>
/// <param name="ExtraTime">A learner may ask for half as much time again.</param>
public sealed record AssessmentRules(bool Partial = false, bool Shuffle = false, int Minutes = 0, bool ExtraTime = false)
{
    public QuestionWeight[] Weights { get; init; } = [];
}
/// <param name="Count">How many of the questions one attempt is asked.</param>
public sealed record QuestionDraw(string Topic, int Count, Guid[] Questions);
public sealed record QuestionTag(Guid Question, string Difficulty, string Objective);
public sealed record Asset(Guid Id, string RelativePath, string Sha256, string MediaType);
public sealed record CourseContent(Course Header, CourseNode[] Nodes, Asset[] Assets,
    Assessment? Assessment);

/// <summary>
/// How the player looks. It is a setting of the project, not part of the course, so changing it is no course
/// revision. A null colour keeps the preset's.
/// </summary>
public sealed record CourseTheme(string Preset = "light", string? Accent = null, string? Background = null,
    string? Text = null, string Font = "system", string Spacing = "normal", Guid? Logo = null, string LogoAlt = "", bool HideProgress = false)
{
    /// <summary>A picture shown above the first lesson.</summary>
    public Guid? Cover { get; init; }
    public string CoverAlt { get; init; } = "";
    /// <summary>Offers a printable completion record. It is made on the learner's device and verifies nothing.</summary>
    public bool Certificate { get; init; }
    public string CertificateNote { get; init; } = "";
    /// <summary>Search, bookmarks and personal notes in the published course, kept in the learner's browser.</summary>
    public bool LearnerTools { get; init; }
    /// <summary>Each graded answer is reported to a learning system that takes it, beside the score.</summary>
    public bool ReportQuestions { get; init; }
    /// <summary>The language the course is written in, such as fr-CA. Empty when its author has not said.</summary>
    public string Language { get; init; } = "";
}

public sealed record ModulePin(string ModuleId, string Version, string Sha256, bool Enabled);
public sealed record ExtensionValue(string ModuleId, Guid OwnerId, string Key, int SchemaVersion, byte[] Data);
public sealed record PublishPreset(string PublisherId, Guid PresetId, int SchemaVersion, byte[] Options);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(ProjectManifest))]
[JsonSerializable(typeof(CourseContent))]
[JsonSerializable(typeof(ModulePin[]))]
[JsonSerializable(typeof(CourseTheme))]
[JsonSerializable(typeof(ExtensionValue[]))]
[JsonSerializable(typeof(PublishPreset[]))]
public partial class ProjectJson : JsonSerializerContext;
