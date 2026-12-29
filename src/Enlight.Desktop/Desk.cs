using System.Text.Json;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Storage;
using Microsoft.Data.Sqlite;

/// <summary>
/// One open course, writable or read-only. Every window control acts through here, so tests can drive
/// the same actions without a window. All calls come from the window's thread.
/// </summary>
internal sealed class Desk : IDisposable
{
    private readonly Project? project;
    private readonly SaveCoordinator? saves;
    private readonly ReadOnlyCourse? view;
    private CourseContent course = null!;

    private Desk(Project project, ITimers timers)
    {
        this.project = project;
        saves = new SaveCoordinator(project, new Refreshing(timers, Refresh));
        Refresh();
        if (project.HasRecovery) Recovered = project.Updated;
    }

    private Desk(ReadOnlyCourse view, string reason)
    {
        this.view = view;
        Reason = reason;
        Refresh();
    }

    public static Desk Open(string folder, ITimers timers)
    {
        var project = Project.Open(folder);
        try { return new(project, timers) { Folder = Path.GetFullPath(folder) }; }
        catch { project.Dispose(); throw; }
    }

    public static Desk OpenReadOnly(string folder, string reason) =>
        new(Project.ReadOnly(folder), reason) { Folder = Path.GetFullPath(folder) };

    public string Folder { get; private init; } = "";
    public string Name => Path.GetFileNameWithoutExtension(Path.TrimEndingDirectorySeparator(Folder));
    public bool ReadOnly => project is null;
    public string Reason { get; } = "";

    /// <summary>The modules that the course locks.</summary>
    public ModulePin[] Pins => view?.Pins ?? project!.Pins;

    /// <summary>Replaces the lock in one transaction. It is not an edit of the course, so undo leaves it.</summary>
    public void SetPins(IEnumerable<ModulePin> pins)
    {
        if (ReadOnly) throw new InvalidOperationException("Save a copy before changing modules.");
        project!.SetPins(pins);
    }

    /// <summary>When the changes since the last Save were written. Null once the author has chosen.</summary>
    public DateTimeOffset? Recovered { get; private set; }

    public CourseContent Course => course;
    public CourseNode[] Pages { get; private set; } = [];

    public Exception? Failure => saves?.Failure ?? failure;
    private Exception? failure;

    public string Status =>
        ReadOnly ? "Read-only. Save a copy to edit."
        : Failure is { } error ? $"Not saved: {error.Message} Retry Save or use Save As."
        : saves!.Dirty ? "Editing…"
        : project!.HasRecovery ? "Autosaved. Save to keep this version."
        : "Saved";

    public static bool UsableTitle(string title) =>
        !string.IsNullOrWhiteSpace(title) && !title.Any(char.IsControl);

    /// <summary>Holds what is in the title field, so that it is written within the recovery deadline.</summary>
    public void TypeTitle(Guid page, string typed)
    {
        if (ReadOnly) return;
        var node = course.Nodes.Single(n => n.Id == page);
        var title = typed.Trim();
        if (!UsableTitle(title) || title == node.Title) saves!.Discard();
        else saves!.Edited(new(course.Header.Id, course.Header.Revision, [new EditNode(node with { Title = title })]));
    }

    /// <summary>Writes the pending edit. False keeps it pending.</summary>
    public bool Flush()
    {
        if (ReadOnly) return true;
        var done = saves!.Flush();
        Refresh();
        return done;
    }

    public bool Save()
    {
        if (ReadOnly) return false;
        var done = saves!.Flush(manual: true);
        Refresh();
        if (done) (Recovered, failure) = (null, null);
        return done;
    }

    public void KeepRecovered() => Recovered = null;

    public bool ReturnToLastSave()
    {
        if (ReadOnly || !Flush()) return false;
        try
        {
            var result = project!.RevertToManualSave();
            if (result != Rejection.None) throw new InvalidDataException($"Edit rejected: {result}");
            project.Save();
        }
        catch (Exception error) when (error is IOException or SqliteException or UnauthorizedAccessException
                                          or InvalidDataException)
        {
            failure = error;
            return false;
        }
        finally { Refresh(); }
        (Recovered, failure) = (null, null);
        return true;
    }

    /// <summary>A new course folder with a fresh identity, holding the current text even if it could not be saved here.</summary>
    public void SaveAs(string destination)
    {
        if (view is not null) Project.SaveCopy(view, destination);
        else saves!.SaveAs(destination).Dispose();
    }

    public void Export(string archive)
    {
        if (ReadOnly) throw new InvalidOperationException("Save a copy before exporting.");
        if (!Flush()) throw new IOException("The last edit could not be saved, so nothing was exported.");
        project!.Archive(archive);
    }

    /// <summary>The text shown for a page, from its first text activity.</summary>
    public LessonText Lesson(Guid page)
    {
        var parents = new HashSet<Guid> { page };
        // Nodes are not stored parent first, so walk down one level at a time: article, block, component.
        for (int level = 0; level < 2; level++)
            parents = course.Nodes.Where(n => parents.Contains(n.ParentId)).Select(n => n.Id).ToHashSet();
        var text = course.Nodes.Where(n => parents.Contains(n.ParentId) && n.Activity?.ModuleId == Templates.TextModule)
            .FirstOrDefault()?.Activity;
        if (text is null) return new("", "", "");
        try
        {
            var lesson = JsonSerializer.Deserialize(text.Payload, LessonJson.Default.LessonText);
            return new(lesson?.Text ?? "", lesson?.Summary ?? "", lesson?.Detail ?? "");
        }
        catch (JsonException) { return new("This text cannot be previewed.", "", ""); }
    }

    private void Refresh()
    {
        course = view?.Committed ?? project!.Session.Snapshot();
        IEnumerable<CourseNode> Under(Guid parent) => course.Nodes.Where(n => n.ParentId == parent)
            .SelectMany(n => n.Kind == NodeKind.Group ? Under(n.Id) : [n]);
        Pages = Under(course.Header.Id).Where(n => n.Kind == NodeKind.Page).ToArray();
    }

    public void Dispose()
    {
        saves?.Dispose();
        project?.Dispose();
    }

    private sealed class Refreshing(ITimers timers, Action after) : ITimers
    {
        public IDisposable After(TimeSpan due, Action callback) => timers.After(due, () => { callback(); after(); });
    }
}
