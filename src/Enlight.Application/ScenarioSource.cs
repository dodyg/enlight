using Enlight.Contracts;

namespace Enlight.Application;

/// <summary>
/// A branching scenario as it is written: “# name” starts a step, then its text, then “-&gt; what they do =&gt; name”
/// lines. The first step is where it starts, and a step with no choices is an ending.
/// </summary>
public static class ScenarioSources
{
    public const string Format = "# name starts a step. Then its text, and a line “-> what they do => step name” for each choice. "
        + "A step with no choices is an ending.";

    public static readonly ExerciseSource Example = new("A forklift is coming down the aisle.",
        "# aisle\nYou are about to cross.\n-> Wait at the line => safe\n-> Cross quickly => close\n\n# safe\nThe forklift passes. You cross safely.\n\n# close\nThe driver brakes hard. That was close.\n-> Think again => aisle");

    public static (ScenarioData? Data, string? Problem) Read(ExerciseSource source)
    {
        var steps = new List<(string Name, List<string> Text, List<(string Label, string To)> Choices)>();
        foreach (var raw in source.Source.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith('#')) steps.Add((line[1..].Trim(), [], []));
            else if (steps.Count == 0) { if (line.Length > 0) return (null, "Start the first step with # and a name."); }
            else if (line.StartsWith("->", StringComparison.Ordinal))
            {
                var parts = line[2..].Split("=>", 2, StringSplitOptions.TrimEntries);
                if (parts.Length != 2 || parts[0].Length == 0 || parts[1].Length == 0)
                    return (null, $"“{line}” is not -> what they do => step name.");
                steps[^1].Choices.Add((parts[0], parts[1]));
            }
            else steps[^1].Text.Add(line);
        }
        if (steps.Count is < 2 or > 50) return (null, "Write from 2 to 50 steps.");
        if (steps.Any(s => s.Name.Length == 0)) return (null, "Name every step.");
        var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < steps.Count; i++)
            if (!index.TryAdd(steps[i].Name, i)) return (null, $"Two steps are called “{steps[i].Name}”.");
        foreach (var step in steps)
        {
            if (step.Choices.Count > 8) return (null, $"“{step.Name}” has more than 8 choices.");
            if (step.Choices.FirstOrDefault(c => !index.ContainsKey(c.To)) is { To: { } missing })
                return (null, $"“{step.Name}” leads to “{missing}”, which is no step.");
        }

        var reached = new HashSet<int> { 0 };
        var next = new Stack<int>([0]);
        while (next.TryPop(out var at))
            foreach (var choice in steps[at].Choices)
                if (reached.Add(index[choice.To])) next.Push(index[choice.To]);
        if (reached.Count < steps.Count)
            return (null, $"Nothing leads to “{steps.Where((_, i) => !reached.Contains(i)).First().Name}”.");

        // Every step must be able to reach an ending.
        var ends = Enumerable.Range(0, steps.Count).Where(i => steps[i].Choices.Count == 0).ToHashSet();
        for (var before = -1; before < ends.Count;)
        {
            before = ends.Count;
            for (var i = 0; i < steps.Count; i++)
                if (steps[i].Choices.Any(c => ends.Contains(index[c.To]))) ends.Add(i);
        }
        if (ends.Count < steps.Count)
            return (null, $"From “{steps.Where((_, i) => !ends.Contains(i)).First().Name}” no ending can be reached.");

        return (new(source.Question.Trim(), [.. steps.Select(s => new ScenarioStep(s.Name,
            string.Join("\n", s.Text).Trim(), [.. s.Choices.Select(c => new ScenarioChoice(c.Label, index[c.To]))]))]), null);
    }

    /// <summary>Each step and where its choices lead, to read the shape at a glance.</summary>
    public static string[] Paths(ExerciseSource source)
    {
        var (data, problem) = Read(source);
        return data is null ? [problem!] : [.. data.Steps.Select(s => s.Choices.Length == 0 ? $"{s.Name}: ending"
            : $"{s.Name} → {string.Join(", ", s.Choices.Select(c => data.Steps[c.To].Name))}")];
    }
}
