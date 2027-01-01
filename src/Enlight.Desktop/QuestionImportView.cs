using System.Globalization;
using System.Text.Json;
using Enlight.Application;
using Enlight.Contracts;
using Goo;
using Goo.Widgets;

// Questions from CSV, Moodle XML or QTI files, read and shown before anything is added.
internal sealed partial class Desk
{
    /// <summary>The activity one imported question becomes, or why it cannot be kept.</summary>
    private static (Activity? Activity, string? Problem) Made(ImportedQuestion question)
    {
        static string? Said(string text) => text.Length == 0 ? null : text;
        static string Number(double value) => value.ToString("0.##########", CultureInfo.InvariantCulture);
        if (question.Kind is ImportedKind.OneAnswer or ImportedKind.SeveralAnswers)
        {
            var quiz = new QuizQuestion(question.Question, question.Choices, question.Correct)
                { FeedbackCorrect = Said(question.FeedbackCorrect), FeedbackIncorrect = Said(question.FeedbackIncorrect) };
            return (new(question.Kind == ImportedKind.OneAnswer ? Templates.QuizModule : LearnerContract.MultipleResponseModule,
                1, false, "submit", JsonSerializer.SerializeToUtf8Bytes(quiz, LessonJson.Default.QuizQuestion)), null);
        }
        string module, lines;
        switch (question.Kind)
        {
            case ImportedKind.ShortAnswer:
                (module, lines) = (LearnerContract.ShortAnswerModule, string.Join('\n', question.Choices));
                break;
            case ImportedKind.Numeric:
                (module, lines) = (LearnerContract.NumericModule, $"{Number(question.Value)} ± {Number(question.Tolerance)}");
                break;
            default:
                var right = question.Choices.Select(c => c[(c.IndexOf('=') + 1)..].Trim()).ToArray();
                module = right.Distinct().Count() == right.Length ? LearnerContract.MatchingModule : LearnerContract.CategorizeModule;
                lines = string.Join('\n', question.Choices);
                break;
        }
        var source = new ExerciseSource(question.Question.ReplaceLineEndings(" "), lines)
            { FeedbackCorrect = Said(question.FeedbackCorrect), FeedbackIncorrect = Said(question.FeedbackIncorrect) };
        return ExerciseSources.Read(module, source).Problem is { } problem ? (null, problem)
            : (new(module, 1, false, "submit", JsonSerializer.SerializeToUtf8Bytes(source, LessonJson.Default.ExerciseSource)), null);
    }

    /// <summary>
    /// Adds the questions as graded ones on a lesson of their own, with their points and, by topic, their banks.
    /// It is one change that one undo takes back. Returns the lesson and what was left out.
    /// </summary>
    public (Edited Written, string[] Skipped) ImportQuestions(ImportedQuestion[] questions)
    {
        if (!Ready(out var problem)) return (Edited.Refused(problem), []);
        var skipped = new List<string>();
        var page = new CourseNode(Guid.NewGuid(), course.Header.Id, NodeKind.Page, "Imported questions", 0, [], [], [], null);
        var article = new CourseNode(Guid.NewGuid(), page.Id, NodeKind.Article, "Questions", 0, [], [], [], null);
        var block = new CourseNode(Guid.NewGuid(), article.Id, NodeKind.Block, "Questions", 0, [], [], [], null);
        var changes = new List<NodeEdit>
        {
            new InsertNode(page, Children(course.Header.Id).Length), new InsertNode(article, 0), new InsertNode(block, 0),
        };
        var added = new List<(Guid Id, ImportedQuestion Question)>();
        foreach (var question in questions)
        {
            var (activity, why) = Made(question);
            var title = question.Title.ReplaceLineEndings(" ").Trim();
            title = title.Length > 80 ? title[..80] : title;
            if (activity is null) { skipped.Add($"“{title}”: {why}"); continue; }
            var node = new CourseNode(Guid.NewGuid(), block.Id, NodeKind.Component, UsableTitle(title) ? title : "Question",
                0, [], [], [], activity);
            changes.Add(new InsertNode(node, added.Count));
            added.Add((node.Id, question));
        }
        if (added.Count == 0) return (Edited.Refused("No question could be imported."), [.. skipped]);

        var now = course.Assessment ?? new([], 80, 1);
        var rules = now.Rules ?? new();
        QuestionWeight[] weights = [.. rules.Weights,
            .. added.Where(a => a.Question.Points != 1).Select(a => new QuestionWeight(a.Id, a.Question.Points))];
        var draws = (now.Draws ?? []).ToList();
        foreach (var bank in added.Where(a => a.Question.Topic.Length > 0).GroupBy(a => a.Question.Topic.Trim()))
        {
            var at = draws.FindIndex(d => string.Equals(d.Topic, bank.Key, StringComparison.CurrentCultureIgnoreCase));
            // A new bank asks all it holds until the author sets fewer.
            if (at < 0) draws.Add(new(bank.Key, Math.Min(bank.Count(), 100), [.. bank.Select(a => a.Id)]));
            else draws[at] = draws[at] with { Questions = [.. draws[at].Questions, .. bank.Select(a => a.Id)] };
        }
        changes.Add(new SetAssessment(now with
        {
            Questions = [.. now.Questions, .. added.Select(a => a.Id)],
            Draws = draws.Count == 0 ? null : [.. draws],
            Rules = now.Rules is null && weights.Length == 0 ? null : rules with { Weights = weights },
        }));
        return (Apply(page.Id, [.. changes]), [.. skipped]);
    }
}

internal sealed partial class Workspace
{
    private void ShowQuestionImport()
    {
        if (!Tools.Active(DesktopModules.Import) || !Apply()) return;
        QuestionImportResult? read = null;
        var report = "";
        OpenTool(new("Import questions", desk =>
        {
            var column = new List<Blob>
            {
                Hint("Reads Moodle XML, QTI 2.x item files and CSV. A CSV file starts with these columns: "
                    + $"{QuestionImport.CsvColumns}. Types: one, several, short, numeric, match."),
                Buttons("questions", new ActionButton("Choose a file…", () => Run(async () =>
                {
                    if (await launcher.ChooseFileAsync("Choose the questions", "Question files", "csv;xml") is not { } path) return;
                    if (new FileInfo(path).Length > 2_000_000) { report = "The file is larger than 2 MB."; read = null; }
                    else { read = QuestionImport.Read(path, await File.ReadAllTextAsync(path)); report = ""; }
                    Rebuild();
                }), ButtonVariant.Primary)),
            };
            if (report.Length > 0) column.Add(new Banner(report, Tone.Info));
            if (read is not { } found) return column;
            column.Add(Heading($"{found.Questions.Length} questions to add, {found.Skipped.Length} left out", 15));
            foreach (var reason in found.Skipped.Take(30)) column.Add(Line(reason));
            foreach (var question in found.Questions.Take(30))
                column.Add(Line($"{question.Question} ({question.Points} points{(question.Topic.Length > 0 ? $", {question.Topic}" : "")})"));
            column.Add(Hint("They are added as graded questions on a new lesson. Pictures, partial scores and penalties are not imported."));
            if (!desk.ReadOnly && found.Questions.Length > 0)
                column.Add(Buttons("add-questions", new ActionButton("Add them", () =>
                {
                    var (written, skipped) = desk.ImportQuestions(found.Questions);
                    report = written.Problem ?? $"Added. {string.Join(" ", skipped.Take(8))}";
                    read = null;
                    Reload();
                    Rebuild();
                }, ButtonVariant.Outline)));
            return column;
        }));
    }
}
