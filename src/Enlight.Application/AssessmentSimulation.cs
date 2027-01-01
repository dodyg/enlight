using Enlight.Contracts;

namespace Enlight.Application;

/// <param name="Percent">The score of this case, as the player works it out.</param>
public sealed record SimulatedScore(string Case, double Percent, bool Passes);

/// <summary>Boundary scores of an assessment, to read before publishing (ASMT01). No learner is involved.</summary>
public static class AssessmentSimulation
{
    public static SimulatedScore[] Run(CourseContent course)
    {
        if (course.Assessment is not { } assessment) return [];
        var names = course.Nodes.ToDictionary(n => n.Id, n => n.Title);
        var points = assessment.Questions.ToDictionary(id => id,
            id => assessment.Rules?.Weights.FirstOrDefault(w => w.Question == id)?.Points ?? 1);
        var banks = assessment.Draws ?? [];
        var banked = banks.SelectMany(d => d.Questions).ToHashSet();

        // What one attempt is asked: each bank's draw from the most or the least valuable of its questions.
        Guid[] Attempt(bool largest) =>
        [
            .. assessment.Questions.Where(q => !banked.Contains(q)),
            .. banks.SelectMany(d => (largest ? d.Questions.OrderByDescending(q => points[q]) : d.Questions.OrderBy(q => points[q]))
                .Take(d.Count)),
        ];

        var found = new List<SimulatedScore>();
        void Add(string what, Guid[] asked, Func<Guid, bool> right)
        {
            var possible = asked.Sum(q => points[q]);
            if (possible == 0) return;
            var percent = asked.Where(right).Sum(q => points[q]) * 100.0 / possible;
            found.Add(new(what, percent, percent >= assessment.PassPercent));
        }

        var most = Attempt(largest: true);
        Add("Everything right", most, _ => true);
        Add("Nothing right, or time runs out before an answer", most, _ => false);
        foreach (var missed in most) Add($"Only “{names.GetValueOrDefault(missed)}” wrong", most, q => q != missed);
        // The most that can be missed and still pass, the costliest first and the cheapest first.
        foreach (var (label, order) in new[]
        {
            ("Missing the costliest questions that still passes", most.OrderByDescending(q => points[q]).ToArray()),
            ("Missing the cheapest questions that still passes", most.OrderBy(q => points[q]).ToArray()),
        })
        {
            var total = most.Sum(q => points[q]);
            var lost = new HashSet<Guid>();
            foreach (var question in order)
                if ((total - lost.Sum(q => points[q]) - points[question]) * 100.0 / total >= assessment.PassPercent)
                    lost.Add(question);
            Add($"{label} ({lost.Count} wrong)", most, q => !lost.Contains(q));
        }
        if (banks.Length > 0) Add("The least valuable draw, everything right except one unbanked", Attempt(false),
            q => banked.Contains(q) || q != assessment.Questions.FirstOrDefault(x => !banked.Contains(x)));
        return [.. found];
    }
}
