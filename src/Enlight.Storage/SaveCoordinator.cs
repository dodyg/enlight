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

    // C03 supports the course-only baseline. Refuse to create a broken copy of a media project.
    public Project SaveAs(string destination)
    {
        var current = project.Session.Snapshot();
        if (current.Assets.Length > 0) throw new NotSupportedException("Media copy requires the asset transfer service.");
        if (draft != null)
        {
            var result = Core.Engine.Decide(current, draft);
            if (result.Rejection != Rejection.None) throw new InvalidDataException($"Edit rejected: {result.Rejection}");
            current = result.State;
        }
        var id = Guid.NewGuid();
        var copy = current with
        {
            Header = current.Header with { Id = id, Revision = 0 },
            Nodes = current.Nodes.Select(node => node.ParentId == current.Header.Id
                ? node with { ParentId = id } : node).ToArray()
        };
        return Project.Create(destination, copy);
    }

    private void DisposeTimer()
    {
        deadline?.Dispose();
        deadline = null;
    }

    public void Dispose() => DisposeTimer();
}
