using Enlight.Assets;
using Enlight.Contracts;
using Enlight.Storage;

// With "move", commits a move of the last component to the front of its block. Otherwise imports an asset.
if (args.Length is not (2 or 3) || args.Length == 3 && args[2] != "move") return 2;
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
if (args.Length == 3)
{
    var course = project.Session.Snapshot();
    var quiz = course.Nodes.Last(node => node.Kind == NodeKind.Component);
    project.Session.Execute(new(course.Header.Id, course.Header.Revision, [new MoveNode(quiz.Id, quiz.ParentId, 0)]));
}
else Library.Import(project, Path.Combine(folder, "fixture.txt"));
return 1;
