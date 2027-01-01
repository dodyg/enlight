using Enlight.Application;
using Enlight.Contracts;
using Microsoft.Data.Sqlite;

namespace Enlight.Storage;

// Owns a pending editor batch. Repeated typing changes the draft without extending the deadline.
public sealed class SaveCoordinator(Project project, ITimers timers) : IDisposable
{
    private EditBatch? draft;
    private IDisposable? deadline;
    public Exception? Failure { get; private set; }
    public bool Dirty => draft != null;

    public void Edited(EditBatch latest)
    {
        draft = latest;
        deadline ??= timers.After(TimeSpan.FromSeconds(15), () => Flush());
    }

    // The author returned to the committed text, or the field no longer holds a usable value.
    public void Discard()
    {
        DisposeTimer();
        draft = null;
        Failure = null;
    }

    public bool Flush(bool manual = false)
    {
        DisposeTimer();
        try
        {
            if (draft != null)
            {
                var result = project.Session.Execute(draft);
                if (result != Rejection.None) throw new InvalidDataException($"Edit rejected: {result}");
                draft = null;
            }
            if (manual) project.Save();
            Failure = null;
            return true;
        }
        catch (Exception e) when (e is IOException or SqliteException or UnauthorizedAccessException or InvalidDataException)
        {
            Failure = e;
            return false;
        }
    }

    public Project SaveAs(string destination)
    {
        var current = project.Session.Snapshot();
        if (draft != null)
        {
            var result = Core.Engine.Decide(current, draft);
            if (result.Rejection != Rejection.None) throw new InvalidDataException($"Edit rejected: {result.Rejection}");
            current = result.State;
        }
        return project.Fork(destination, Project.FreshIdentity(current));
    }

    private void DisposeTimer()
    {
        deadline?.Dispose();
        deadline = null;
    }

    public void Dispose() => DisposeTimer();
}
