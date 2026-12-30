using System.Globalization;
using Enlight.Plugin.Abstractions;
using Enlight.Publishing;
using Goo;
using Goo.Widgets;

// The publish page: choose a target, check the course, accept what has to be accepted, and build.
internal sealed partial class Workspace
{
    private bool publishing;
    private History history = new([], [], []);
    private Guid target = Targets.Builtin[0].Id;
    private readonly HashSet<string> chosenEditions = [Targets.Scorm12];
    private Review? review;
    private readonly HashSet<string> accepted = [];
    private PublishReport[] reports = [];
    private string outputFolder = "";
    // Moves on when what is being checked no longer is what the page shows.
    private int choice;

    // The form for a target of the author's own.
    private string targetName = "", targetVersion = "", targetLimit = "", targetVerified = "";
    private readonly HashSet<string> targetEditions = [Targets.Scorm12];

    internal static string PlayerFolder => Path.Combine(AppContext.BaseDirectory, "player");

    private void ShowPublish(bool open)
    {
        if (open && (!CanPublish || !Apply())) return;
        publishing = open;
        (review, reports) = (null, []);
        accepted.Clear();
        choice++;
        launcher.Say("");
        ShowPreview(!open && shown is not null ? 1 : 0);
        if (open)
        {
            chosenEditions.RemoveWhere(id => !Tools.Active(id));
            targetEditions.RemoveWhere(id => !Tools.Active(id));
            Recall();
        }
        Rebuild();
        if (!open) FocusSelected();
    }

    private TargetPreset[] KnownTargets => [.. Targets.Builtin, .. history.Presets];

    private TargetPreset ChosenTarget => KnownTargets.FirstOrDefault(p => p.Id == target) ?? Targets.Builtin[0];

    // Reads the record again. A damaged one is said and left as it is.
    private void Recall() => Recorded(() => history = launcher.Publishing.Read());

    private bool Recorded(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException
            or InvalidOperationException)
        {
            launcher.Say(error.Message);
            return false;
        }
    }

    // A change of what is built asks for a new check.
    private void Choosing(Action change)
    {
        change();
        choice++;
        (review, reports) = (null, []);
        accepted.Clear();
        Rebuild();
    }

    private void CheckPublication() => Run(async () =>
    {
        if (shown is not { } desk) return;
        var (preset, asked) = (ChosenTarget, choice);
        (review, reports) = (null, []);
        accepted.Clear();
        launcher.Say("Checking the course…");
        Rebuild();
        var taken = await desk.FreezeAsync(PlayerFolder, course => launcher.Modules.CheckAsync(desk, course),
            launcher.Modules.PlayerModules(desk));
        // A module can take a while; the author may have left or chosen something else meanwhile.
        if (!publishing || shown != desk || choice != asked) return;
        review = launcher.Publishing.Prepare(taken, launcher.Modules.CoursePins(desk), preset,
            [.. chosenEditions.Where(id => Tools.Active(id) && preset.Editions.Contains(id))]);
        launcher.Say("");
    });

    private void Publish() => Run(async () =>
    {
        if (shown is not { } desk || review is not { Snapshot: not null } checkedOut) return;
        if (await launcher.ChooseFolderAsync("Where to put the packages") is not { } folder) return;
        outputFolder = folder;
        reports = await launcher.Publishing.PublishAsync(checkedOut, folder, desk.Name, accepted);
        history = launcher.Publishing.Read();
        launcher.Say(reports.All(r => r.Package is not null)
            ? "Published. Test each package in a staging course before release."
            : "Not everything was built. An earlier package in the folder is unchanged.");
    });

    private static string Megabytes(long bytes) =>
        (bytes / 1_000_000.0).ToString("0.##", CultureInfo.CurrentCulture) + " MB";

    private static Blob Line(string text) => new Text(text) { FontSize = 13 };

    private Blob PublishPage(Desk desk)
    {
        var column = new List<Blob>();
        if (launcher.Message.Length > 0) column.Add(new Banner(launcher.Message, Tone.Info));
        column.Add(Section(Icon.Send, "Target"));
        var preset = ChosenTarget;
        column.Add(Buttons("targets", [.. KnownTargets.Select(p => (Blob)new ActionButton(p.Name,
            () => Choosing(() => target = p.Id), p.Id == preset.Id ? ButtonVariant.Primary : ButtonVariant.Outline)
            { Pressed = p.Id == preset.Id, AccessibilityName = $"Target: {p.Name}", Key = p.Id.ToString() })]));
        column.Add(Line($"LMS version {preset.LmsVersion}. "
            + (preset.MaxBytes is { } most ? $"Takes up to {Megabytes(most)}." : "Size limit unknown, so not checked.")
            + (preset.LastVerified is { } date ? $" Last tested {date:d}." : " Not tested yet.")));
        foreach (var edition in launcher.Publishing.Editions)
        {
            var id = edition.Publisher.Id;
            if (preset.Editions.Contains(id))
                column.Add(new Checkbox(chosenEditions.Contains(id), value => Choosing(() =>
                {
                    if (value) chosenEditions.Add(id);
                    else chosenEditions.Remove(id);
                }), edition.Label) { Key = id });
            else column.Add(Hint($"{preset.Name} does not take {edition.Label}."));
        }
        if (!preset.Editions.Any(Tools.Active))
            column.Add(Hint("No publisher for this target is enabled. Enable one in Modules."));
        else if (chosenEditions.Any(id => Tools.Active(id) && preset.Editions.Contains(id)))
            column.Add(Buttons("check", new ActionButton("Check the course", CheckPublication, ButtonVariant.Primary)));
        else column.Add(Line("Choose an edition."));

        if (review is { } result) Reviewed(column, result);
        foreach (var report in reports) Built(column, report);
        Inspection(column, preset);

        var side = new List<Blob> { Section(Icon.Shelf, "Releases of this course") };
        Releases(side, desk);
        side.Add(Heading("A release of its own", 15));
        side.Add(Hint("A new course identity, so the LMS keeps it apart from earlier releases."));
        side.Add(Buttons("new-course", new ActionButton("Save as a new course…",
            () => Run(launcher.SaveAsAsync), ButtonVariant.Outline)));
        OwnTargets(side, preset);
        return Page("Publish", () => ShowPublish(false), Pair(Panel(column), Panel(side)));
    }

    private void Reviewed(List<Blob> column, Review result)
    {
        var shownFindings = new HashSet<Finding>();
        void Finding(Finding finding)
        {
            column.Add(new Banner(finding.Message, finding.Severity == FindingSeverity.Information ? Tone.Info : Tone.Warning));
            column.Add(Hint(finding.Repair));
            if (finding.NodeId is { } node && shown?.Find(node) is not null && shownFindings.Add(finding))
                column.Add(Buttons($"go-{shownFindings.Count}", new ActionButton("Go to it",
                    () => { ShowPublish(false); Select(node); }, ButtonVariant.Outline)
                    { AccessibilityName = $"Go to: {finding.Message}" }));
        }

        if (result.Snapshot is null)
        {
            column.Add(Heading("The course cannot be published yet"));
            foreach (var finding in result.Findings) Finding(finding);
            return;
        }

        foreach (var edition in result.Editions)
        {
            column.Add(Heading(edition.Edition.Label));
            var comparison = edition.Comparison;
            static string Said(Handling handling) => handling switch
            {
                Handling.Reported => "reported", Handling.NotReported => "not reported", _ => "not used",
            };
            column.Add(Line($"Completion {Said(comparison.Completion)}, pass or fail {Said(comparison.Success)}, "
                + $"score {Said(comparison.Score)}, resume {Said(comparison.Resume)}."));
            foreach (var finding in edition.Findings.Where(f => f.Code != "tracking-risk")) Finding(finding);
            if (edition.Deployed is not { } deployed)
                column.Add(Line("No deployed release is chosen, so changes are not compared."));
            else
            {
                column.Add(Line($"Compared with revision {deployed.Revision}, built {deployed.BuiltUtc.ToLocalTime():g}."));
                if (edition.Changes.Length == 0) column.Add(Line("Nothing differs."));
                foreach (var change in edition.Changes.Where(c => c.Tracking))
                    column.Add(new Banner($"Tracking risk: {change.Message}", Tone.Warning));
                foreach (var change in edition.Changes.Where(c => !c.Tracking)) column.Add(Line(change.Message));
            }
        }

        foreach (var code in result.Warnings)
        {
            var first = result.Editions.SelectMany(e => e.Findings).First(f => f.Code == code);
            column.Add(new Checkbox(accepted.Contains(code), value =>
            {
                if (value) accepted.Add(code);
                else accepted.Remove(code);
                Rebuild();
            }, code == "tracking-risk" ? "I accept the tracking risks" : $"I accept: {first.Message}") { Key = code });
        }

        var publishable = result.Editions.Any(e => e.Findings.All(f => f.Severity != FindingSeverity.Error));
        if (!publishable) column.Add(new Banner("Nothing can be built until the errors are fixed.", Tone.Warning));
        else if (!result.Warnings.All(accepted.Contains)) column.Add(Line("Accept each warning to publish."));
        else column.Add(Buttons("publish", new ActionButton("Publish…", Publish, ButtonVariant.Primary)));
    }

    private void Built(List<Blob> column, PublishReport report)
    {
        var label = launcher.Publishing.Editions.First(e => e.Publisher.Id == report.PublisherId).Label;
        column.Add(Heading($"{label}: {(report.Package is null ? "not built" : "built")}"));
        if (report.Package is not { } package)
        {
            foreach (var finding in report.Findings.Where(f => f.Severity == FindingSeverity.Error))
                column.Add(new Banner(finding.Message, Tone.Warning));
            return;
        }
        column.Add(Line($"{Path.Combine(outputFolder, package.Name)}, {Megabytes(package.Size)}. "
            + (report.SizeLimitBytes is null ? "Size limit not checked." : "Within the size limit.")));
        column.Add(Line($"SHA-256 {package.Sha256}"));
        if (Tools.Active(DesktopModules.Inspection))
            column.Add(Buttons($"inspect-{report.PublisherId}", new ActionButton("Inspect this package",
                () => InspectPackage(Path.Combine(outputFolder, package.Name), report.SizeLimitBytes), ButtonVariant.Outline)
                { AccessibilityName = $"Inspect the {label} package" }));
        column.Add(Heading("Check in a staging course", 14));
        for (var i = 0; i < report.StagingChecklist.Length; i++)
            column.Add(Line($"{i + 1}. {report.StagingChecklist[i]}"));
    }

    private void Releases(List<Blob> side, Desk desk)
    {
        var releases = history.Releases.Where(r => r.CourseId == desk.Course.Header.Id)
            .OrderByDescending(r => r.BuiltUtc).Take(12).ToArray();
        if (releases.Length == 0) side.Add(Hint("Builds made on this device appear here."));
        foreach (var release in releases)
        {
            var label = launcher.Publishing.Editions.FirstOrDefault(e => e.Publisher.Id == release.PublisherId)?.Label
                ?? release.PublisherId;
            side.Add(Line($"{label} to {release.Target}, revision {release.Revision}, "
                + $"{release.BuiltUtc.ToLocalTime():g}"));
            if (history.Baselines.Any(b => b.ReleaseId == release.Id)) side.Add(Hint("Chosen as deployed."));
            else
                side.Add(Buttons(release.Id.ToString(), new ActionButton("This one is deployed", () =>
                    {
                        Recorded(() => launcher.Publishing.SetDeployed(release.Id));
                        Recall();
                        Choosing(() => { });
                    }, ButtonVariant.Outline)
                    { AccessibilityName = $"Revision {release.Revision} of {label} is deployed to {release.Target}" }));
        }
    }

    private void OwnTargets(List<Blob> side, TargetPreset preset)
    {
        side.Add(Heading("Your own targets", 15));
        if (history.Presets.Any(p => p.Id == preset.Id))
            side.Add(Buttons("own",
                new ActionButton("Tested today", () =>
                {
                    Recorded(() => launcher.Publishing.SavePreset(preset with
                        { LastVerified = DateOnly.FromDateTime(DateTime.Today) }));
                    Recall();
                    Choosing(() => { });
                }, ButtonVariant.Outline),
                new ActionButton("Remove this target", () =>
                {
                    Recorded(() => launcher.Publishing.RemovePreset(preset.Id));
                    Recall();
                    Choosing(() => target = Targets.Builtin[0].Id);
                }, ButtonVariant.Ghost)));
        Blob Field(string label, string value, Action<string> set) =>
            new TextField(value, set, label) { Label = label, AccessibilityName = label, MaxLength = 80, Key = label };
        side.Add(Field("Target name", targetName, v => targetName = v));
        side.Add(Field("LMS version", targetVersion, v => targetVersion = v));
        side.Add(Field("Largest ZIP in MB (optional)", targetLimit, v => targetLimit = v));
        side.Add(Field("Last tested, yyyy-mm-dd (optional)", targetVerified, v => targetVerified = v));
        foreach (var edition in launcher.Publishing.Editions)
        {
            var id = edition.Publisher.Id;
            side.Add(new Checkbox(targetEditions.Contains(id), value =>
            {
                if (value) targetEditions.Add(id);
                else targetEditions.Remove(id);
                Rebuild();
            }, $"Takes {edition.Label}") { Key = $"takes-{id}" });
        }
        side.Add(Buttons("add-target", new ActionButton("Add this target", AddTarget, ButtonVariant.Outline)));
    }

    private void AddTarget()
    {
        var made = new TargetPreset(Guid.NewGuid(), targetName.Trim(),
            targetVersion.Trim() is { Length: > 0 } version ? version : "unknown", [.. targetEditions.Where(Tools.Active)]);
        if (targetLimit.Trim() is { Length: > 0 } limit)
        {
            if (!double.TryParse(limit, CultureInfo.CurrentCulture, out var megabytes) || megabytes is <= 0 or > 1e6)
            {
                launcher.Say("Give the size limit as a number of megabytes.");
                return;
            }
            made = made with { MaxBytes = (long)(megabytes * 1_000_000) };
        }
        if (targetVerified.Trim() is { Length: > 0 } tested)
        {
            if (!DateOnly.TryParseExact(tested, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None,
                out var date))
            {
                launcher.Say("Give the date as yyyy-mm-dd.");
                return;
            }
            made = made with { LastVerified = date };
        }
        if (!Recorded(() => launcher.Publishing.SavePreset(made))) return;
        (targetName, targetVersion, targetLimit, targetVerified) = ("", "", "", "");
        launcher.Say("");
        Recall();
        Choosing(() => target = made.Id);
    }
}
