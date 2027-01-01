using Enlight.Plugin.Hosting;
using Goo;
using Goo.Widgets;

// The module manager page. It only shows ModuleDesk and passes presses to it.
internal sealed partial class Workspace
{
    private bool managing;
    private string moduleQuery = "";
    private string moduleCategory = "All";
    // The built-in module whose details are open.
    private string explained = "";
    private string publisherName = "";
    private string profileName = "";
    private (string Text, Action Confirm)? asked;
    // The built-in module the question is about, so that it is asked beside the box that was pressed.
    private string askedFor = "";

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
        askedFor = change.Modules.FirstOrDefault(launcher.Modules.BuiltIn) ?? "";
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
        askedFor = "";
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
        if (asked is { } pending && askedFor.Length == 0) rows.AddRange(Question(pending));

        rows.Add(Hint(shown is null
            ? "“New courses” sets what blank and starter courses start with. Block turns a module off for every course on this device."
            : $"“This course” changes {shown.Name}. “New courses” sets what blank and starter courses start with. "
                + "Block turns a module off for every course on this device."));
        rows.Add(new TextField(moduleQuery, text => { moduleQuery = text; Rebuild(); }, "Search")
            { Label = "Search modules", AccessibilityName = "Search modules" });
        rows.Add(Buttons("categories", [.. Groups.Select(g => g.Group).Prepend("All").Select(name =>
            (Blob)new ActionButton(name, () => { moduleCategory = name; Rebuild(); },
                name == moduleCategory ? ButtonVariant.Primary : ButtonVariant.Outline)
            { AccessibilityName = $"Show {name} modules", Key = name, Pressed = name == moduleCategory })]));
        try { Fill(rows, launcher.Modules); }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            rows.Add(new Banner(error.Message, Tone.Warning));
        }

        return Page("Modules", () => ShowModules(false), rows);
    }

    private IEnumerable<Blob> Question((string Text, Action Confirm) pending) =>
    [
        new Banner(pending.Text, Tone.Warning),
        Buttons("asked",
            new ActionButton("Confirm", () => { asked = null; Do(pending.Confirm); }, ButtonVariant.Primary),
            new ActionButton("Cancel", () => { asked = null; Rebuild(); }, ButtonVariant.Outline)),
    ];

    // The built-in modules by what they are for. Publishers are told by the targets they name.
    private static readonly (string Group, string[] Ids)[] Groups =
    [
        ("Content", [.. InteractionTool.All.Select(t => t.Command), DesktopModules.Media, DesktopModules.Sources, DesktopModules.Shared, DesktopModules.Images, DesktopModules.Timing, DesktopModules.Screen, DesktopModules.Hotspots, DesktopModules.InteractiveVideo,
            DesktopModules.Tabs, DesktopModules.Flashcards, DesktopModules.Timeline, DesktopModules.Process, DesktopModules.Glossary, DesktopModules.Carousel, DesktopModules.Scenario, DesktopModules.LearnerTools, DesktopModules.Reports, DesktopModules.Questions, DesktopModules.References, DesktopModules.Banks, DesktopModules.Assessment, DesktopModules.Import]),
        ("Writing and reuse", [DesktopModules.Markdown, DesktopModules.Search, DesktopModules.Exchange, DesktopModules.Handout, DesktopModules.Clipboard,
            DesktopModules.Templates, DesktopModules.CourseTemplates, DesktopModules.Appearance, DesktopModules.Brands, DesktopModules.Certificates]),
        ("Checking and history", [DesktopModules.Health, DesktopModules.Review, DesktopModules.Statistics,
            DesktopModules.Compare, DesktopModules.Catalog, DesktopModules.Consistency, DesktopModules.Map, DesktopModules.Comments, DesktopModules.Translation, DesktopModules.Writing,
            DesktopModules.Inspection, DesktopModules.History]),
        ("Publishing", []),
    ];

    private const int Cell = 96;

    internal static string? HelpTopicOf(string id) => InteractionTool.FromCommand(id) != null ? "interactions" : id["org.enlight.".Length..].Replace("editor.", "") switch
    {
        "markdown" or "exchange" => "text", "search" => "search", "health" => "health", "coursetemplates" => "coursetemplates",
        "history" => "history", "banks" => "banks", "media" or "sources" or "shared" => "media", "hotspots" => "hotspots", "references" => "references",
        "timing" => "timing", "interactivevideo" => "interactive", "images" => "images", "compare" => "compare",
        "consistency" or "writing" => "consistency", "assessment" => "assessment", "handout" => "handout",
        "translation" => "translation", "comments" => "review-comments", "inspection" => "inspection",
        "statistics" => "statistics", "accessibility" => "accessibility", "questions" => "question-types",
        "brands" or "certificates" or "appearance" => "brand-kits", "timeline" or "process" => "sequences",
        "glossary" => "glossary", "carousel" => "carousel", "catalog" => "catalog", "scenario" => "scenarios", "map" => "course-map", "learner-tools" => "learner-tools",
        "flashcards" => "flashcards", "tabs" => "tabs", "templates" => "templates", "clipboard" => "clipboard",
        "question-import" => "question-import", "screen" => "screen-video", _ => null,
    };

    // One card for each group, with a row for each module: on in this course, on in new ones, blocked here.
    private Blob Group(ModuleDesk modules, string name, ModuleRow[] found)
    {
        var desk = shown;
        var rules = modules.Device.Rules;
        static Blob Head(string label) => new Column(Hint(label)) { Width = Cell, FlexShrink = 0, AlignItems = AlignItems.Center };
        var items = new List<Blob>
        {
            new Row(new Column(Heading(name, 16)) { FlexGrow = 1, MinWidth = 0 },
                desk is null ? new Column() : Head("This course"), Head("New courses"), Head(""))
            { AlignItems = AlignItems.Center, Gap = 6, FlexShrink = 0, Key = $"group-{name}" },
        };
        foreach (var module in found)
        {
            var id = module.Id;
            var enabled = module.Pin is { Enabled: true } && module.Versions.Contains(module.Pin.Version);
            static Blob Box(Blob box) => new Column(box) { Width = Cell, FlexShrink = 0, AlignItems = AlignItems.Center };
            var label = new List<Blob> { new Text(module.Name) { FontSize = 14, Color = Ink } };
            if (module.Denied) label.Add(Hint("Blocked on this device"));
            var block = module.Denied ? "Allow" : "Block";
            items.Add(new Row(
                new Column(new ActionButton(module.Name, () => { explained = explained == id ? "" : id; Rebuild(); }, ButtonVariant.Ghost)
                    { AccessibilityName = $"Details of {module.Name}" }, new Column([.. label.Skip(1)]))
                    { FlexGrow = 1, FlexBasis = 0, MinWidth = 0, AlignItems = AlignItems.Start },
                desk is null ? new Column() : Box(new Checkbox(enabled && !module.Denied, _ => Do(() =>
                        Propose(enabled ? "Turn off" : "Turn on", enabled ? modules.Disable(desk, id)
                            : modules.Use(desk, id, module.Versions.Single()))), "")
                    {
                        AccessibilityName = $"{(enabled ? "Turn off" : "Turn on")} {module.Name} in this course",
                        Disabled = desk.ReadOnly || module.Denied,
                    }),
                Box(new Checkbox(!rules.OffForNewCourses.Contains(id),
                        value => Do(() => modules.Device.SetNewCourseDefault(id, value)), "")
                    { AccessibilityName = $"{module.Name} for new courses" }),
                Box(new ActionButton(block, () => Do(() => modules.SetBlocked(desk, id, !module.Denied)), ButtonVariant.Ghost)
                    { AccessibilityName = $"{block} on this device, {module.Name}" }))
            {
                Key = id, FlexShrink = 0, Gap = 6, AlignItems = AlignItems.Center, Padding = new Edges(3, 0),
            });
            if (explained == id)
            {
                var adds = modules.Tools.Registry.FirstOrDefault(p => p.Manifest.Id == id)?.Manifest.Contributes ?? [];
                var about = new List<Blob>
                {
                    Hint($"{id}, version {string.Join(", ", module.Versions)}, built in."),
                    Line($"Adds: {string.Join(", ", adds.Select(c => c.Title))}."),
                    Hint("Turning it off hides these. Content already made with it is kept and still published."),
                };
                if (desk is not null) about.Add(Hint($"Activities in this course: {module.Activities}."));
                if (HelpTopicOf(id) is { } topic)
                    about.Add(Buttons($"help-{id}", new ActionButton("Help and an example", () => OpenHelp(topic), ButtonVariant.Outline)
                        { AccessibilityName = $"Help for {module.Name}" }));
                items.Add(new Column([.. about]) { Key = $"about-{id}", Gap = 4, FlexShrink = 0 });
            }
            if (asked is { } pending && askedFor == id) items.AddRange(Question(pending));
        }
        return Panel(items);
    }

    private void Fill(List<Blob> rows, ModuleDesk modules)
    {
        var desk = shown;
        var found = modules.Rows(desk, moduleQuery);
        // A search also finds a module by what it can do.
        var wanted = moduleQuery.Trim();
        if (wanted.Length > 0)
            found = [.. found.Concat(modules.Rows(desk).Where(row => modules.Tools.Registry.Any(p => p.Manifest.Id == row.Id
                && p.Manifest.Contributes.Any(c => c.Title.Contains(wanted, StringComparison.OrdinalIgnoreCase)))))
                .DistinctBy(row => row.Id)];
        var builtIn = found.Where(m => modules.BuiltIn(m.Id)).ToArray();
        string GroupOf(string id) => Groups.FirstOrDefault(g => g.Ids.Contains(id)).Group
            ?? (modules.Tools.Registry.Any(p => p.Manifest.Id == id && p.Manifest.Targets is { Length: > 0 }) ? "Publishing" : "Other");
        var cards = Groups.Select(g => g.Group).Append("Other")
            .Select(name => (Name: name, Modules: builtIn.Where(m => GroupOf(m.Id) == name).ToArray()))
            .Where(g => g.Modules.Length > 0 && (moduleCategory == "All" || moduleCategory == g.Name))
            .Select(g => (g.Name, Card: Group(modules, g.Name, g.Modules))).ToArray();
        // Two columns of much the same height.
        Blob Side(params string[] names) =>
            new Column([.. cards.Where(c => names.Contains(c.Name)).Select(c => c.Card)]) { Gap = 20 };
        if (cards.Length > 0)
            rows.Add(Pair(Side("Content", "Publishing"), Side("Writing and reuse", "Checking and history", "Other")));
        if (builtIn.Length > 0 && modules.Device.Rules.OffForNewCourses.Length > 0)
            rows.Add(Buttons("reset-defaults", new ActionButton("Restore new course defaults",
                () => Do(modules.Device.ResetNewCourseDefaults), ButtonVariant.Outline)));

        var installed = new List<Blob> { Section(Icon.Blocks, "Installed packages") };
        if (desk is not null && modules.UsesPackages(desk))
        {
            var trusted = modules.IsTrusted(desk);
            installed.Add(new Text(trusted
                ? "This course is trusted here: its installed packages may run."
                : "This course is not trusted here, so its installed packages cannot run.") { FontSize = 13 });
            installed.Add(Buttons("trust", new ActionButton(trusted ? "Restrict this course" : "Trust this course",
                () => Do(() => modules.Trust(desk, !trusted)), ButtonVariant.Outline)));
        }
        var packages = found.Where(m => !modules.BuiltIn(m.Id)).ToArray();
        if (packages.Length == 0)
            installed.Add(Hint(moduleQuery.Trim().Length == 0
                ? "No packages installed yet. Installed packages and their status will appear here."
                : "No matching packages."));
        foreach (var module in packages) Describe(installed, modules, module);

        var setup = new List<Blob>
        {
            Section(Icon.Fetch, "Install a module"),
            Hint("Choose an .enlplugin package. Enable it separately in each course that needs it."),
            Buttons("install",
                new ActionButton("Install a package", () => Run(launcher.InstallModuleAsync), ButtonVariant.Primary)),
            Heading("Trusted publishers"),
            Hint("To trust a publisher, enter the name from the package and choose their public key (.pem)."),
            new TextField(publisherName, text => publisherName = text, "Publisher name")
                { Label = "Publisher name", AccessibilityName = "Publisher to accept", MaxLength = 80 },
            Buttons("key", new ActionButton("Add public key…",
                () => Run(() => launcher.AddPublisherAsync(publisherName)), ButtonVariant.Outline)),
        };
        if (!modules.ReleaseBuild)
        {
            var developing = modules.Device.Rules.DeveloperMode;
            setup.Add(Buttons("developer", new ActionButton(
                developing ? "Developer mode is on: stop taking unsigned packages" : "Take unsigned packages (developer mode)",
                () => Do(() => modules.Device.SetDeveloperMode(!developing)), ButtonVariant.Outline)));
        }
        rows.Add(Pair(Panel(installed), Panel(setup)));
        rows.Add(Profiles(modules));
        var failures = modules.Tools.Failures;
        var diagnostics = new List<Blob>
        {
            Section(Icon.Blocks, "Diagnostics"),
            Hint(desk is null ? "Open a course to see how its modules started."
                : $"The built-in modules started together in {modules.Tools.Started.TotalMilliseconds:0} ms. "
                    + $"{(failures.Count == 0 ? "None failed." : $"{failures.Count} failed.")} "
                    + "Memory and time for each module are not measured."),
        };
        foreach (var failure in failures)
            diagnostics.Add(Line($"{failure.ModuleId}: {failure.Category}, {failure.Count} times. {failure.Detail}"));
        rows.Add(Panel(diagnostics));
    }

    private Blob Profiles(ModuleDesk modules)
    {
        var rows = new List<Blob>
        {
            Section(Icon.Sliders, "Profiles"),
            Hint("A profile keeps the “New courses” choices under a name, to switch between or pass on. "
                + "It holds no permission or trust, and changes no existing course."),
            new TextField(profileName, text => profileName = text, "Profile name")
                { Label = "Profile name", AccessibilityName = "Profile name", MaxLength = 80 },
            Buttons("profile",
                new ActionButton("Save current choices", () => Do(() =>
                {
                    if (string.IsNullOrWhiteSpace(profileName)) launcher.Say("Name the profile first.");
                    else
                    {
                        launcher.Profiles.Save(modules.Profile(profileName));
                        launcher.Say($"Saved {profileName.Trim()}.");
                        profileName = "";
                    }
                }), ButtonVariant.Outline),
                new ActionButton("Import profile…", () => Run(launcher.ImportProfileAsync), ButtonVariant.Outline)),
        };
        foreach (var (file, profile) in launcher.Profiles.List())
        {
            ActionButton Press(string label, Action press) => new(label, press, ButtonVariant.Ghost)
                { AccessibilityName = $"{label} profile {profile.Name}" };
            rows.Add(new Row(new Column(Line(profile.Name)) { FlexGrow = 1, FlexBasis = 0, MinWidth = 0 },
                Press("Apply", () =>
                {
                    var change = modules.Preview(profile);
                    launcher.Say("");
                    askedFor = "profile";
                    asked = ($"Apply {profile.Name}? {change.Describe()}", () => modules.Apply(modules.Preview(profile)));
                    Rebuild();
                }),
                Press("Export", () => Run(() => launcher.ExportProfileAsync(profile))),
                Press("Delete", () =>
                {
                    askedFor = "profile";
                    asked = ($"Delete the profile {profile.Name}?", () => launcher.Profiles.Delete(file));
                    Rebuild();
                }))
            { Key = file, Gap = 6, AlignItems = AlignItems.Center, FlexShrink = 0 });
        }
        if (asked is { } pending && askedFor == "profile") rows.AddRange(Question(pending));
        return Panel(rows);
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
