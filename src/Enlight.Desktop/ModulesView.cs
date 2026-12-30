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
        // Trust, blocks and versions may all have changed here.
        if (!open)
        {
            launcher.Modules.ForgetPreviewModules();
            // The inspector's fields come from the module too.
            Reload();
            Render();
        }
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
        var names = change.Modules.Select(id => launcher.Modules.Tools.Registry
            .FirstOrDefault(p => p.Manifest.Id == id)?.Manifest.Name ?? id);
        var impact = pages > 0 ? $" Activities affected: {pages}." : "";
        asked = ($"{verb} {string.Join(", ", names)} for this course?{impact}{targets} Existing content is kept.", () =>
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
        var rows = new List<Blob>();
        if (launcher.Message.Length > 0) rows.Add(new Banner(launcher.Message, Tone.Info));
        if (launcher.Modules.SafeMode)
            rows.Add(new Banner("Safe mode pauses optional modules. Turn it off on the Courses screen before reopening.", Tone.Info));
        if (asked is { } pending)
        {
            rows.Add(new Banner(pending.Text, Tone.Warning));
            rows.Add(Buttons("asked",
                new ActionButton("Confirm", () => { asked = null; Do(pending.Confirm); }, ButtonVariant.Primary),
                new ActionButton("Cancel", () => { asked = null; Rebuild(); }, ButtonVariant.Outline)));
        }

        var installed = new List<Blob>
        {
            Section(Icon.Blocks, "Available modules"),
            Hint(shown is null ? "Device settings apply to every course. Open a course to change its own modules."
                : $"Editing modules for {shown.Name}. Device blocks apply to all courses.")
        };
        var setup = new List<Blob> { Section(Icon.Fetch, "Install a module"),
            Hint("Choose an .enlplugin package. Enable it separately in each course that needs it.") };
        var settings = new List<Blob>();
        try
        {
            settings.Add(NewCourseDefaults(launcher.Modules));
            Fill(installed, setup, launcher.Modules);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            rows.Add(new Banner(error.Message, Tone.Warning));
        }

        settings.Add(Panel(setup));
        rows.Add(Pair(Panel(installed), new Column([.. settings]) { Gap = 20 }));
        return Page("Modules", () => ShowModules(false), rows);
    }

    private Blob NewCourseDefaults(ModuleDesk modules)
    {
        var rules = modules.Device.Rules;
        var items = new List<Blob>
        {
            Section(Icon.Sliders, "New course defaults"),
            Hint("Choose which built-in modules start enabled in blank and starter courses. Changes save immediately and leave existing courses alone.")
        };
        foreach (var plugin in modules.Tools.Registry)
        {
            var id = plugin.Manifest.Id;
            var label = plugin.Manifest.Name + (rules.Denied.Contains(id) ? " (blocked on this device)" : "");
            items.Add(new Checkbox(!rules.OffForNewCourses.Contains(id),
                value => Do(() => modules.Device.SetNewCourseDefault(id, value)), label)
                { Key = $"default-{id}", AccessibilityName = $"{label} for new courses" });
        }
        items.Add(Buttons("reset-defaults", new ActionButton("Restore defaults",
            () => Do(modules.Device.ResetNewCourseDefaults), ButtonVariant.Outline)
            { Disabled = rules.OffForNewCourses.Length == 0 }));
        return Panel(items);
    }

    private void Fill(List<Blob> rows, List<Blob> setup, ModuleDesk modules)
    {
        var desk = shown;
        if (desk is not null && modules.UsesPackages(desk))
        {
            var trusted = modules.IsTrusted(desk);
            rows.Add(new Text(trusted
                ? "This course is trusted here: its installed packages may run."
                : "This course is not trusted here, so its installed packages cannot run.") { FontSize = 13 });
            rows.Add(Buttons("trust", new ActionButton(trusted ? "Restrict this course" : "Trust this course",
                () => Do(() => modules.Trust(desk, !trusted)), ButtonVariant.Outline)));
        }

        setup.Add(Buttons("install",
            new ActionButton("Install a package", () => Run(launcher.InstallModuleAsync), ButtonVariant.Primary)));
        setup.Add(Heading("Trusted publishers"));
        setup.Add(Hint("To trust a publisher, enter the name from the package and choose their public key (.pem)."));
        setup.Add(new TextField(publisherName, text => publisherName = text, "Publisher name")
            { Label = "Publisher name", AccessibilityName = "Publisher to accept", MaxLength = 80 });
        setup.Add(Buttons("key", new ActionButton("Add public key…",
            () => Run(() => launcher.AddPublisherAsync(publisherName)), ButtonVariant.Outline)));
        if (!modules.ReleaseBuild)
        {
            var developing = modules.Device.Rules.DeveloperMode;
            setup.Add(Buttons("developer", new ActionButton(
                developing ? "Developer mode is on: stop taking unsigned packages" : "Take unsigned packages (developer mode)",
                () => Do(() => modules.Device.SetDeveloperMode(!developing)), ButtonVariant.Outline)));
        }

        rows.Add(new TextField(moduleQuery, text => { moduleQuery = text; Rebuild(); }, "Search")
            { Label = "Search modules", AccessibilityName = "Search modules" });
        var found = modules.Rows(desk, moduleQuery);
        if (found.Length == 0) rows.Add(Hint(moduleQuery.Trim().Length == 0 ? "No modules installed yet. Installed packages and their status will appear here." : "No matching modules."));
        foreach (var module in found) Describe(rows, modules, module);
    }

    private void Describe(List<Blob> rows, ModuleDesk modules, ModuleRow module)
    {
        var desk = shown;
        if (modules.BuiltIn(module.Id))
        {
            var enabled = module.Pin is { Enabled: true } && module.Versions.Contains(module.Pin.Version);
            var actions = new List<Blob>();
            if (desk is { ReadOnly: false } && !module.Denied)
                actions.Add(new ActionButton(enabled ? "Turn off" : "Turn on", () => Do(() =>
                    Propose(enabled ? "Turn off" : "Turn on", enabled ? modules.Disable(desk, module.Id)
                        : modules.Use(desk, module.Id, module.Versions.Single()))), ButtonVariant.Outline)
                    { AccessibilityName = $"{(enabled ? "Turn off" : "Turn on")} {module.Name} in this course" });
            var label = module.Denied ? "Allow on this device" : "Block on this device";
            actions.Add(new ActionButton(label, () => Do(() => modules.SetBlocked(desk, module.Id, !module.Denied)),
                ButtonVariant.Ghost) { AccessibilityName = $"{label}, {module.Name}" });
            rows.Add(new Column(Heading(module.Name, 16), Hint(desk is null && !module.Denied ? "Built in · Available" : $"Built in · {module.State}"), Buttons(module.Id, [.. actions]))
            {
                Key = module.Id, FlexShrink = 0, Gap = 7, Padding = 12, BackgroundColor = Paper, BorderRadius = 8
            });
            return;
        }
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
