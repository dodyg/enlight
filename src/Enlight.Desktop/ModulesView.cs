using Enlight.Plugin.Hosting;
using Goo;
using Goo.Widgets;

// The module manager page. It only shows ModuleDesk and passes presses to it.
internal sealed partial class Workspace
{
    private bool managing;
    private string moduleQuery = "";
    private string publisherName = "";
    private (string Text, Action Confirm)? asked;

    private void ShowModules(bool open)
    {
        managing = open;
        asked = null;
        launcher.Say("");
        ShowPreview(!open && shown is not null ? 1 : 0);
        Rebuild();
    }

    private void Do(Action action) => Run(() =>
    {
        action();
        return Task.CompletedTask;
    });

    // Says what a change does and waits for the author. Leaving it cancels it.
    private void Propose(string verb, ModuleChange change)
    {
        if (change.Blocked is { } why)
        {
            launcher.Say($"Not possible: {why}");
            return;
        }

        var pages = change.Affected.Length;
        var targets = change.LostTargets.Length > 0 ? $" Lost targets: {string.Join(", ", change.LostTargets)}." : "";
        asked = ($"{verb} {string.Join(", ", change.Modules)}? Activities affected: {pages}.{targets}" +
            " Their content is kept.", () =>
            {
                if (!launcher.Modules.Apply(shown!, change))
                    launcher.Say("The course changed meanwhile. Choose again.");
            });
        Rebuild();
    }

    private void AskUninstall(PluginPackage package)
    {
        var used = ModuleDesk.UsedBy(package, launcher.Recent.Projects.Select(p => p.Folder));
        var courses = used.Length == 0 ? "No recent course locks it."
            : $"Recent courses that lock it: {string.Join(", ", used.Select(Path.GetFileNameWithoutExtension))}.";
        asked = ($"Uninstall {package.Manifest.Name} {package.Manifest.Version} from this device? {courses}",
            () => launcher.Modules.Store.Uninstall(package));
        Rebuild();
    }

    private Blob ModulesPage()
    {
        var rows = new List<Blob>
        {
            new Text("Modules") { FontSize = 25 },
            new ActionButton("Back (Esc)", () => ShowModules(false), ButtonVariant.Outline),
        };
        if (launcher.Message.Length > 0) rows.Add(new Banner(launcher.Message, Tone.Info));
        if (asked is { } pending)
        {
            rows.Add(new Banner(pending.Text, Tone.Warning));
            rows.Add(Buttons("asked",
                new ActionButton("Confirm", () => { asked = null; Do(pending.Confirm); }, ButtonVariant.Primary),
                new ActionButton("Cancel", () => { asked = null; Rebuild(); }, ButtonVariant.Outline)));
        }

        try
        {
            Fill(rows, launcher.Modules);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            rows.Add(new Banner(error.Message, Tone.Warning));
        }

        return new Column(new Column([.. rows]) { Gap = 12, Padding = 24, Width = 640, FlexShrink = 0 })
        {
            FlexGrow = 1, OverflowY = Overflow.Scroll, AlignItems = AlignItems.Center,
            OnKeyDown = key =>
            {
                if (key.IsComposing || key.Key != Goo.Key.Escape) return false;
                ShowModules(false);
                return true;
            },
        };
    }

    private void Fill(List<Blob> rows, ModuleDesk modules)
    {
        var desk = shown;
        if (desk is not null && desk.Pins.Any(p => p.Enabled))
        {
            var trusted = modules.IsTrusted(desk);
            rows.Add(new Text(trusted
                ? "This course is trusted here: its modules may run."
                : "This course is not trusted here, so none of its modules run.") { FontSize = 13 });
            rows.Add(Buttons("trust", new ActionButton(trusted ? "Restrict this course" : "Trust this course",
                () => Do(() => modules.Trust(desk, !trusted)), ButtonVariant.Outline)));
        }

        rows.Add(Buttons("install",
            new ActionButton("Install a package", () => Run(launcher.InstallModuleAsync), ButtonVariant.Primary)));
        rows.Add(new TextField(publisherName, text => publisherName = text, "Publisher name")
            { Label = "Publisher to accept", AccessibilityName = "Publisher to accept", MaxLength = 80 });
        rows.Add(Buttons("key", new ActionButton("Add that publisher's key",
            () => Run(() => launcher.AddPublisherAsync(publisherName)), ButtonVariant.Outline)));
        if (!modules.ReleaseBuild)
        {
            var developing = modules.Device.Rules.DeveloperMode;
            rows.Add(Buttons("developer", new ActionButton(
                developing ? "Developer mode is on: stop taking unsigned packages" : "Take unsigned packages (developer mode)",
                () => Do(() => modules.Device.SetDeveloperMode(!developing)), ButtonVariant.Outline)));
        }

        rows.Add(new TextField(moduleQuery, text => { moduleQuery = text; Rebuild(); }, "Search")
            { Label = "Search modules", AccessibilityName = "Search modules" });
        var found = modules.Rows(desk, moduleQuery);
        if (found.Length == 0) rows.Add(new Text("No module is installed or matches."));
        foreach (var module in found) Describe(rows, modules, module);
    }

    private void Describe(List<Blob> rows, ModuleDesk modules, ModuleRow module)
    {
        var desk = shown;
        rows.Add(new Text(module.Name) { FontSize = 17 });
        rows.Add(new Text($"{module.Id} · {module.Publisher} · {module.State}") { FontSize = 13 });
        var facts = new List<string>
        {
            module.Installed.Length == 0 && module.Versions.Length > 0 ? "Built in"
                : module.Versions.Length == 0 ? "Not installed on this device"
                : $"Installed: {string.Join(", ", module.Installed.Select(p => p.Manifest.Version + (p.Signed ? "" : " (unsigned)")))}",
            $"Asks for: {(module.Permissions.Length == 0 ? "nothing" : string.Join(", ", module.Permissions))}",
        };
        if (module.Needs.Length > 0) facts.Add($"Needs: {string.Join(", ", module.Needs)}");
        if (module.Dependents.Length > 0) facts.Add($"Needed by: {string.Join(", ", module.Dependents)}");
        if (desk is not null) facts.Add($"Activities in this course: {module.Activities}");
        rows.Add(new Text(string.Join(". ", facts) + ".") { FontSize = 12 });

        ActionButton Press(string label, Action press) => new(label, press, ButtonVariant.Outline)
            { AccessibilityName = $"{label}, {module.Name}" };
        var course = new List<Blob>();
        if (desk is { ReadOnly: false })
        {
            foreach (var version in module.Versions.Where(v => module.Pin is not { Enabled: true } || module.Pin.Version != v))
                course.Add(Press($"Use {version}", () => Do(() => Propose("Turn on", modules.Use(desk, module.Id, version)))));
            if (module.Pin is { Enabled: true })
                course.Add(Press("Turn off", () => Do(() => Propose("Turn off", modules.Disable(desk, module.Id)))));
        }

        if (course.Count > 0) rows.Add(Buttons(module.Id + " course", [.. course]));
        var device = new List<Blob>
        {
            Press(module.Denied ? "Allow on this device" : "Block on this device", () => Do(() =>
            {
                if (module.Denied) modules.Device.Allow(module.Id);
                else modules.Device.Deny(module.Id);
            })),
        };
        if (desk is not null && module.Installed.FirstOrDefault(p =>
                module.Pin is null || p.Manifest.Version == module.Pin.Version) is { } package)
        {
            var project = desk.Course.Header.Id;
            foreach (var permission in module.Permissions)
            {
                var missing = module.Unapproved.Contains(permission);
                device.Add(Press($"{(missing ? "Approve" : "Revoke")} {permission}", () => Do(() =>
                {
                    if (missing) modules.Device.Approve(project, package.Digest, permission);
                    else modules.Device.Revoke(project, package.Digest, permission);
                })));
            }
        }

        foreach (var installed in module.Installed)
            device.Add(Press($"Uninstall {installed.Manifest.Version}", () => Do(() => AskUninstall(installed))));
        rows.Add(Buttons(module.Id + " device", [.. device]));
    }

    private static Row Buttons(string key, params Blob[] buttons) =>
        new(buttons) { Key = key, Gap = 8, FlexShrink = 0, FlexWrap = FlexWrap.Wrap };
}
