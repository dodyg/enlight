using Goo;
using Goo.Widgets;

// The version history page of its module.
internal sealed partial class Workspace
{
    private bool dating;
    private string versionName = "";
    private Guid compared;

    private void ShowVersions(bool open)
    {
        if (open && (!Tools.Active(DesktopModules.History) || !Apply())) return;
        dating = open;
        (versionName, compared, asked) = ("", default, null);
        launcher.Say("");
        ShowPreview(!open && shown is not null ? 1 : 0);
        Reload();
        Render();
        Rebuild();
        if (!open) FocusSelected();
    }

    // False when the module is on and the version could not be written.
    private bool KeepVersion(string name)
    {
        if (shown is not { } desk || !Tools.Active(DesktopModules.History)) return true;
        try
        {
            CourseVersions.Save(desk, name, DateTimeOffset.Now);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            launcher.Say($"The version was not saved: {error.Message}");
            return false;
        }
    }

    private void Restore(CourseVersion version)
    {
        // What is there now can be returned to, also after the undo history has moved on.
        if (shown is not { } desk || !KeepVersion($"Before restoring “{version.Name}”")) { Rebuild(); return; }
        var result = desk.Restore(version);
        launcher.Say(result.Problem ?? $"Restored “{version.Name}”.");
        compared = default;
        Reload();
        Render();
        Rebuild();
    }

    private Blob VersionsPage(Desk desk)
    {
        var column = new List<Blob>();
        if (launcher.Message.Length > 0) column.Add(new Banner(launcher.Message, Tone.Info));
        if (asked is { } pending)
            column.Add(Buttons("confirm", new Text(pending.Text),
                new ActionButton("Yes, restore", () => { asked = null; pending.Confirm(); }, ButtonVariant.Primary),
                new ActionButton("Keep as it is", () => { asked = null; Rebuild(); }, ButtonVariant.Outline)));
        if (!desk.ReadOnly)
        {
            column.Add(new TextField(versionName, text => versionName = text, "Such as Approved by safety")
                { Label = "Version name", AccessibilityName = "Version name" });
            column.Add(Buttons("save-version", new ActionButton("Save version", () =>
            {
                var name = versionName.Trim().Length > 0 ? versionName.Trim() : "Unnamed version";
                if (KeepVersion(name)) { versionName = ""; launcher.Say($"Saved “{name}”."); }
                Rebuild();
            }, ButtonVariant.Primary)));
        }
        var versions = CourseVersions.List(desk);
        column.Add(Heading(versions.Length == 0 ? "No versions yet" : $"{versions.Length} version(s)", 15));
        foreach (var (version, i) in versions.Select((v, i) => (v, i + 1)))
        {
            var about = new List<Blob>
            {
                Heading(version.Name, 14), Hint($"{version.Saved.ToLocalTime():g}"),
                Buttons($"version-{i}",
                    new ActionButton("Compare", () => { compared = compared == version.Id ? default : version.Id; Rebuild(); },
                        ButtonVariant.Outline) { AccessibilityName = $"Compare version {i}" },
                    new ActionButton("Restore", () => Ask($"Restore “{version.Name}”? A version of the course as it is "
                        + "now is saved first. Published packages are not touched.", () => Restore(version)),
                        ButtonVariant.Outline) { AccessibilityName = $"Restore version {i}", Disabled = desk.ReadOnly },
                    new ActionButton("Delete", () => { CourseVersions.Delete(desk, version); Rebuild(); },
                        ButtonVariant.Ghost) { AccessibilityName = $"Delete version {i}", Disabled = desk.ReadOnly }),
            };
            if (compared == version.Id)
            {
                var changes = CourseVersions.Compare(version, desk);
                about.Add(Hint(changes.Length == 0 ? "The course is as it was." : string.Join("\n", changes.Take(30))
                    + (changes.Length > 30 ? $"\nAnd {changes.Length - 30} more." : "")));
            }
            column.Add(new Column([.. about]) { Key = version.Id.ToString(), Gap = 4, FlexShrink = 0 });
        }
        return Page("Version history", () => ShowVersions(false), column);
    }
}
