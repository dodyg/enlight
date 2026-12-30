using System.Runtime.InteropServices;
using System.Text.Json;
using Enlight.Contracts;
using Enlight.Core;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (OperatingSystem.IsWindows() && args is ["probe-transfer", var archive, var destination, var expected])
            return Workspace.VerifyTransfer(archive, destination, expected);
        if (OperatingSystem.IsWindows() && args is ["probe-deployment", var directory, "timeout" or "missing"])
        {
            if (Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any())
            {
                Console.Error.WriteLine("Use a new or empty probe directory.");
                return 2;
            }
            return Workspace.Run(true, Path.GetFullPath(directory), args[2] == "missing");
        }
        if (OperatingSystem.IsWindows() && args is [] or ["preview"] or ["probe-preview"])
            return Workspace.Run(args is ["probe-preview"]);
        if (OperatingSystem.IsWindows() && args is ["probe-worker"])
            return WorkerProbe.Run();
        if (args is not ["probe"])
        {
            Console.WriteLine("Enlight development shell. Run Enlight probe to verify course editing.");
            return args.Length == 0 ? 0 : 2;
        }

        var initial = new Course(Guid.Parse("624fd93c-a5d5-4ccb-9058-831b14cce3df"), 0, "Untitled");
        var type = CourseJson.Default.RenameCourse;
        var command = new RenameCourse(0, "Warehouse induction");
        var restored = JsonSerializer.Deserialize(JsonSerializer.Serialize(command, type), type)!;
        var updated = Engine.Rename(initial, restored);
        if (restored != command || updated != new Course(initial.Id, 1, command.Title)
            || Engine.Rename(updated, restored) != updated)
            return 1;

        Console.WriteLine($"{RuntimeInformation.ProcessArchitecture} {JsonSerializer.Serialize(updated, CourseJson.Default.Course)}");
        return 0;
    }
}
