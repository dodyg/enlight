using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Enlight.Publishing;

internal sealed partial class Desk
{
    /// <summary>The publishers the application offers.</summary>
    public static Edition[] Editions()
    {
        using var tools = new DesktopModules();
        tools.Refresh([], []);
        return tools.Editions;
    }

    /// <summary>
    /// Writes the pending edit and freezes the course as it stands. A course that locks an enabled module is
    /// refused unless the modules are asked, see <c>ModuleDesk.CheckAsync</c>.
    /// </summary>
    public Task<Preparation> FreezeAsync(
        string playerFolder, Func<CourseContent, Task<IReadOnlyList<Finding>>>? moduleChecks = null,
        IReadOnlyList<LearnerModule>? modules = null)
    {
        if (!Flush()) throw new IOException("The last edit could not be saved, so nothing was published.");
        return Snapshot.TakeAsync(new(Course, Theme, Pins, Folder, playerFolder, moduleChecks) { Modules = modules ?? [] });
    }
}
