using Enlight.Core;

namespace Enlight.Proofs;

[AttributeUsage(AttributeTargets.Method)]
sealed class ProveAttribute : Attribute;

[AttributeUsage(AttributeTargets.Method)]
sealed class ProveFailsAttribute : Attribute;

internal static class RevisionSpecs
{
    [Prove]
    static bool AcceptedRevisionAdvances(long current) =>
        !Engine.CanAdvance(current, current) || current + 1 > current;

    // Negative control for the proof runner. Signed addition wraps at Int64.MaxValue.
    [ProveFails]
    static bool UnguardedRevisionAdvances(long current) => current + 1 > current;
}
