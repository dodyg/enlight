using System.Globalization;
using Enlight.Application;
using Goo;
using Goo.Widgets;

// The question banks page of its module: which graded questions are drawn, by topic, and how many.
// The draws belong to the course, so they work whether or not this module is on.
internal sealed partial class Workspace
{
    private bool banking;
    // What is typed and not yet set, by question or topic.
    private readonly Dictionary<string, string> bankDrafts = [];

    private void ShowBanks(bool open)
    {
        if (open && (!Tools.Active(DesktopModules.Banks) || !Apply())) return;
        banking = open;
        bankDrafts.Clear();
        launcher.Say("");
        ShowPreview(!open && shown is not null ? 1 : 0);
        Reload();
        Render();
        Rebuild();
        if (!open) FocusSelected();
    }

    private void Banked(Func<Edited> change)
    {
        var result = change();
        launcher.Say(result.Problem ?? "");
        if (result.Problem is null) bankDrafts.Clear();
        Reload();
        Render();
        Rebuild();
    }

    private Blob Draft(string key, string held, string label, string name, Action<string> set)
    {
        var value = bankDrafts.GetValueOrDefault(key, held);
        return new TextField(value, text => bankDrafts[key] = text, label)
        {
            Key = key, Label = label, AccessibilityName = name, ReadOnly = shown!.ReadOnly,
            OnSubmit = _ => set(bankDrafts.GetValueOrDefault(key, held)),
        };
    }

    private Blob BanksPage(Desk desk)
    {
        var column = new List<Blob>();
        if (launcher.Message.Length > 0) column.Add(new Banner(launcher.Message, Tone.Info));
        column.Add(Hint("A question with a topic is drawn: each attempt is asked a number of that topic's questions, "
            + "and keeps them for every submission and when it is resumed. A question without one is always asked."));
        if (desk.Course.Assessment is not { } assessment)
        {
            column.Add(new Text("Mark questions as graded under their Completion rules first."));
            return Page("Question banks", () => ShowBanks(false), column);
        }
        foreach (var draw in assessment.Draws ?? [])
        {
            var topic = draw.Topic;
            var key = $"draw-{topic}";
            column.Add(Heading($"{topic}: {draw.Count} of {draw.Questions.Length}", 15));
            if (draw.Questions.Length < draw.Count)
                column.Add(new Banner($"“{topic}” draws {draw.Count} but holds only {draw.Questions.Length}. "
                    + "The course cannot be published until it has enough.", Tone.Warning) { Key = $"short-{topic}" });
            void Set(string text) => Banked(() => desk.SetDraw(topic,
                int.TryParse(text, CultureInfo.InvariantCulture, out var count) ? count : 0));
            column.Add(Draft(key, draw.Count.ToString(CultureInfo.InvariantCulture), "Questions to draw",
                $"Questions to draw from {topic}", Set));
            if (!desk.ReadOnly)
                column.Add(Buttons($"set-{topic}", new ActionButton("Set the draw",
                    () => Set(bankDrafts.GetValueOrDefault(key, draw.Count.ToString(CultureInfo.InvariantCulture))),
                    ButtonVariant.Outline) { AccessibilityName = $"Set the draw of {topic}" }));
        }
        column.Add(Heading($"Each attempt is asked {CourseRules.Asked(assessment)} graded question(s)", 15));
        var number = 0;
        foreach (var id in assessment.Questions)
        {
            if (desk.Find(id) is not { } node) continue;
            number++;
            var topic = assessment.Draws?.FirstOrDefault(d => d.Questions.Contains(id))?.Topic ?? "";
            var tag = assessment.Tags?.FirstOrDefault(t => t.Question == id);
            var (topicKey, hardKey, forKey) = ($"topic-{id}", $"difficulty-{id}", $"objective-{id}");
            void Keep()
            {
                var topicNow = bankDrafts.GetValueOrDefault(topicKey, topic);
                var difficulty = bankDrafts.GetValueOrDefault(hardKey, tag?.Difficulty ?? "");
                var objective = bankDrafts.GetValueOrDefault(forKey, tag?.Objective ?? "");
                Banked(() =>
                {
                    var moved = topicNow.Trim() == topic ? new Edited(id, null) : desk.SetTopic(id, topicNow);
                    var noted = difficulty.Trim() == (tag?.Difficulty ?? "") && objective.Trim() == (tag?.Objective ?? "");
                    return moved.Problem is not null || noted ? moved : desk.SetTag(id, difficulty, objective);
                });
            }
            var about = new List<Blob>
            {
                new Text($"{number}. {Desk.FieldsOf(node).Question}") { FontWeight = 600 },
                Draft(topicKey, topic, "Topic", $"Topic of question {number}", _ => Keep()),
                Draft(hardKey, tag?.Difficulty ?? "", "Difficulty", $"Difficulty of question {number}", _ => Keep()),
                Draft(forKey, tag?.Objective ?? "", "Objective", $"Objective of question {number}", _ => Keep()),
            };
            if (!desk.ReadOnly)
                about.Add(Buttons($"keep-{number}", new ActionButton("Set", Keep, ButtonVariant.Outline)
                    { AccessibilityName = $"Set question {number}" }));
            column.Add(new Column([.. about]) { Key = id.ToString(), Gap = 6, FlexShrink = 0 });
        }
        return Page("Question banks", () => ShowBanks(false), Keyed(column));
    }
}
