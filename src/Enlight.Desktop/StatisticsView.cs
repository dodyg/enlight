using System.Text;
using System.Text.Json;
using Enlight.Application;
using Enlight.Assets;
using Enlight.Contracts;
using Goo;
using Goo.Widgets;

/// <summary>What a lesson asks of a learner. Seconds of sound or video that cannot be read are counted apart.</summary>
internal sealed record LessonStatistics(Guid Page, string Title, int Words, double MediaSeconds, int UnknownMedia,
    double PracticeSeconds, double RequiredPracticeSeconds)
{
    public double ReadingSeconds => Words * 60.0 / CourseStatistics.WordsAMinute;
    public double Seconds => ReadingSeconds + MediaSeconds + PracticeSeconds;
}

internal static class CourseStatistics
{
    public const int WordsAMinute = 200;
    public const int QuestionSeconds = 60, PartSeconds = 20, StopSeconds = 30;

    // Words the learner reads. A transcript or description stands in for something else, so is not counted.
    private static readonly HashSet<string> Read = new(StringComparer.Ordinal)
        { "text", "title", "body", "summary", "detail", "question", "choices", "caption", "feedbackCorrect", "feedbackIncorrect" };
    private static readonly HashSet<string> Blocks = new(StringComparer.Ordinal)
        { "p", "heading", "li", "td", "th", "code", "dt", "dd" };

    public static LessonStatistics[] Measure(Desk desk)
    {
        // What the learner receives, so that nothing private is counted and Markdown has no punctuation.
        var learner = LearnerProjection.Create(desk.Course, placeholders: true);
        return [.. desk.Pages.Select(page =>
        {
            var words = new StringBuilder(page.Title);
            double media = 0, practice = 0, required = 0;
            var unknown = 0;
            foreach (var node in learner.Nodes.Where(n => n.Activity is not null && desk.PageOf(n.Id) == page.Id))
            {
                var activity = node.Activity!;
                words.Append(' ').Append(node.Title).Append(' ');
                Collect(activity.Data, false, words);
                var seconds = activity.ModuleId switch
                {
                    LearnerContract.QuizModule or LearnerContract.MultipleResponseModule => QuestionSeconds,
                    LearnerContract.AccordionModule or LearnerContract.TabsModule or LearnerContract.FlashcardsModule
                        or LearnerContract.HotspotsModule => PartSeconds * Count(activity.Data, "sections"),
                    LearnerContract.InteractiveVideoModule => StopSeconds * Count(activity.Data, "cues"),
                    _ => 0,
                };
                practice += seconds;
                if (activity.Required) required += seconds;
                if (activity.ModuleId is not (LearnerContract.AudioModule or LearnerContract.VideoModule
                        or LearnerContract.InteractiveVideoModule))
                    continue;
                foreach (var asset in node.AssetIds.Select(desk.FindAsset).OfType<Asset>()
                             .Where(a => a.MediaType.StartsWith("audio/", StringComparison.Ordinal)
                                 || a.MediaType.StartsWith("video/", StringComparison.Ordinal)))
                    if (MediaLength.Of(Path.Combine(desk.Folder, asset.RelativePath)) is { } length) media += length;
                    else unknown++;
            }
            var count = words.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Count(w => w.Any(char.IsLetterOrDigit));
            return new LessonStatistics(page.Id, page.Title, count, media, unknown, practice, required);
        })];
    }

    private static int Count(JsonElement data, string name) =>
        data.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array ? list.GetArrayLength() : 0;

    // Runs of formatted text join as written; a space follows each block.
    private static void Collect(JsonElement value, bool read, StringBuilder into)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.String when read:
                into.Append(value.GetString());
                break;
            case JsonValueKind.Array:
                foreach (var item in value.EnumerateArray())
                {
                    Collect(item, read, into);
                    if (item.ValueKind == JsonValueKind.String) into.Append(' ');
                }
                break;
            case JsonValueKind.Object:
                var node = value.TryGetProperty("type", out var type);
                foreach (var property in value.EnumerateObject())
                {
                    var words = Read.Contains(property.Name);
                    Collect(property.Value, words, into);
                    // A plain field ends where it ends; the text of a run goes on into the next.
                    if (words && property.Value.ValueKind == JsonValueKind.String && !(node && property.Name == "text"))
                        into.Append(' ');
                }
                if (!node || Blocks.Contains(type.GetString() ?? "")) into.Append(' ');
                break;
        }
    }

    public static string Time(double seconds) => seconds < 60 ? $"{Math.Ceiling(seconds):0} s"
        : $"{Math.Ceiling(seconds / 60):0} min";
}

internal sealed partial class Workspace
{
    private bool counting;
    internal bool Counting => counting;

    private void ShowStatistics(bool open)
    {
        if (open && (!Tools.Active(DesktopModules.Statistics) || !Apply())) return;
        counting = open;
        launcher.Say("");
        ShowPreview(!open && shown is not null ? 1 : 0);
        if (open) Recall();
        Reload();
        Render();
        Rebuild();
        if (!open) FocusSelected();
    }

    private Blob StatisticsPage(Desk desk)
    {
        var column = new List<Blob>();
        var lessons = CourseStatistics.Measure(desk);
        var unknown = lessons.Sum(l => l.UnknownMedia);
        string Line(int words, double reading, double media, double practice, double required) =>
            $"{words} words · reading {CourseStatistics.Time(reading)} · sound and video {CourseStatistics.Time(media)} · "
            + $"practice {CourseStatistics.Time(practice)}, of which required {CourseStatistics.Time(required)}";
        column.Add(Heading($"Whole course: about {CourseStatistics.Time(lessons.Sum(l => l.Seconds))}", 16));
        column.Add(new Text(Line(lessons.Sum(l => l.Words), lessons.Sum(l => l.ReadingSeconds), lessons.Sum(l => l.MediaSeconds),
            lessons.Sum(l => l.PracticeSeconds), lessons.Sum(l => l.RequiredPracticeSeconds))));
        if (unknown > 0) column.Add(new Banner($"The length of {unknown} sound or video file(s) cannot be read and is not included.", Tone.Warning));
        column.Add(Hint($"Assumed: {CourseStatistics.WordsAMinute} words a minute, {CourseStatistics.QuestionSeconds} s a question, "
            + $"{CourseStatistics.PartSeconds} s a tab, card, section or place, and {CourseStatistics.StopSeconds} s a video stop. "
            + "Every lesson is counted, also those a learner may skip, and every question of a bank."));
        foreach (var lesson in lessons)
        {
            column.Add(new Text($"{lesson.Title}: about {CourseStatistics.Time(lesson.Seconds)}")
                { FontWeight = 600, Key = $"stat-{lesson.Page}" });
            column.Add(Hint(Line(lesson.Words, lesson.ReadingSeconds, lesson.MediaSeconds, lesson.PracticeSeconds,
                lesson.RequiredPracticeSeconds)));
        }
        return Page("Course statistics", () => ShowStatistics(false), column);
    }
}
