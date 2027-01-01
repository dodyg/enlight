using Goo;

namespace Enlight.Tests.Y01;

[NotInParallel]
public sealed class ProfileTests : HeadlessEditor
{
    [Test]
    public void A_profile_is_previewed_cancelled_applied_and_grants_nothing()
    {
        Open(height: 4000);
        var modules = launcher!.Modules;
        var pins = Desk.Pins.ToArray();
        modules.Device.SetNewCourseDefault(DesktopModules.Carousel, false);
        launcher.Profiles.Save(modules.Profile("Lean"));
        modules.Device.ResetNewCourseDefaults();

        // What someone else passed on names a module this device does not have.
        var passed = launcher.Profiles.List().Single().Profile;
        passed = passed with { Modules = [.. passed.Modules, new("org.example.sim", "Simulator", "2.0.0", true)] };
        launcher.Profiles.Save(passed);
        var before = modules.Device.Rules;

        Click(AccessibilityRole.Button, "Modules");
        Click(AccessibilityRole.Button, "Apply profile Lean");
        Click(AccessibilityRole.Button, "Cancel");
        Must(modules.Device.Rules.OffForNewCourses.Length == 0 && Desk.Pins.SequenceEqual(pins), "Cancelling changes nothing.");

        var change = modules.Preview(passed);
        Must(change.Describe().Contains("Simulator 2.0.0") && change.Off.Single().Id == DesktopModules.Carousel, "Said first.");
        Click(AccessibilityRole.Button, "Apply profile Lean");
        Click(AccessibilityRole.Button, "Confirm");
        var after = modules.Device.Rules;
        Must(after.OffForNewCourses.SequenceEqual([DesktopModules.Carousel]), "Applied.");
        Must(after.Grants.SequenceEqual(before.Grants) && after.Trusted.SequenceEqual(before.Trusted)
            && after.Denied.SequenceEqual(before.Denied) && Desk.Pins.SequenceEqual(pins), "Nothing is granted and no course changes.");

        var file = Path.Combine(root, "shared.json");
        File.WriteAllText(file, "{\"schemaVersion\":1,\"name\":\"x\",\"modules\":[],\"grants\":[]}");
        try { ProfileStore.Read(file); Must(false, "Extra settings are refused."); }
        catch (InvalidDataException) { }
    }
}
