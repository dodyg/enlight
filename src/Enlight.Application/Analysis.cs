namespace Enlight.Application;

/// <summary>Runs an action on the UI thread.</summary>
public interface IUiDispatcher
{
    void Post(Action action);
}

/// <summary>
/// Replaceable background work for one owner. Only the result of the newest submitted input is
/// published, on the UI dispatcher. Disposing cancels and publishes nothing further.
/// </summary>
public interface ILatestWork<in TInput> : IDisposable
{
    void Submit(TInput input);
}
/// <summary>One-shot delays whose callbacks run on the UI thread. A disposed one never runs.</summary>
public interface ITimers
{
    IDisposable After(TimeSpan due, Action callback);
}
