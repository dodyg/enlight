using Enlight.Application;
using Enlight.Assets;
using Enlight.Contracts;
using Enlight.Storage;

// Interrupt a quiz move, a scheduled title autosave, or (by default) an asset import.
if (args.Length is not (2 or 3) || args.Length == 3 && args[2] is not ("move" or "autosave")) return 2;
var folder = args[0];
var stage = args[1];
using var project = Project.Open(folder);
project.Reached = point =>
{
    if (point != stage) return;
    Console.WriteLine(point);
    Console.Out.Flush();
    Thread.Sleep(TimeSpan.FromSeconds(30));
};
if (args is [_, _, "autosave"])
{
    var course = project.Session.Snapshot();
    var page = course.Nodes.First(node => node.Kind == NodeKind.Page);
    var timer = new Deadline();
    using var saves = new SaveCoordinator(project, timer);
    saves.Edited(new(course.Header.Id, course.Header.Revision, [new EditNode(page with { Title = "Recovered lesson" })]));
    timer.Fire();
}
else if (args.Length == 3)
{
    var course = project.Session.Snapshot();
    var quiz = course.Nodes.Last(node => node.Kind == NodeKind.Component);
    project.Session.Execute(new(course.Header.Id, course.Header.Revision, [new MoveNode(quiz.Id, quiz.ParentId, 0)]));
}
else Library.Import(project, Path.Combine(folder, "fixture.txt"));
return 1;

// Fire the real autosave callback deterministically. The parent kills this process at the storage boundary.
sealed class Deadline : ITimers, IDisposable
{
    public Action Fire { get; private set; } = null!;
    public IDisposable After(TimeSpan due, Action callback)
    {
        Fire = callback;
        return this;
    }
    public void Dispose() { }
}
