using System.Text.Json.Nodes;
using Enlight.Contracts;

namespace Enlight.Application;

/// <summary>A course theme as the player takes it, the same in the preview and in a package.</summary>
public static class PlayerTheme
{
    public static string Json(CourseContent course, CourseTheme theme)
    {
        var accent = CourseRules.Colours(theme).Accent;
        var values = new JsonObject
        {
            ["preset"] = theme.Preset, ["font"] = theme.Font, ["spacing"] = theme.Spacing,
        };
        if (theme.HideProgress) values["progress"] = false;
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
            values["logo"] = new JsonObject
                { ["url"] = $"assets/{Path.GetFileName(logo.RelativePath)}", ["alt"] = theme.LogoAlt };
        if (course.Assets.FirstOrDefault(a => a.Id == theme.Cover) is { } cover)
            values["cover"] = new JsonObject
                { ["url"] = $"assets/{Path.GetFileName(cover.RelativePath)}", ["alt"] = theme.CoverAlt };
        if (theme.Certificate) values["certificate"] = theme.CertificateNote;
        if (theme.LearnerTools) values["tools"] = true;
        if (theme.ReportQuestions) values["reports"] = true;
        return values.ToJsonString();
    }
}
