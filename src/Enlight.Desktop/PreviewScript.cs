using System.Text.Json;
using Enlight.Application;
using Enlight.Contracts;

/// <summary>
/// The one call the editor makes into the preview page. The course goes through the same learner projection
/// as a delivery package, so the preview never holds author-only data.
/// </summary>
internal static class PreviewScript
{
    private const string Player = "https://player.enlight.invalid";

    public static string Show(CourseContent course, Guid page)
    {
        try
        {
            var learner = JsonSerializer.Serialize(LearnerProjection.Create(course), LearnerJson.Default.LearnerCourse);
            return $$"""window.enlightPreview.show({"course":{{learner}},"pageId":"{{page}}","player":"{{Player}}"})""";
        }
        catch (Exception error) when (error is InvalidDataException or JsonException)
        {
            return $"window.enlightPreview.fail(\"{JsonEncodedText.Encode($"Not previewed: {error.Message}")}\")";
        }
    }
}
