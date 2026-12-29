using Enlight.Application;
using Enlight.Reactive;
using Microsoft.Extensions.Time.Testing;

namespace Enlight.Tests.F04;

public class TimerTests
{
    private class Dispatcher : IUiDispatcher
    {
        public Queue<Action> Pending { get; } = new();
        public void Post(Action action) => Pending.Enqueue(action);
    }

    [Test]
    public async Task Cancel_after_post()
    {
        var clock = new FakeTimeProvider();
        var ui = new Dispatcher();
        var called = false;
        var timer = new Timers(clock, ui).After(TimeSpan.FromSeconds(1), () => called = true);
        clock.Advance(TimeSpan.FromSeconds(1));
        var queued = ui.Pending.Dequeue();
        timer.Dispose();
        queued();
        await Assert.That(called).IsFalse();
    }
}
