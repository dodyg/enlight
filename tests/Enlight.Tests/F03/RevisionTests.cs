using Enlight.Core;
using FsCheck;
using FsCheck.Fluent;

namespace Enlight.Tests.F03;

public class RevisionTests
{
    [Test]
    public void Revision_guard_matches_model() =>
        Prop.ForAll((long current, long expected) =>
            Engine.CanAdvance(current, expected) ==
            (current == expected && current >= 0 && current != long.MaxValue))
            .Check(Config.QuickThrowOnFailure.WithReplay(20261229UL, 1_000_001UL).WithMaxTest(100));
}
