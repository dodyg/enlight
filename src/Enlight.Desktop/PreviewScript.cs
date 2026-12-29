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

    /// <summary>Sets the look of the preview. It reaches the player without loading it again.</summary>
    public static string Theme(CourseContent course, CourseTheme theme)
    {
        var accent = CourseRules.Colours(theme).Accent;
        var values = new System.Text.Json.Nodes.JsonObject
        {
            ["preset"] = theme.Preset, ["font"] = theme.Font, ["spacing"] = theme.Spacing,
        };
        if (theme.Background is { } background) values["background"] = background;
        if (theme.Text is { } text) values["text"] = text;
        if (theme.Accent is { })
        {
            values["accent"] = accent;
            // Black or white on the accent, whichever reads better.
            values["accentText"] = CourseRules.Ratio("#ffffff", accent) >= CourseRules.Ratio("#000000", accent)
                ? "#ffffff" : "#000000";
        }
        if (course.Assets.FirstOrDefault(a => a.Id == theme.Logo) is { } logo)
            values["logo"] = new System.Text.Json.Nodes.JsonObject
                { ["url"] = $"assets/{Path.GetFileName(logo.RelativePath)}", ["alt"] = theme.LogoAlt };
        return $"window.enlightPreview.theme({values.ToJsonString()})";
    }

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
