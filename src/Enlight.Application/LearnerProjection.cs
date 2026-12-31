using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Enlight.Contracts;

namespace Enlight.Application;

// Reads author payloads. Unlike the contract's own reader it skips unknown properties, which is how they are dropped.
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true)]
[JsonSerializable(typeof(TextData))]
[JsonSerializable(typeof(MarkdownTextData))]
[JsonSerializable(typeof(FormattedTextData))]
[JsonSerializable(typeof(QuestionData))]
[JsonSerializable(typeof(ExerciseSource))]
[JsonSerializable(typeof(ExerciseData))]
[JsonSerializable(typeof(ScenarioData))]
[JsonSerializable(typeof(AccordionData))]
[JsonSerializable(typeof(InteractionData))]
[JsonSerializable(typeof(ImageData))]
[JsonSerializable(typeof(MediaData))]
[JsonSerializable(typeof(HotspotData))]
[JsonSerializable(typeof(InteractiveVideoData))]
internal sealed partial class LessonData : JsonSerializerContext;

/// <summary>
/// Builds the immutable learner data for one revision. Every field is copied by name, so presets, pins,
/// extensions, history and project paths have no way in.
/// </summary>
public static class LearnerProjection
{
    private const int MostText = 10_000;
    private const int MostTexts = 100;

    /// <param name="modules">The other modules this device may deliver for the course.</param>
    /// <param name="placeholders">
    /// For the editor's preview only: an activity that cannot be delivered is shown as a note saying so.
    /// </param>
    public static LearnerCourse Create(
        CourseContent course, IReadOnlyList<LearnerModule>? modules = null, bool placeholders = false)
    {
        var used = course.Nodes.SelectMany(n => n.AssetIds).ToHashSet();
        return new(LearnerContract.Version, course.Header.Id, course.Header.Revision, course.Header.Title,
            course.Nodes.Select(n =>
            {
                var activity = n.Activity;
                var problem = placeholders ? Problem(n, modules) : null;
                if (placeholders && activity != null && LearnerContract.IsInteraction(activity.ModuleId)
                    && InteractionRules.Problem(activity, course, n) is { } issue)
                    problem = $"{n.Title} {issue}";
                return new LearnerNode(n.Id, n.ParentId, n.Kind.ToString().ToLowerInvariant(), n.Title,
                    n.ReadingOrder, [.. n.Prerequisites], [.. n.Links], problem is null ? [.. n.AssetIds] : [],
                    problem is not null ? Placeholder(problem)
                    : activity is null ? null
                    : new LearnerActivity(activity.ModuleId, activity.SchemaVersion, activity.Required,
                        activity.Trigger, Data(n, activity, modules))) { Paired = n.Paired };
            }).ToArray(),
            course.Assets.Where(a => used.Contains(a.Id)).Select(Deliver).ToArray(),
            course.Assessment is { } s
                ? new([.. s.Questions], s.PassPercent, s.MaxSubmissions)
                    { Draws = s.Draws?.Select(d => new LearnerDraw(d.Count, [.. d.Questions])).ToArray(), Rules = s.Rules }
                : null);
    }

    /// <summary>Why another module's activity cannot be delivered, or null. The player's own are not judged.</summary>
    public static string? Problem(CourseNode node, IReadOnlyList<LearnerModule>? modules)
    {
        if (node.Activity is not { } activity) return null;
        // The player draws its own, but text may be in a dialect this build cannot read.
        if (LearnerContract.IsBuiltIn(activity.ModuleId) && activity.ModuleId != LearnerContract.TextModule) return null;
        try
        {
            Data(node, activity, modules);
            return null;
        }
        catch (InvalidDataException error) { return error.Message; }
    }

    private static LearnerActivity Placeholder(string why) => new(LearnerContract.TextModule, 1, false, "view",
        JsonSerializer.SerializeToElement(new TextData($"Not shown: {why}", "", ""), LessonData.Default.TextData));

    // A payload belongs to its module, so only a module the host knows can say what a learner may see.
    private static JsonElement Data(CourseNode node, Activity activity, IReadOnlyList<LearnerModule>? modules) =>
        (activity.ModuleId, activity.SchemaVersion) switch
    {
        (LearnerContract.TextModule, 1) => Keep(activity.Payload, LessonData.Default.TextData),
        (LearnerContract.TextModule, MarkdownTextData.Schema) => Formatted(node, activity.Payload),
        (LearnerContract.QuizModule or LearnerContract.MultipleResponseModule, 1) =>
            Keep(activity.Payload, LessonData.Default.QuestionData),
        (var interaction, 1) when LearnerContract.IsInteraction(interaction) => Interaction(activity),
        (var parts, 1) when LearnerContract.IsParts(parts) => Keep(activity.Payload, LessonData.Default.AccordionData),
        (var exercise, 1) when LearnerContract.IsExercise(exercise) || exercise == LearnerContract.SurveyModule =>
            Exercise(node, exercise, activity.Payload),
        (LearnerContract.ScenarioModule, 1) => Scenario(node, activity.Payload),
        (LearnerContract.HotspotsModule, 1) => Keep(activity.Payload, LessonData.Default.HotspotData),
        (LearnerContract.InteractiveVideoModule, 1) => Keep(activity.Payload, LessonData.Default.InteractiveVideoData),
        (LearnerContract.ImageModule, 1) => Keep(activity.Payload, LessonData.Default.ImageData),
        (LearnerContract.AudioModule or LearnerContract.VideoModule, 1) =>
            Keep(activity.Payload, LessonData.Default.MediaData),
        _ => Declared(node, activity, modules?.FirstOrDefault(m =>
                m.ModuleId == activity.ModuleId && m.SchemaVersion == activity.SchemaVersion)),
    };

    private static JsonElement Exercise(CourseNode node, string module, byte[] payload)
    {
        var source = JsonSerializer.Deserialize(payload, LessonData.Default.ExerciseSource)
            ?? throw new InvalidDataException("An activity payload is empty.");
        var (data, problem) = ExerciseSources.Read(module, source);
        return data is null ? throw new InvalidDataException($"“{node.Title}”: {problem}")
            : JsonSerializer.SerializeToElement(data, LessonData.Default.ExerciseData);
    }

    private static JsonElement Scenario(CourseNode node, byte[] payload)
    {
        var source = JsonSerializer.Deserialize(payload, LessonData.Default.ExerciseSource)
            ?? throw new InvalidDataException("An activity payload is empty.");
        var (data, problem) = ScenarioSources.Read(source);
        return data is null ? throw new InvalidDataException($"“{node.Title}”: {problem}")
            : JsonSerializer.SerializeToElement(data, LessonData.Default.ScenarioData);
    }

    // The source stays with the author. The learner receives what it means.
    private static JsonElement Interaction(Activity activity)
    {
        var source = JsonSerializer.Deserialize(activity.Payload, LessonData.Default.AccordionData)
            ?? throw new InvalidDataException("Missing interaction data.");
        InteractionItem Project(AccordionSection item)
        {
            var read = EnlightMarkdown.Parse(item.Body);
            if (read.Diagnostics.FirstOrDefault(d => d.Blocks) is { } problem)
                throw new InvalidDataException(problem.Message);
            var part = new InteractionItem(item.Title, read.Nodes);
            return activity.ModuleId switch
            {
                LearnerContract.ComparisonModule or LearnerContract.SequenceModule =>
                    part with { Picture = item.Picture, Alt = item.Alt },
                LearnerContract.ResourcesModule => part with { Attachment = item.Attachment },
                LearnerContract.DiagramModule => part with { Connections = item.Connections },
                LearnerContract.ZonesModule => part with { Zone = item.Zone },
                LearnerContract.ChartModule => part with { Value = item.Value },
                _ => part
            };
        }
        return JsonSerializer.SerializeToElement(new InteractionData([.. source.Sections.Select(Project)]),
            LessonData.Default.InteractionData);
    }

    private static JsonElement Formatted(CourseNode node, byte[] payload)
    {
        var source = JsonSerializer.Deserialize(payload, LessonData.Default.MarkdownTextData)
            ?? throw new InvalidDataException("An activity payload is empty.");
        if (source.Dialect != MarkdownTextData.Current)
            throw new InvalidDataException(
                $"“{node.Title}” is written in {source.Dialect}, which this version cannot read.");
        MarkdownNode[] Read(string text)
        {
            var read = EnlightMarkdown.Parse(text);
            return read.Diagnostics.FirstOrDefault(d => d.Blocks) is { } problem
                ? throw new InvalidDataException($"“{node.Title}”, line {problem.Line}: {problem.Message}")
                : read.Nodes;
        }
        return JsonSerializer.SerializeToElement(
            new FormattedTextData(source.Summary, Read(source.Text), Read(source.Detail)),
            LessonData.Default.FormattedTextData);
    }

    // Only the declared properties are written, each in its declared type. Whatever else the payload holds stays.
    private static JsonElement Declared(CourseNode node, Activity activity, LearnerModule? module)
    {
        if (module is null)
            throw new InvalidDataException($"“{node.Title}” needs {activity.ModuleId} "
                + $"(schema {activity.SchemaVersion}), which this device cannot deliver.");
        if (!module.Triggers.Contains(activity.Trigger) || activity.Trigger is not ("view" or "acknowledge" or "completed"))
            throw new InvalidDataException($"“{node.Title}” cannot be completed by “{activity.Trigger}”.");
        InvalidDataException Wrong(string what) => new($"“{node.Title}” {what}.");
        try
        {
            using var payload = JsonDocument.Parse(activity.Payload);
            if (payload.RootElement.ValueKind != JsonValueKind.Object) throw Wrong("holds no settings");
            using var bytes = new MemoryStream();
            using (var writer = new Utf8JsonWriter(bytes))
            {
                writer.WriteStartObject();
                foreach (var (name, kind) in module.Fields.OrderBy(f => f.Key, StringComparer.Ordinal))
                {
                    if (!payload.RootElement.TryGetProperty(name, out var value) || !Is(value, kind))
                        throw Wrong($"needs “{name}” as {kind}");
                    writer.WritePropertyName(name);
                    value.WriteTo(writer);
                }
                writer.WriteEndObject();
            }
            using var kept = JsonDocument.Parse(bytes.ToArray());
            return kept.RootElement.Clone();
        }
        catch (JsonException) { throw Wrong("cannot be read"); }

        static bool Text(JsonElement value) =>
            value.ValueKind == JsonValueKind.String && value.GetString()!.Length <= MostText;
        static bool Is(JsonElement value, string kind) => kind switch
        {
            "text" => Text(value),
            "texts" => value.ValueKind == JsonValueKind.Array && value.GetArrayLength() <= MostTexts
                && value.EnumerateArray().All(Text),
            "number" => value.ValueKind == JsonValueKind.Number,
            "flag" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            _ => false,
        };
    }

    // Reading into the learner type and writing it out again drops every property the type does not name.
    private static JsonElement Keep<T>(byte[] payload, JsonTypeInfo<T> type)
    {
        var value = JsonSerializer.Deserialize(payload, type)
            ?? throw new InvalidDataException("An activity payload is empty.");
        return JsonSerializer.SerializeToElement(value, type);
    }

    private static LearnerAsset Deliver(Asset asset)
    {
        var name = Path.GetFileName(asset.RelativePath);
        if (Path.GetFileNameWithoutExtension(name) != asset.Sha256)
            throw new InvalidDataException("An asset is not stored under its digest.");
        return new(asset.Id, $"assets/{name}", asset.Sha256, asset.MediaType);
    }
}
