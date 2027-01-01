using System.Globalization;
using Enlight.Application;
using Enlight.Contracts;
using Goo;
using Goo.Widgets;

// The assessment designer (ASMT01): weights, partial credit, choice order and timing, with boundary scores.
internal sealed partial class Workspace
{
    private string minutesText = "0";
    private readonly Dictionary<Guid, string> weightText = [];

    private void ShowAssessment()
    {
        if (!Tools.Active(DesktopModules.Assessment) || shown is not { } open || !Apply()) return;
        minutesText = (open.Course.Assessment?.Rules?.Minutes ?? 0).ToString(CultureInfo.InvariantCulture);
        weightText.Clear();
        OpenTool(new("Assessment designer", desk =>
        {
            var column = new List<Blob>();
            if (desk.Course.Assessment is not { } assessment)
            {
                column.Add(Hint("Mark a question as graded under its Completion rules first."));
                return column;
            }
            var rules = assessment.Rules ?? new();
            void Set(AssessmentRules next)
            {
                if (desk.SetRules(next).Problem is { } problem) launcher.Say(problem);
                else launcher.Say("");
                Rebuild();
            }
            column.Add(new Checkbox(rules.Partial, v => Set(rules with { Partial = v }),
                "Give part of the points for part of an answer"));
            column.Add(Hint("Applies to several-answer, matching and category questions. A wrong tick takes away a right one."));
            column.Add(new Checkbox(rules.Shuffle, v => Set(rules with { Shuffle = v }), "Show choices in another order in each attempt"));
            column.Add(new TextField(minutesText, v => minutesText = v, "0")
                { Label = "Minutes per submission, 0 for no limit", AccessibilityName = "Minutes per submission", MaxLength = 3 });
            column.Add(Buttons("minutes", new ActionButton("Set the time", () => Set(rules with
                { Minutes = int.TryParse(minutesText, CultureInfo.InvariantCulture, out var m) ? m : -1 }), ButtonVariant.Outline)));
            if (rules.Minutes > 0)
                column.Add(new Checkbox(rules.ExtraTime, v => Set(rules with { ExtraTime = v }),
                    "Let a learner ask for half as much time again"));

            column.Add(Heading("Points", 15));
            foreach (var id in assessment.Questions)
            {
                if (desk.Find(id) is not { } question) continue;
                var now = rules.Weights.FirstOrDefault(w => w.Question == id)?.Points ?? 1;
                var text = weightText.GetValueOrDefault(id, now.ToString(CultureInfo.InvariantCulture));
                column.Add(new TextField(text, v => weightText[id] = v, "1")
                    { Label = $"Points for “{question.Title}”", AccessibilityName = $"Points for {question.Title}", MaxLength = 3, Key = id.ToString() });
            }
            column.Add(Buttons("points", new ActionButton("Set the points", () =>
            {
                var weights = assessment.Questions.Select(id => new QuestionWeight(id,
                    weightText.TryGetValue(id, out var v) ? int.TryParse(v, CultureInfo.InvariantCulture, out var p) ? p : -1
                        : rules.Weights.FirstOrDefault(w => w.Question == id)?.Points ?? 1)).ToArray();
                Set(rules with { Weights = weights });
                weightText.Clear();
            }, ButtonVariant.Outline)));

            column.Add(Heading("Boundary scores", 15));
            column.Add(Hint($"Pass mark {assessment.PassPercent}%, {assessment.MaxSubmissions} submissions, and the best counts."));
            foreach (var score in AssessmentSimulation.Run(desk.Course).Take(40))
                column.Add(Line($"{score.Case}: {score.Percent:0.#}%, {(score.Passes ? "passes" : "fails")}."));
            column.Add(Hint("Questions have their own hints and feedback. Link a question to a lesson to send a learner back to it."));
            return column;
        }));
    }
}
