using Enlight.Application;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Goo;
using Goo.Widgets;

// The accessibility review: what Enlight can find, kept apart from what only a person can judge.
internal sealed partial class Workspace
{
    private bool reviewing;
    private const string ChecksFile = "accessibility.txt";

    private static readonly (string Id, string Label)[] ManualChecks =
    [
        ("keyboard", "Keyboard: every activity works with Tab, Shift+Tab, Enter, Space and arrows, in a sensible order"),
        ("reader", "Screen reader: names, headings, states and feedback are read out"),
        ("zoom", "Zoom: at 200% and at 360 px nothing is cut off or needs scrolling sideways"),
        ("motion", "Motion: nothing moves or plays unasked, and video has no flashing"),
        ("colour", "Colour: nothing is told by colour alone, in pictures too"),
    ];

    private void ShowReview(bool open)
    {
        if (open && (!Tools.Active(DesktopModules.Review) || !Apply())) return;
        reviewing = open;
        launcher.Say("");
        ShowPreview(!open && shown is not null ? 1 : 0);
        if (open) Recall();
        Reload();
        Render();
        Rebuild();
        if (!open) FocusSelected();
    }

    // Which manual checks are ticked, and of which revision. A note about the project, not part of the course.
    private static Dictionary<string, long> Ticked(Desk desk)
    {
        var path = Path.Combine(desk.Folder, ChecksFile);
        var made = new Dictionary<string, long>(StringComparer.Ordinal);
        try
        {
            foreach (var line in File.Exists(path) ? File.ReadAllLines(path) : [])
                if (line.Split(' ') is [var id, var at] && long.TryParse(at, out var revision)) made[id] = revision;
        }
        catch (IOException) { }
        return made;
    }

    private void Tick(Desk desk, string id, bool done)
    {
        var ticked = Ticked(desk);
        if (done) ticked[id] = desk.Course.Header.Revision;
        else ticked.Remove(id);
        try
        {
            File.WriteAllLines(Path.Combine(desk.Folder, ChecksFile), ticked.Select(t => $"{t.Key} {t.Value}"));
            launcher.Say("");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            launcher.Say($"Not saved: {error.Message}");
        }
        Rebuild();
    }

    // What has words or sound standing in for something else: only a person can say whether they do.
    private static IEnumerable<HealthItem> Judgments(Desk desk)
    {
        foreach (var node in desk.Course.Nodes.Where(n => n.Activity is not null))
        {
            var kind = node.Activity!.ModuleId;
            if (kind is not (LearnerContract.ImageModule or LearnerContract.HotspotsModule or LearnerContract.VideoModule
                or LearnerContract.AudioModule or LearnerContract.InteractiveVideoModule))
                continue;
            var fields = Desk.FieldsOf(node);
            if (kind is LearnerContract.ImageModule or LearnerContract.HotspotsModule)
            {
                if (fields.Decorative)
                    yield return new(FindingSeverity.Information, node.Id, "Description",
                        $"“{node.Title}” is marked decorative.", "Is nothing lost by a learner who cannot see it?");
                else if (fields.Alt.Length > 0)
                    yield return new(FindingSeverity.Information, node.Id, "Description",
                        $"“{node.Title}” is described as “{fields.Alt}”.", "Does that say what the picture is there for?");
            }
            else if (fields.Transcript.Length > 0)
                yield return new(FindingSeverity.Information, node.Id, "Transcript",
                    $"“{node.Title}” has a transcript.", "Do it and the captions match what is said and shown?");
        }
    }

    private Blob ReviewPage(Desk desk)
    {
        var column = new List<Blob>();
        if (launcher.Message.Length > 0) column.Add(new Banner(launcher.Message, Tone.Info));
        var jumps = 0;
        void Items(IEnumerable<HealthItem> items)
        {
            foreach (var item in items)
            {
                var number = ++jumps;
                column.Add(new Banner(item.Message, item.Severity == FindingSeverity.Information ? Tone.Info : Tone.Warning)
                    { Key = $"review-{number}" });
                column.Add(Hint(item.Repair));
                if (item.Node is not null)
                    column.Add(Buttons($"review-go-{number}", new ActionButton("Go to it", () => GoToHealth(item),
                        ButtonVariant.Outline) { AccessibilityName = $"Go to item {number}" }));
            }
        }
        var found = Desk.Accessibility(desk.Course)
            .Select(i => new HealthItem(FindingSeverity.Warning, i.Node, i.Field.ToString(), i.Message, "Change it in the editor."))
            .Concat(CourseRules.Contrast(desk.Theme)
                .Select(m => new HealthItem(FindingSeverity.Warning, null, "", m, "Change the colours under Course.")))
            .ToArray();
        column.Add(Heading(found.Length == 0 ? "Found by Enlight: nothing" : $"Found by Enlight: {found.Length}", 16));
        Items(found);
        var judged = Judgments(desk).ToArray();
        column.Add(Heading($"For you to judge: {judged.Length}", 16));
        Items(judged);
        column.Add(Heading("Check by hand in the built course", 16));
        var ticked = Ticked(desk);
        foreach (var (id, label) in ManualChecks)
        {
            var done = ticked.TryGetValue(id, out var at);
            column.Add(new Checkbox(done, value => Tick(desk, id, value), label)
                { Key = $"manual-{id}", Disabled = desk.ReadOnly });
            if (done && at != desk.Course.Header.Revision)
                column.Add(Hint("Ticked before the latest change to the course."));
        }
        column.Add(Hint("A review with nothing to report does not show that the course meets WCAG."));
        return Page("Accessibility review", () => ShowReview(false), column);
    }
}
