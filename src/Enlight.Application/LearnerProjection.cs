using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Enlight.Contracts;

namespace Enlight.Application;

// Reads author payloads. Unlike the contract's own reader it skips unknown properties, which is how they are dropped.
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true)]
[JsonSerializable(typeof(TextData))]
[JsonSerializable(typeof(QuestionData))]
[JsonSerializable(typeof(AccordionData))]
[JsonSerializable(typeof(ImageData))]
[JsonSerializable(typeof(MediaData))]
internal sealed partial class LessonData : JsonSerializerContext;

/// <summary>
/// Builds the immutable learner data for one revision. Every field is copied by name, so presets, pins,
/// extensions, history and project paths have no way in.
/// </summary>
public static class LearnerProjection
{
    public static LearnerCourse Create(CourseContent course)
    {
        var used = course.Nodes.SelectMany(n => n.AssetIds).ToHashSet();
        return new(LearnerContract.Version, course.Header.Id, course.Header.Revision, course.Header.Title,
            course.Nodes.Select(n => new LearnerNode(n.Id, n.ParentId, n.Kind.ToString().ToLowerInvariant(), n.Title,
                n.ReadingOrder, [.. n.Prerequisites], [.. n.Links], [.. n.AssetIds],
                n.Activity is { } a
                    ? new LearnerActivity(a.ModuleId, a.SchemaVersion, a.Required, a.Trigger, Data(a))
                    : null) { Paired = n.Paired }).ToArray(),
            course.Assets.Where(a => used.Contains(a.Id)).Select(Deliver).ToArray(),
            course.Assessment is { } s ? new([.. s.Questions], s.PassPercent, s.MaxSubmissions) : null);
    }

    // A payload belongs to its module, so only a module the host knows can say what a learner may see.
    private static JsonElement Data(Activity activity) => (activity.ModuleId, activity.SchemaVersion) switch
    {
        (LearnerContract.TextModule, 1) => Keep(activity.Payload, LessonData.Default.TextData),
        (LearnerContract.QuizModule or LearnerContract.MultipleResponseModule, 1) =>
            Keep(activity.Payload, LessonData.Default.QuestionData),
        (LearnerContract.AccordionModule, 1) => Keep(activity.Payload, LessonData.Default.AccordionData),
        (LearnerContract.ImageModule, 1) => Keep(activity.Payload, LessonData.Default.ImageData),
        (LearnerContract.AudioModule or LearnerContract.VideoModule, 1) =>
            Keep(activity.Payload, LessonData.Default.MediaData),
        _ => throw new InvalidDataException(
            $"The player cannot show an activity of {activity.ModuleId} (schema {activity.SchemaVersion}) yet."),
    };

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
