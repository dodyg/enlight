using System.Text.Json;
using Enlight.Application;
using Enlight.Contracts;
using Goo;
using Goo.Widgets;

// Exercises and surveys: the question types that are written as a question and lines of answers.
internal sealed partial class Desk
{
    /// <summary>A new exercise holding an example to write over, after the selection.</summary>
    public Edited InsertExercise(Guid selected, string module, Guid? asset = null) =>
        InsertComponent(selected, ExerciseTypes.Name(module), new(module, 1, false, "submit",
            JsonSerializer.SerializeToUtf8Bytes(ExerciseSources.Example(module), LessonJson.Default.ExerciseSource)),
            asset is { } picture ? [picture] : []);

    public Edited InsertTrueFalse(Guid selected) =>
        InsertComponent(selected, "True or false", new(Templates.QuizModule, 1, false, "submit",
            JsonSerializer.SerializeToUtf8Bytes(new QuizQuestion("The statement is true.", ["True", "False"], [0]),
                LessonJson.Default.QuizQuestion)), []);
}

internal static class ExerciseTypes
{
    /// <summary>Each type as its module, its name and the command that inserts it.</summary>
    public static readonly (string Module, string Name)[] All =
    [
        (LearnerContract.ShortAnswerModule, "Short answer"),
        (LearnerContract.NumericModule, "Number answer"),
        (LearnerContract.BlanksModule, "Fill in the blanks"),
        (LearnerContract.CategorizeModule, "Sort into categories"),
        (LearnerContract.MatchingModule, "Matching"),
        (LearnerContract.OrderingModule, "Ordering"),
        (LearnerContract.PinModule, "Image question"),
        (LearnerContract.SurveyModule, "Survey"),
    ];

    public static bool Is(string? module) => All.Any(t => t.Module == module);
    public static string Name(string module) => All.First(t => t.Module == module).Name;
}

internal sealed partial class Workspace
{
    private void ExerciseFields(List<Blob> column, List<Blob> properties, CourseNode node,
        Func<string, string, Func<string, Fields>, Blob> area)
    {
        var module = node.Activity!.ModuleId;
        column.Add(new TextArea(fields.Question, text => Type(fields with { Question = text }), "Question")
            { Key = $"Question-{node.Id}", Label = "Question", AccessibilityName = "Question", Handle = questionBox });
        column.Add(Hint(ExerciseSources.Format(module)));
        column.Add(area("Answers", fields.Text, text => fields with { Text = text }));
        if (module == LearnerContract.SurveyModule) return;
        properties.Add(area("Hint (optional)", fields.Hint, text => fields with { Hint = text }));
        properties.Add(area("Feedback when correct (optional)", fields.FeedbackCorrect,
            text => fields with { FeedbackCorrect = text }));
        properties.Add(area("Feedback when not correct (optional)", fields.FeedbackIncorrect,
            text => fields with { FeedbackIncorrect = text }));
    }

    private void InsertImageQuestion() => Choose("Choose the picture", "png;jpg;jpeg;webp", path => Act(d =>
        d.Import(path) is { Node: { } asset } ? d.InsertExercise(selected, LearnerContract.PinModule, asset)
            : global::Edited.Refused("The picture could not be imported.")));
}

internal sealed partial class Desk
{
    public Edited InsertScenario(Guid selected) =>
        InsertComponent(selected, "Scenario", new(LearnerContract.ScenarioModule, 1, false, "view",
            JsonSerializer.SerializeToUtf8Bytes(ScenarioSources.Example, LessonJson.Default.ExerciseSource)), []);

    private string ObjectivesFile => Path.Combine(Folder, "objectives.txt");

    /// <summary>What each lesson is meant to achieve. A note for authors, never published.</summary>
    public Dictionary<Guid, string> Objectives() => !File.Exists(ObjectivesFile) ? []
        : File.ReadAllLines(ObjectivesFile).Select(l => l.Split(' ', 2))
            .Where(p => p.Length == 2 && Guid.TryParse(p[0], out _))
            .GroupBy(p => Guid.Parse(p[0])).ToDictionary(g => g.Key, g => g.Last()[1]);

    public void SetObjective(Guid page, string objective)
    {
        var all = Objectives();
        all[page] = objective.ReplaceLineEndings(" ").Trim();
        File.WriteAllLines(ObjectivesFile, all.Where(o => o.Value.Length > 0).Select(o => $"{o.Key} {o.Value}"));
    }

    /// <summary>What leaves part of the course uncovered.</summary>
    public string[] CoverageGaps()
    {
        var objectives = Objectives();
        var graded = course.Assessment?.Questions.Select(q => PageOf(q)).ToHashSet() ?? [];
        var gaps = new List<string>();
        foreach (var page in Pages)
        {
            var parts = course.Nodes.Where(n => n.Activity is not null && PageOf(n.Id) == page.Id).ToArray();
            if (!objectives.ContainsKey(page.Id)) gaps.Add($"“{page.Title}” has no objective.");
            else if (!parts.Any(n => CourseRules.IsQuestion(n.Activity!.ModuleId)))
                gaps.Add($"“{page.Title}” has an objective and no question that tries it.");
            if (!parts.Any(n => n.Activity!.Required) && !graded.Contains(page.Id))
                gaps.Add($"Nothing in “{page.Title}” has to be done.");
        }
        return [.. gaps];
    }
}
