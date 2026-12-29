using System.Text.Json;
using Enlight.Contracts;
using Enlight.Core;

namespace Enlight.Application;

public interface IProjectStore
{
    void Commit(ReadOnlyMemory<byte> journalEntry, CourseContent next);
}

// The owning application dispatcher serializes access. Never expose mutable session arrays.
public sealed class ProjectSession
{
    private CourseContent current;
    private readonly IProjectStore store;
    private readonly Stack<CourseContent> history = new();

    public ProjectSession(CourseContent initial, IProjectStore store)
    {
        current = Copy(initial);
        this.store = store;
    }

    public CourseContent Snapshot() => Copy(current);

    public Rejection Execute(EditBatch batch) =>
        Apply(JsonSerializer.SerializeToUtf8Bytes(batch, EditJson.Default.EditBatch), false);

    // An empty operation list is reserved for an undo journal entry.
    public Rejection Undo(long revision) =>
        Apply(JsonSerializer.SerializeToUtf8Bytes(new EditBatch(current.Header.Id, revision, []),
            EditJson.Default.EditBatch), true);

    public static ProjectSession Replay(CourseContent initial, IEnumerable<byte[]> journal, IProjectStore store)
    {
        var session = new ProjectSession(initial, store);
        foreach (var bytes in journal)
            if (session.Apply(bytes, true, replay: true) != Rejection.None)
                throw new InvalidDataException("Invalid edit or revision gap in course journal.");
        return session;
    }

    private Rejection Apply(byte[] entry, bool allowUndo, bool replay = false)
    {
        var batch = JsonSerializer.Deserialize(entry, EditJson.Default.EditBatch);
        if (batch?.Changes is null) return Rejection.InvalidEdit;
        var undo = batch.Changes.Length == 0;
        if (undo && !allowUndo) return Rejection.InvalidEdit;
        if (batch.ProjectId != current.Header.Id) return Rejection.WrongProject;
        if (undo && history.Count == 0) return Rejection.EmptyHistory;

        var result = undo
            ? Engine.Undo(current, history.Peek(), batch.ExpectedRevision)
            : Engine.Decide(current, batch);
        if (result.Rejection != Rejection.None) return result.Rejection;

        if (!replay) store.Commit(entry, Copy(result.State));
        if (undo) history.Pop();
        else history.Push(current);
        current = result.State;
        return Rejection.None;
    }

    private static CourseContent Copy(CourseContent source)
    {
        var type = ProjectJson.Default.CourseContent;
        return JsonSerializer.Deserialize(JsonSerializer.SerializeToUtf8Bytes(source, type), type)!;
    }
}
