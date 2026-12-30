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
