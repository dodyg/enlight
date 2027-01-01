using System.Text.Json;
using Enlight.Contracts;

namespace Enlight.Application;

/// <summary>Something that would stop a learner or a publisher, and the node to go to for it.</summary>
public sealed record CourseFinding(Guid? Node, string Message);

/// <summary>
/// The player's rules, told to the author before a learner meets them. It follows loadCourse in the player,
/// which refuses a course that breaks one of them.
/// </summary>
public static class CourseRules
{
    public static bool IsQuestion(string? module) => module is not null && LearnerContract.IsGradable(module);

    /// <summary>The triggers that fit a module, the usual one first. Another module's code also reports its own.</summary>
    public static string[] Triggers(string module) => module switch
    {
        LearnerContract.TextModule or LearnerContract.AccordionModule or LearnerContract.HotspotsModule
            or LearnerContract.TabsModule or LearnerContract.ProcessModule or LearnerContract.CarouselModule =>
            ["view", "acknowledge", "open"],
        LearnerContract.ImageModule or LearnerContract.TimelineModule or LearnerContract.GlossaryModule =>
            ["view", "acknowledge"],
        LearnerContract.AudioModule or LearnerContract.VideoModule => ["view", "acknowledge", "ended"],
        LearnerContract.QuizModule or LearnerContract.MultipleResponseModule or LearnerContract.SurveyModule =>
            ["submit"],
        _ when LearnerContract.IsExercise(module) => ["submit"],
        LearnerContract.InteractiveVideoModule => ["view", "acknowledge", "ended", "completed"],
        _ when LearnerContract.IsInteraction(module) => ["completed", "view", "acknowledge"],
        LearnerContract.FlashcardsModule or LearnerContract.ScenarioModule => ["view", "acknowledge", "completed"],
        _ => ["view", "acknowledge", "completed"],
    };

    private static bool Graded(CourseContent course, Guid node) => course.Assessment?.Questions.Contains(node) == true;

    private static CourseNode[] Required(CourseContent course) =>
        [.. course.Nodes.Where(n => n.Activity is { } a && (a.Required || Graded(course, n.Id)))];

    public static CourseFinding[] Check(CourseContent course)
    {
        var found = new List<CourseFinding>();
        foreach (var node in course.Nodes)
        {
            if (node.Activity is not { } activity) continue;
            if (!Triggers(activity.ModuleId).Contains(activity.Trigger))
                found.Add(new(node.Id, $"“{node.Title}” cannot be completed by “{activity.Trigger}”."));
            try
            {
                if (LearnerContract.IsExercise(activity.ModuleId) || activity.ModuleId == LearnerContract.SurveyModule)
                {
                    var source = JsonSerializer.Deserialize(activity.Payload, LessonData.Default.ExerciseSource)!;
                    if (ExerciseSources.Read(activity.ModuleId, source).Problem is { } problem)
                        found.Add(new(node.Id, $"“{node.Title}”: {problem}"));
                    if (activity.ModuleId == LearnerContract.PinModule
                        && !course.Assets.Any(a => node.AssetIds.Contains(a.Id)
                            && a.MediaType.StartsWith("image/", StringComparison.Ordinal)))
                        found.Add(new(node.Id, $"“{node.Title}” has no image."));
                }
                else if (IsQuestion(activity.ModuleId)) Question(node, activity, found);
                else if (LearnerContract.IsInteraction(activity.ModuleId))
                {
                    if (InteractionRules.Problem(activity, course, node) is { } issue)
                        found.Add(new(node.Id, $"“{node.Title}” {issue}"));
                }
                else if (activity.ModuleId == LearnerContract.CarouselModule)
                {
                    if (MarkdownReferences.Assets(activity).Any(id => !course.Assets.Any(a => a.Id == id && node.AssetIds.Contains(id)
                            && a.MediaType.StartsWith("image/", StringComparison.Ordinal))))
                        found.Add(new(node.Id, $"“{node.Title}” shows a picture that is not in the course."));
                }
                else if (activity.ModuleId == LearnerContract.ScenarioModule)
                {
                    var source = JsonSerializer.Deserialize(activity.Payload, LessonData.Default.ExerciseSource)!;
                    if (ScenarioSources.Read(source).Problem is { } problem) found.Add(new(node.Id, $"“{node.Title}”: {problem}"));
                }
                else if (activity.ModuleId == LearnerContract.InteractiveVideoModule) Cues(course, node, activity, found);
                else if (activity.ModuleId == LearnerContract.TextModule
                    && activity.SchemaVersion == MarkdownTextData.Schema && Formatted(course, node, activity, found))
                    continue;
                else if (activity.ModuleId == LearnerContract.TextModule && activity.Trigger == "open"
                    && JsonSerializer.Deserialize(activity.Payload, LessonData.Default.TextData) is { Summary: "" })
                    found.Add(new(node.Id, $"“{node.Title}” completes on opening, but has nothing to open."));
            }
            catch (JsonException) { found.Add(new(node.Id, $"“{node.Title}” cannot be read.")); }
        }

        var required = Required(course);
        if (required.Length == 0) found.Add(new(null, "Nothing is required, so the course can never be completed."));

        // Complete everything that can be reached, in any order. What is left can never be unlocked.
        var index = course.Nodes.ToDictionary(n => n.Id);
        var done = new HashSet<Guid>();
        for (var before = -1; before < done.Count;)
        {
            before = done.Count;
            foreach (var node in required)
                if (Unlocked(index, required, node.Id, done)) done.Add(node.Id);
        }
        foreach (var node in required.Where(n => !done.Contains(n.Id)))
            found.Add(new(node.Id, $"“{node.Title}” can never be unlocked."));

        foreach (var draw in course.Assessment?.Draws ?? [])
            if (draw.Questions.Length < draw.Count)
                found.Add(new(draw.Questions.FirstOrDefault(),
                    $"The bank “{draw.Topic}” draws {draw.Count} but holds only {draw.Questions.Length}."));

        // The assessment is submitted whole, so no graded question may wait for another one.
        var beforeSubmit = required.Where(n => !Graded(course, n.Id)).Select(n => n.Id).ToHashSet();
        foreach (var node in required.Where(n => Graded(course, n.Id) && done.Contains(n.Id)))
            if (!Unlocked(index, required, node.Id, beforeSubmit))
                found.Add(new(node.Id, $"Graded question “{node.Title}” waits for the assessment itself."));
        return [.. found];
    }

    // What would be refused or lead nowhere. True when nothing more can be said of the text.
    private static bool Formatted(CourseContent course, CourseNode node, Activity activity, List<CourseFinding> found)
    {
        var data = JsonSerializer.Deserialize(activity.Payload, LessonData.Default.MarkdownTextData)!;
        if (data.Dialect != MarkdownTextData.Current)
        {
            found.Add(new(node.Id, $"“{node.Title}” is written in {data.Dialect}, which this version cannot read."));
            return true;
        }
        var pages = course.Nodes.Where(n => n.Kind == NodeKind.Page).Select(n => n.Id.ToString("D")).ToHashSet();
        foreach (var text in new[] { data.Text, data.Detail })
        {
            var read = EnlightMarkdown.Parse(text);
            foreach (var problem in read.Diagnostics.Where(d => d.Blocks))
                found.Add(new(node.Id, $"“{node.Title}”, line {problem.Line}: {problem.Message}"));
            foreach (var target in EnlightMarkdown.CourseLinks(read.Nodes).Where(t => !pages.Contains(t)))
                found.Add(new(node.Id, $"“{node.Title}” links to a lesson that is not in the course ({target})."));
            foreach (var image in EnlightMarkdown.OfType(read.Nodes, "image"))
                if (!course.Assets.Any(a => a.Id.ToString("D") == image.Href && node.AssetIds.Contains(a.Id)
                        && a.MediaType.StartsWith("image/", StringComparison.Ordinal)))
                    found.Add(new(node.Id, $"“{node.Title}” shows a picture that the course does not hold."));
            foreach (var reference in EnlightMarkdown.OfType(read.Nodes, "componentRef"))
                if (!course.Nodes.Any(n => n.Id.ToString("D") == reference.Href && n.Id != node.Id && n.Activity is not null))
                    found.Add(new(node.Id, $"“{node.Title}” refers to an activity that is not in the course."));
        }
        return false;
    }

    private static void Cues(CourseContent course, CourseNode node, Activity activity, List<CourseFinding> found)
    {
        var data = JsonSerializer.Deserialize(activity.Payload, LessonData.Default.InteractiveVideoData)!;
        if (data.Cues.Length > 30) found.Add(new(node.Id, $"“{node.Title}” has more than 30 stops."));
        foreach (var cue in data.Cues)
        {
            var wrong = cue.At < 0 || string.IsNullOrWhiteSpace(cue.Title) || cue.Kind switch
            {
                "question" => cue.Choices.Length is < 2 or > 30 || cue.Choices.Any(string.IsNullOrWhiteSpace)
                    || cue.Correct.Length == 0 || cue.Correct.Any(i => i < 0 || i >= cue.Choices.Length),
                "link" => !course.Nodes.Any(n => n.Kind == NodeKind.Page && n.Id.ToString("D") == cue.Page),
                "note" => false,
                _ => true,
            };
            if (wrong) found.Add(new(node.Id, $"“{node.Title}”: the stop “{cue.Title}” is not complete."));
        }
        if (activity.Trigger == "completed" && !data.Cues.Any(c => c.Kind == "question"))
            found.Add(new(node.Id, $"“{node.Title}” completes on its questions, but has none."));
    }

    private static void Question(CourseNode node, Activity activity, List<CourseFinding> found)
    {
        var data = JsonSerializer.Deserialize(activity.Payload, LessonData.Default.QuestionData)!;
        if (string.IsNullOrWhiteSpace(data.Question)) found.Add(new(node.Id, $"“{node.Title}” asks nothing."));
        if (data.Choices.Length < 2 || data.Choices.Any(string.IsNullOrWhiteSpace))
            found.Add(new(node.Id, $"“{node.Title}” needs at least two choices."));
        if (data.Correct.Length == 0 || data.Correct.Distinct().Count() != data.Correct.Length
            || data.Correct.Any(i => i < 0 || i >= data.Choices.Length)
            || activity.ModuleId == LearnerContract.QuizModule && data.Correct.Length != 1)
            found.Add(new(node.Id, $"“{node.Title}” has an invalid answer key."));
    }

    // A node's prerequisites, and its ancestors', are met when the required work at or below each is done.
    private static bool Unlocked(Dictionary<Guid, CourseNode> index, CourseNode[] required, Guid id,
        HashSet<Guid> done)
    {
        bool Within(Guid outer, CourseNode inner)
        {
            for (CourseNode? node = inner; node is not null; node = index.GetValueOrDefault(node.ParentId))
                if (node.Id == outer) return true;
            return false;
        }
        for (var node = index.GetValueOrDefault(id); node is not null; node = index.GetValueOrDefault(node.ParentId))
            if (node.Prerequisites.Any(p => required.Any(r => !done.Contains(r.Id) && Within(p, r)))) return false;
        return true;
    }

    /// <summary>How many graded questions one attempt is asked.</summary>
    public static int Asked(Assessment assessment) => assessment.Questions.Length
        - (assessment.Draws ?? []).Sum(d => d.Questions.Length - Math.Min(d.Count, d.Questions.Length));

    /// <summary>The fewest correct answers that reach the pass mark.</summary>
    public static int ToPass(int questions, int percent) => (questions * percent + 99) / 100;

    /// <summary>What completes the course, how it is scored and what the learner should expect.</summary>
    public static string[] Expected(CourseContent course)
    {
        static string Count(int n, string one, string? many = null) => $"{n} {(n == 1 ? one : many ?? one + "s")}";
        var required = Required(course);
        var others = required.Count(n => !Graded(course, n.Id));
        var practice = course.Nodes.Count(n => IsQuestion(n.Activity?.ModuleId) && !Graded(course, n.Id));
        List<string> lines = [];
        if (course.Assessment is { } a)
        {
            // What one attempt is asked.
            var n = Asked(a);
            var pass = ToPass(n, a.PassPercent);
            lines.Add($"Completion: {Count(others, "required activity", "required activities")} and one "
                + "submission of the assessment.");
            lines.Add($"Score: one point for each of {Count(n, "graded question")}, only for the exact answer.");
            lines.Add($"Pass: at least {pass} of {n} correct (pass mark {a.PassPercent}%).");
            lines.Add($"Attempts: {Count(a.MaxSubmissions, "submission")}; the best score counts.");
            foreach (var draw in a.Draws ?? [])
                lines.Add($"Draw: {draw.Count} of {Count(draw.Questions.Length, "question")} on “{draw.Topic}”, "
                    + "the same ones for every submission of an attempt.");
        }
        else
            lines.Add($"Completion: {Count(required.Length, "required activity", "required activities")}. "
                + "No score, so never passed or failed.");
        if (practice > 0) lines.Add($"{Count(practice, "practice question")}: never changes the score.");
        return [.. lines];
    }

    /// <summary>The colour pairs a theme chooses that are hard to read (WCAG contrast below 4.5 to 1).</summary>
    public static string[] Contrast(CourseTheme theme)
    {
        var (background, text, accent) = Colours(theme);
        List<string> weak = [];
        if (Ratio(text, background) < 4.5) weak.Add("Text is hard to read on the background.");
        if (Ratio(accent, background) < 4.5) weak.Add("The accent colour is hard to read on the background.");
        return [.. weak];
    }

    /// <summary>The colours in force: the theme's own, else the preset's as player.ts has them.</summary>
    public static (string Background, string Text, string Accent) Colours(CourseTheme theme) => theme.Preset == "dark"
        ? (theme.Background ?? "#14171c", theme.Text ?? "#eef0f4", theme.Accent ?? "#9dbcff")
        : (theme.Background ?? "#ffffff", theme.Text ?? "#1a1d23", theme.Accent ?? "#1f4fbf");

    /// <summary>Black or white, whichever reads better on the accent.</summary>
    public static string OnAccent(string accent) =>
        Ratio("#ffffff", accent) >= Ratio("#000000", accent) ? "#ffffff" : "#000000";

    public static bool IsColour(string value) =>
        value.Length == 7 && value[0] == '#' && value.Skip(1).All(char.IsAsciiHexDigit);

    public static double Ratio(string first, string second)
    {
        static double Light(string colour)
        {
            double Channel(int at)
            {
                var c = Convert.ToInt32(colour.Substring(at, 2), 16) / 255.0;
                return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Channel(1) + 0.7152 * Channel(3) + 0.0722 * Channel(5);
        }
        var (a, b) = (Light(first), Light(second));
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }
}
