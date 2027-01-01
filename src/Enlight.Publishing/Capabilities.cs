using Enlight.Contracts;
using Enlight.Plugin.Abstractions;

namespace Enlight.Publishing;

/// <summary>What a target does with one behaviour of the course.</summary>
public enum Handling { NotUsed, Reported, NotReported }

/// <summary>How one target treats the course, to be read beside the other targets (P11).</summary>
public sealed record Comparison(
    Handling Completion, Handling Success, Handling Score, Handling Resume, Handling QuestionReports)
{
    public static Comparison Of(LearnerCourse course, PublisherCapabilities target)
    {
        var graded = course.Assessment is not null;
        Handling As(bool used, bool supported) =>
            !used ? Handling.NotUsed : supported ? Handling.Reported : Handling.NotReported;
        // Reports of each question are something the author asks of a preset, so no course needs them.
        return new(As(true, target.Completion), As(graded, target.Success), As(graded, target.Score),
            As(true, target.Resume), As(graded && target.QuestionReports, true));
    }

    /// <summary>A target that cannot say what the course requires is blocked. A lesser loss is a warning.</summary>
    public IEnumerable<Finding> Findings()
    {
        if (Completion == Handling.NotReported)
            yield return new(FindingSeverity.Error, "no-completion", null,
                "The target cannot report completion.", "Choose another target.");
        if (Success == Handling.NotReported)
            yield return new(FindingSeverity.Error, "no-success", null,
                "The target cannot report passed or failed, which this graded course needs.",
                "Choose another target, or remove the assessment.");
        if (Score == Handling.NotReported)
            yield return new(FindingSeverity.Warning, "no-score", null,
                "The target gets passed or failed, and no score.", "Accept it, or choose another target.");
        if (Resume == Handling.NotReported)
            yield return new(FindingSeverity.Warning, "no-resume", null,
                "A learner who leaves starts again.", "Accept it, or choose another target.");
    }
}
