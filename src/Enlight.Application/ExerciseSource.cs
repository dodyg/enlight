using System.Globalization;
using System.Text.RegularExpressions;
using Enlight.Contracts;

namespace Enlight.Application;

/// <summary>
/// The author payload of an exercise or survey: the question, and the answers written as lines. One field is
/// quicker to write than a form for each part, and every type is read here.
/// </summary>
public sealed record ExerciseSource(string Question, string Source)
{
    public string? Hint { get; init; }
    public string? FeedbackCorrect { get; init; }
    public string? FeedbackIncorrect { get; init; }
}

public static partial class ExerciseSources
{
    public const int Most = 20, AnswerCharacters = 60, GapCharacters = 30;

    /// <summary>How the answers are written, for the editor.</summary>
    public static string Format(string module) => module switch
    {
        LearnerContract.ShortAnswerModule => "One accepted answer per line. Add a line “case: exact” to mind capitals.",
        LearnerContract.NumericModule => "The number, then ± and how far off still counts, such as 12.5 ± 0.5.",
        LearnerContract.BlanksModule => "The passage, with each gap as {{answer}} or {{answer|also accepted}}.",
        LearnerContract.CategorizeModule => "One thing per line, then = and its category.",
        LearnerContract.MatchingModule => "One pair per line: the prompt, then = and its match.",
        LearnerContract.OrderingModule => "One step per line, in the right order.",
        LearnerContract.PinModule => "A line “alt: what the picture shows”, then a place per line as name @ across, down (0 to 100). "
            + "Put * before the right one.",
        _ => "One statement per line. A line “scale: a, b, c” changes the answers offered.",
    };

    public static ExerciseSource Example(string module) => module switch
    {
        LearnerContract.ShortAnswerModule => new("What do you wear on the loading bay?", "helmet\nsafety helmet"),
        LearnerContract.NumericModule => new("What is the speed limit inside, in km/h?", "8 ± 0"),
        LearnerContract.BlanksModule => new("Complete the sentence.", "Always walk on the {{marked|painted}} path."),
        LearnerContract.CategorizeModule => new("Sort each item.", "Helmet = Protective equipment\nForklift = Vehicle"),
        LearnerContract.MatchingModule => new("Match each sign with its meaning.", "Red circle = Forbidden\nBlue circle = Required"),
        LearnerContract.OrderingModule => new("Put the steps in order.", "Stop the vehicle\nApply the brake\nStep down"),
        LearnerContract.PinModule => new("Where is the exit?", "alt: Plan of the loading bay\n*Exit @ 20, 30\nOffice @ 70, 60"),
        _ => new("How was this lesson?", "It was clear.\nI can use it at work."),
    };

    private static readonly string[] Agreement = ["Strongly disagree", "Disagree", "Neutral", "Agree", "Strongly agree"];

    public static (ExerciseData? Data, string? Problem) Read(string module, ExerciseSource source)
    {
        if (string.IsNullOrWhiteSpace(source.Question)) return (null, "Ask a question.");
        var lines = source.Source.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        var data = new ExerciseData(source.Question.Trim(), [], [], [], [], [])
        {
            Hint = Said(source.Hint), FeedbackCorrect = Said(source.FeedbackCorrect), FeedbackIncorrect = Said(source.FeedbackIncorrect),
        };
        static string? Said(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        static (ExerciseData?, string?) No(string why) => (null, why);
        // A line that sets something, taken out of the answers.
        string? Setting(string name)
        {
            var at = lines.FindIndex(l => l.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase));
            if (at < 0) return null;
            var value = lines[at][(name.Length + 1)..].Trim();
            lines.RemoveAt(at);
            return value;
        }

        switch (module)
        {
            case LearnerContract.ShortAnswerModule:
                var exact = Setting("case")?.Equals("exact", StringComparison.OrdinalIgnoreCase) == true;
                if (lines.Count is 0 or > Most) return No("Give from one to 20 accepted answers.");
                if (lines.Any(l => l.Length > AnswerCharacters)) return No("An answer is at most 60 characters.");
                return (data with { Accepted = [[.. lines]], ExactCase = exact }, null);

            case LearnerContract.NumericModule:
                if (lines.Count != 1 || Number().Match(lines[0]) is not { Success: true } match)
                    return No("Write one number, such as 12.5 ± 0.5.");
                static double Read(string text) => double.Parse(text.Replace(',', '.'), CultureInfo.InvariantCulture);
                return (data with
                {
                    Value = Read(match.Groups[1].Value),
                    Tolerance = match.Groups[2].Success ? Read(match.Groups[2].Value) : 0,
                }, null);

            case LearnerContract.BlanksModule:
                var passage = string.Join("\n", lines);
                var parts = new List<string>();
                var gaps = new List<string[]>();
                var from = 0;
                foreach (Match gap in Gap().Matches(passage))
                {
                    parts.Add(passage[from..gap.Index]);
                    var answers = gap.Groups[1].Value.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                    if (answers.Length == 0 || answers.Any(a => a.Length > GapCharacters))
                        return No("Each gap needs an answer of at most 30 characters.");
                    gaps.Add(answers);
                    from = gap.Index + gap.Length;
                }
                parts.Add(passage[from..]);
                if (gaps.Count is 0 or > 10) return No("Mark from one to ten gaps as {{answer}}.");
                return (data with { Parts = [.. parts], Accepted = [.. gaps] }, null);

            case LearnerContract.CategorizeModule or LearnerContract.MatchingModule:
                var pairs = lines.Select(l => l.Split('=', 2, StringSplitOptions.TrimEntries)).ToArray();
                if (pairs.Length is < 2 or > Most || pairs.Any(p => p.Length != 2 || p[0].Length == 0 || p[1].Length == 0))
                    return No("Write from 2 to 20 lines as thing = what it goes with.");
                if (pairs.Select(p => p[0]).Distinct().Count() != pairs.Length) return No("Each thing is written once.");
                // Sorted, so that the order says nothing of the answer.
                string[] options = [.. pairs.Select(p => p[1]).Distinct().Order(StringComparer.Ordinal)];
                if (options.Length < 2) return No("Give at least two different answers to choose from.");
                if (module == LearnerContract.MatchingModule && options.Length != pairs.Length)
                    return No("In a match every answer is different. To sort several into one, use categories.");
                return (data with
                {
                    Choices = [.. pairs.Select(p => p[0])], Options = options,
                    Correct = [.. pairs.Select(p => Array.IndexOf(options, p[1]))],
                }, null);

            case LearnerContract.OrderingModule:
                if (lines.Count is < 2 or > Most || lines.Distinct().Count() != lines.Count)
                    return No("Write from 2 to 20 different steps, one per line.");
                string[] shown = [.. lines.Order(StringComparer.Ordinal)];
                // Never presented already solved.
                if (shown.SequenceEqual(lines)) shown = [.. shown[1..], shown[0]];
                return (data with { Choices = shown, Correct = [.. lines.Select(l => Array.IndexOf(shown, l))] }, null);

            case LearnerContract.PinModule:
                var alt = Setting("alt");
                if (string.IsNullOrEmpty(alt)) return No("Add a line “alt:” that says what the picture shows.");
                var places = new List<Hotspot>();
                var right = new List<int>();
                foreach (var line in lines)
                {
                    if (Place().Match(line) is not { Success: true } place) return No($"“{line}” is not name @ across, down.");
                    var (x, y) = (double.Parse(place.Groups[3].Value, CultureInfo.InvariantCulture),
                        double.Parse(place.Groups[4].Value, CultureInfo.InvariantCulture));
                    if (x > 100 || y > 100) return No("A place is from 0 to 100 across and down.");
                    if (place.Groups[1].Value == "*") right.Add(places.Count);
                    places.Add(new(place.Groups[2].Value.Trim(), "", x, y));
                }
                if (places.Count is < 2 or > Most) return No("Give from 2 to 20 places.");
                if (right.Count != 1) return No("Put * before the one right place.");
                return (data with { Alt = alt, Places = [.. places], Correct = [.. right] }, null);

            case LearnerContract.SurveyModule:
                var scale = Setting("scale")?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                    ?? Agreement;
                if (scale.Length is < 2 or > 10) return No("A scale has from 2 to 10 answers.");
                if (lines.Count is 0 or > Most) return No("Give from one to 20 statements.");
                return (data with { Choices = [.. lines], Options = scale }, null);

            default: return No("This type of question is not known.");
        }
    }

    [GeneratedRegex(@"\A\s*(-?\d+(?:[.,]\d+)?)\s*(?:(?:±|\+-|\+/-)\s*(\d+(?:[.,]\d+)?))?\s*\z")]
    private static partial Regex Number();

    [GeneratedRegex(@"\{\{(.*?)\}\}")]
    private static partial Regex Gap();

    [GeneratedRegex(@"\A(\*?)\s*(.+?)\s*@\s*(\d+(?:\.\d+)?)\s*,\s*(\d+(?:\.\d+)?)\z")]
    private static partial Regex Place();
}
