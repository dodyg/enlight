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

    /// <summary>
    /// Run in the player's frame. The first call starts listening for clicks, and each call returns the ID of the
    /// part clicked since the last one, or null. Links between parts navigate and select nothing.
    /// </summary>
    public const string Pick = """
        (()=>{if(!window.enlightPick){const p=window.enlightPick={id:null};document.addEventListener('click',e=>{
        if(!(e.target instanceof Element)||e.target.closest('.enl-links'))return;
        const n=e.target.closest('[data-node],[data-part]');if(n)p.id=n.dataset.node??n.dataset.part},true)}
        const id=window.enlightPick.id;window.enlightPick.id=null;return id})()
        """;

    /// <summary>Sets the look of the preview. It reaches the player without loading it again.</summary>
    public static string Theme(CourseContent course, CourseTheme theme)
    {
        return $"window.enlightPreview.theme({PlayerTheme.Json(course, theme)})";
    }

    /// <param name="modules">The other modules this device may run for the course. The rest are noted in place.</param>
    /// <param name="moduleFiles">Names the files of <paramref name="modules"/> that the preview serves.</param>
    public static string Show(
        CourseContent course, Guid page, IReadOnlyList<LearnerModule>? modules = null, string moduleFiles = "")
    {
        try
        {
            var learner = JsonSerializer.Serialize(
                LearnerProjection.Create(course, modules, placeholders: true), LearnerJson.Default.LearnerCourse);
            return $$"""window.enlightPreview.show({"course":{{learner}},"pageId":"{{page}}","player":"{{Player}}","modules":"{{moduleFiles}}"})""";
        }
        catch (Exception error) when (error is InvalidDataException or JsonException)
        {
            return $"window.enlightPreview.fail(\"{JsonEncodedText.Encode($"Not previewed: {error.Message}")}\")";
        }
    }
}
