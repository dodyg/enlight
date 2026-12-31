using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Enlight.Contracts;

// The player contract in docs/player-contract.md. Nothing here may carry authoring-only data.
public static class LearnerContract
{
    public const int Version = 1;
    public const string TextModule = "org.enlight.text";
    public const string QuizModule = "org.enlight.quiz";
    public const string MultipleResponseModule = "org.enlight.multiple-response";
    public const string AccordionModule = "org.enlight.accordion";
    public const string ImageModule = "org.enlight.image";
    public const string AudioModule = "org.enlight.audio";
    public const string VideoModule = "org.enlight.video";
    public const string FlashcardsModule = "org.enlight.flashcards";
    public const string ScenarioModule = "org.enlight.scenario";
    public const string TimelineModule = "org.enlight.timeline";
    public const string ProcessModule = "org.enlight.process";
    public const string GlossaryModule = "org.enlight.glossary";
    public const string ComparisonModule = "org.enlight.comparison";
    public const string ResourcesModule = "org.enlight.resources";
    public const string ChecklistModule = "org.enlight.checklist";
    public const string RevealModule = "org.enlight.reveal";
    public const string DiagramModule = "org.enlight.diagram";
    public const string ZonesModule = "org.enlight.zones";
    public const string SequenceModule = "org.enlight.sequence";
    public const string ChartModule = "org.enlight.chart";

    public static bool IsInteraction(string? module) => module is ComparisonModule or ResourcesModule
        or ChecklistModule or RevealModule or DiagramModule or ZonesModule or SequenceModule or ChartModule;

    public static bool HasPartAssets(string? module) => module == CarouselModule || IsInteraction(module);

    public const string CarouselModule = "org.enlight.carousel";

    /// <summary>An activity of named parts, each a heading and a text.</summary>
    public static bool IsParts(string module) => module is AccordionModule or TabsModule or FlashcardsModule
        or TimelineModule or ProcessModule or GlossaryModule or CarouselModule || IsInteraction(module);

    public const string ShortAnswerModule = "org.enlight.short-answer";
    public const string NumericModule = "org.enlight.numeric";
    public const string BlanksModule = "org.enlight.blanks";
    public const string CategorizeModule = "org.enlight.categorize";
    public const string MatchingModule = "org.enlight.matching";
    public const string OrderingModule = "org.enlight.ordering";
    public const string PinModule = "org.enlight.image-question";
    public const string SurveyModule = "org.enlight.survey";

    /// <summary>A question that is answered other than by ticking choices, and can be graded.</summary>
    public static bool IsExercise(string module) => module is ShortAnswerModule or NumericModule or BlanksModule
        or CategorizeModule or MatchingModule or OrderingModule or PinModule;

    /// <summary>A question that can be part of the assessment.</summary>
    public static bool IsGradable(string module) => module is QuizModule or MultipleResponseModule || IsExercise(module);
    public const string TabsModule = "org.enlight.tabs";
    public const string HotspotsModule = "org.enlight.hotspots";
    public const string InteractiveVideoModule = "org.enlight.interactive-video";

    /// <summary>The most another module's activity can save for a learner, in characters.</summary>
    public const int MostModuleState = 4096;

    /// <summary>The largest integer both readers hold exactly, for revisions and event numbers.</summary>
    public const long MostInteger = (1L << 53) - 1;

    /// <summary>Whether the player draws this activity itself.</summary>
    public static bool IsBuiltIn(string module) => module is TextModule or QuizModule or MultipleResponseModule
        or AccordionModule or ImageModule or AudioModule or VideoModule or HotspotsModule
        or InteractiveVideoModule
        or SurveyModule or ScenarioModule || IsParts(module) || IsExercise(module);
}

public sealed record LearnerCourse(int SchemaVersion, Guid CourseId, long Revision, string Title,
    LearnerNode[] Nodes, LearnerAsset[] Assets, LearnerAssessment? Assessment);
public sealed record LearnerNode(Guid Id, Guid ParentId, string Kind, string Title, int ReadingOrder,
    Guid[] Prerequisites, Guid[] Links, Guid[] AssetIds, LearnerActivity? Activity)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Paired { get; init; }
}
/// <param name="Data">A JSON object owned by the module, holding only what the learner may receive.</param>
public sealed record LearnerActivity(string ModuleId, int SchemaVersion, bool Required, string Trigger, JsonElement Data);
public sealed record LearnerAsset(Guid Id, string Path, string Sha256, string MediaType);
public sealed record LearnerAssessment(Guid[] Questions, int PassPercent, int MaxSubmissions)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LearnerDraw[]? Draws { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AssessmentRules? Rules { get; init; }
}
/// <summary>One attempt is asked <see cref="Count"/> of these, and keeps them.</summary>
public sealed record LearnerDraw(int Count, Guid[] Questions);

/// <summary>
/// What a trusted module gives the player. It is not part of the contract's documents: the host reads it from a
/// verified package and uses it to build them.
/// </summary>
/// <param name="Fields">The payload properties a learner may receive, each as text, texts, number or flag.</param>
/// <param name="Code">The player code, which runs in a frame without an origin.</param>
public sealed record LearnerModule(
    string ModuleId, string Name, string Version, string Publisher, string License, int SchemaVersion,
    string[] Triggers, int MaxStateCharacters, IReadOnlyDictionary<string, string> Fields, byte[] Code);

public sealed record TextData(string Text, string Summary, string Detail);

/// <summary>
/// The author payload of a text component from schema 2: Markdown source in a named dialect. The learner never
/// receives the source, only <see cref="FormattedTextData"/>.
/// </summary>
public sealed record MarkdownTextData(string Dialect, string Text, string Summary, string Detail)
{
    public const int Schema = 2;
    public const string Current = "enlight-markdown-v1";
}

/// <summary>What the player receives for a schema 2 text component: content it draws, never markup.</summary>
public sealed record FormattedTextData(string Summary, MarkdownNode[] Body, MarkdownNode[] Detail);

/// <summary>
/// One part of formatted text. Blocks: p, heading, quote, callout, ul, ol, li, hr, code, table, row, th, td,
/// dl, dt, dd, footnotes, footnote, componentRef. Inline: text, br, em, strong, del, codeSpan, link, courseLink,
/// footnoteRef, image.
/// </summary>
public sealed record MarkdownNode(string Type)
{
    /// <summary>The language a code block is written in, as its fence names it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Language { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Text { get; init; }
    /// <summary>A web or mail address of a link, or the ID a course link leads to.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Href { get; init; }
    /// <summary>A heading's level, a list's first number or a footnote's number.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Level { get; init; }
    /// <summary>Only for a task list item.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Checked { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MarkdownNode[]? Children { get; init; }
}
/// <summary>The feedback is what the author adds under "Correct." or "Not correct.", and may be left out.</summary>
public sealed record QuestionData(string Question, string[] Choices, int[] Correct)
{
    /// <summary>Shown when the learner asks for it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Hint { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FeedbackCorrect { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FeedbackIncorrect { get; init; }
}
/// <summary>
/// What a learner receives of an exercise or survey. <see cref="Choices"/> are the things answered about, and
/// <see cref="Correct"/> is the key: an option for each thing, the right order, or the right place.
/// </summary>
/// <param name="Options">What a thing can be given: categories, matches or points of a scale.</param>
/// <param name="Accepted">The typed answers that count, for each gap.</param>
/// <param name="Parts">The text around the gaps of a passage.</param>
public sealed record ExerciseData(string Question, string[] Choices, string[] Options, int[] Correct,
    string[][] Accepted, string[] Parts)
{
    public double Value { get; init; }
    public double Tolerance { get; init; }
    public bool ExactCase { get; init; }
    /// <summary>For a question on an image.</summary>
    public string Alt { get; init; } = "";
    public Hotspot[] Places { get; init; } = [];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Hint { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FeedbackCorrect { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FeedbackIncorrect { get; init; }
}
/// <summary>A scenario as the learner receives it: it starts at the first step and ends at a step with no choices.</summary>
public sealed record ScenarioData(string Intro, ScenarioStep[] Steps);
public sealed record ScenarioStep(string Name, string Text, ScenarioChoice[] Choices);
public sealed record ScenarioChoice(string Label, int To);
/// <summary>Projected interaction items carry safe formatted prose and only the settings used by their renderer.</summary>
public sealed record InteractionData(InteractionItem[] Sections);
public sealed record InteractionItem(string Title, MarkdownNode[] Body)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Guid? Picture { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Alt { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Guid? Attachment { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Connections { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Zone { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Value { get; init; }
}

public sealed record AccordionData(AccordionSection[] Sections);
public sealed record AccordionSection(string Title, string Body)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? Attachment { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Zone { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Connections { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Value { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? Picture { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Alt { get; init; }
}
public sealed record ImageData(string Alt, bool Decorative, string Caption);
/// <summary>
/// Places marked on an image. They are named sections, so that a learner can read them as a list too and saved
/// progress keeps them as it keeps an accordion's.
/// </summary>
public sealed record HotspotData(string Alt, string Caption, Hotspot[] Sections);
/// <param name="X">From the left edge of the image, in hundredths of its width.</param>
/// <param name="Y">From the top edge, in hundredths of its height.</param>
public sealed record Hotspot(string Title, string Body, double X, double Y);
/// <summary>A video that stops at moments the author chose. Its questions are practice and are never scored.</summary>
public sealed record InteractiveVideoData(string Caption, string Transcript, VideoCue[] Cues);
/// <param name="At">Seconds from the start.</param>
/// <param name="Kind">question, note or link.</param>
/// <param name="Page">The lesson a link leads to, and empty otherwise.</param>
public sealed record VideoCue(double At, string Kind, string Title, string Text, string[] Choices, int[] Correct, string Page);
/// <summary>Audio and video. The file and any WebVTT captions are the node's assets.</summary>
public sealed record MediaData(string Caption, string Transcript);

public sealed record Bookmark(Guid PageId, Guid? NodeId);
public sealed record Response(Guid ActivityId, int[] Selected);
public sealed record GradedResponse(Guid ActivityId, int[] Selected, bool Correct);
public sealed record ModuleState(Guid ActivityId, int SchemaVersion, JsonElement Data);
public sealed record SessionState(int SchemaVersion, Guid CourseId, long Revision, Guid AttemptId, long Sequence,
    Bookmark? Bookmark, string Completion, string Success, Guid[] CompletedActivities, Response[] Responses,
    int Submissions, double? BestPercent, ModuleState[] ModuleStates)
{
    /// <summary>The questions this attempt drew from the banks, when the course has any.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid[]? Drawn { get; init; }
    /// <summary>Seconds of a timed submission used. Absent until it is started.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Elapsed { get; init; }
    /// <summary>The learner asked for extra time.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Extended { get; init; }
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(LocationChanged), "locationChanged")]
[JsonDerivedType(typeof(ActivityCompleted), "activityCompleted")]
[JsonDerivedType(typeof(AnswersSubmitted), "answersSubmitted")]
[JsonDerivedType(typeof(ScoreChanged), "scoreChanged")]
[JsonDerivedType(typeof(CompletionChanged), "completionChanged")]
[JsonDerivedType(typeof(SuccessChanged), "successChanged")]
[JsonDerivedType(typeof(Suspended), "suspended")]
[JsonDerivedType(typeof(Resumed), "resumed")]
[JsonDerivedType(typeof(Exited), "exited")]
public abstract record LearnerEvent(int SchemaVersion, Guid CourseId, long Revision, Guid AttemptId, long Sequence);
public sealed record LocationChanged(int SchemaVersion, Guid CourseId, long Revision, Guid AttemptId, long Sequence,
    Bookmark Bookmark) : LearnerEvent(SchemaVersion, CourseId, Revision, AttemptId, Sequence);
public sealed record ActivityCompleted(int SchemaVersion, Guid CourseId, long Revision, Guid AttemptId, long Sequence,
    Guid ActivityId) : LearnerEvent(SchemaVersion, CourseId, Revision, AttemptId, Sequence);
public sealed record AnswersSubmitted(int SchemaVersion, Guid CourseId, long Revision, Guid AttemptId, long Sequence,
    int Submission, GradedResponse[] Answers) : LearnerEvent(SchemaVersion, CourseId, Revision, AttemptId, Sequence);
public sealed record ScoreChanged(int SchemaVersion, Guid CourseId, long Revision, Guid AttemptId, long Sequence,
    double Percent, double BestPercent) : LearnerEvent(SchemaVersion, CourseId, Revision, AttemptId, Sequence);
public sealed record CompletionChanged(int SchemaVersion, Guid CourseId, long Revision, Guid AttemptId, long Sequence,
    string Completion) : LearnerEvent(SchemaVersion, CourseId, Revision, AttemptId, Sequence);
public sealed record SuccessChanged(int SchemaVersion, Guid CourseId, long Revision, Guid AttemptId, long Sequence,
    string Success) : LearnerEvent(SchemaVersion, CourseId, Revision, AttemptId, Sequence);
public sealed record Suspended(int SchemaVersion, Guid CourseId, long Revision, Guid AttemptId, long Sequence)
    : LearnerEvent(SchemaVersion, CourseId, Revision, AttemptId, Sequence);
public sealed record Resumed(int SchemaVersion, Guid CourseId, long Revision, Guid AttemptId, long Sequence)
    : LearnerEvent(SchemaVersion, CourseId, Revision, AttemptId, Sequence);
public sealed record Exited(int SchemaVersion, Guid CourseId, long Revision, Guid AttemptId, long Sequence)
    : LearnerEvent(SchemaVersion, CourseId, Revision, AttemptId, Sequence);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(Start), "start")]
[JsonDerivedType(typeof(Suspend), "suspend")]
[JsonDerivedType(typeof(Ready), "ready")]
[JsonDerivedType(typeof(Emitted), "event")]
[JsonDerivedType(typeof(Saved), "state")]
public abstract record PlayerMessage(int SchemaVersion, Guid CourseId, long Revision);
public sealed record Start(int SchemaVersion, Guid CourseId, long Revision, LearnerCourse Course, SessionState? State)
    : PlayerMessage(SchemaVersion, CourseId, Revision);
public sealed record Suspend(int SchemaVersion, Guid CourseId, long Revision)
    : PlayerMessage(SchemaVersion, CourseId, Revision);
public sealed record Ready(int SchemaVersion, Guid CourseId, long Revision)
    : PlayerMessage(SchemaVersion, CourseId, Revision);
public sealed record Emitted(int SchemaVersion, Guid CourseId, long Revision, LearnerEvent Event)
    : PlayerMessage(SchemaVersion, CourseId, Revision);
public sealed record Saved(int SchemaVersion, Guid CourseId, long Revision, SessionState State)
    : PlayerMessage(SchemaVersion, CourseId, Revision);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectRequiredConstructorParameters = true,
    RespectNullableAnnotations = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    AllowOutOfOrderMetadataProperties = true,
    AllowDuplicateProperties = false)]
[JsonSerializable(typeof(LearnerCourse))]
[JsonSerializable(typeof(LearnerEvent))]
[JsonSerializable(typeof(SessionState))]
[JsonSerializable(typeof(PlayerMessage))]
public partial class LearnerJson : JsonSerializerContext
{
    /// <summary>Reads one contract document. Anything outside version 1 throws InvalidDataException.</summary>
    public static T Read<T>(ReadOnlySpan<byte> json, JsonTypeInfo<T> type) where T : class
    {
        T? value;
        try { value = JsonSerializer.Deserialize(json, type); }
        catch (Exception e) when (e is JsonException or NotSupportedException)
        {
            throw new InvalidDataException("Not a player contract document.", e);
        }
        if (!Valid(value)) throw new InvalidDataException("Unsupported or invalid player contract document.");
        return value!;
    }

    // What the serializer cannot express: versions, closed string sets, object data and null elements.
    private static bool Valid(object? value) => value switch
    {
        LearnerCourse c => c.SchemaVersion == LearnerContract.Version && Exact(c.Revision) && All(c.Nodes, Node) && All(c.Assets, _ => true),
        SessionState s => s.SchemaVersion == LearnerContract.Version && Exact(s.Revision) && Exact(s.Sequence)
            && Completion(s.Completion) && Success(s.Success)
            && All(s.Responses, r => r.Selected is not null) && All(s.ModuleStates, m => Object(m.Data)),
        LearnerEvent e => e.SchemaVersion == LearnerContract.Version && Exact(e.Revision) && Exact(e.Sequence)
            && e switch
        {
            AnswersSubmitted a => All(a.Answers, r => r.Selected is not null),
            CompletionChanged c => Completion(c.Completion),
            SuccessChanged s => Success(s.Success),
            _ => true,
        },
        PlayerMessage m => m.SchemaVersion == LearnerContract.Version && Exact(m.Revision) && m switch
        {
            Start s => Valid(s.Course) && Same(s, s.Course.CourseId, s.Course.Revision)
                && (s.State is null || Valid(s.State) && s.State.CourseId == s.CourseId),
            Emitted e => Valid(e.Event) && Same(e, e.Event.CourseId, e.Event.Revision),
            Saved s => Valid(s.State) && Same(s, s.State.CourseId, s.State.Revision),
            _ => true,
        },
        _ => false,
    };

    private static bool All<T>(T[] items, Func<T, bool> valid) where T : class =>
        items.All(item => item is not null && valid(item));
    private static bool Node(LearnerNode n) =>
        n.Kind is "group" or "page" or "article" or "block" or "component"
        && (n.Activity is null || Object(n.Activity.Data));
    private static bool Exact(long value) =>
        value is >= -LearnerContract.MostInteger and <= LearnerContract.MostInteger;
    private static bool Object(JsonElement data) => data.ValueKind == JsonValueKind.Object;
    private static bool Completion(string value) => value is "incomplete" or "completed";
    private static bool Success(string value) => value is "unknown" or "passed" or "failed";
    private static bool Same(PlayerMessage m, Guid course, long revision) =>
        m.CourseId == course && m.Revision == revision;
}
