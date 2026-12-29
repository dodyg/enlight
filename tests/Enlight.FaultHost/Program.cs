using Enlight.Assets;
using Enlight.Storage;

if (args is not [var folder, var stage]) return 2;
using var project = Project.Open(folder);
project.Reached = point =>
{
    if (point != stage) return;
    Console.WriteLine(point);
    Console.Out.Flush();
    Thread.Sleep(TimeSpan.FromSeconds(30));
};
Library.Import(project, Path.Combine(folder, "fixture.txt"));
return 1;
