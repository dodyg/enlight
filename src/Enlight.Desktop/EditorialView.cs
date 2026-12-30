using System.Globalization;
using Enlight.Application;
using Enlight.Contracts;
using Goo;
using Goo.Widgets;

// Consistency of the course (QA05) and writing aid (AUTH06).
internal sealed partial class Desk
{
    private string WordsFile => Path.Combine(Folder, "words.txt");

    /// <summary>The course's own dictionary: a word per line, and “avoid =&gt; use” lines for terms.</summary>
    public string Dictionary
    {
        get => File.Exists(WordsFile) ? File.ReadAllText(WordsFile) : "";
        set => File.WriteAllText(WordsFile, value);
    }

    public WritingIssue[] CheckWriting(ISpeller? speller, Guid? page = null)
    {
        var lines = Dictionary.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
        var terms = lines.Where(l => l.Contains("=>")).Select(l => l.Split("=>", 2, StringSplitOptions.TrimEntries))
            .Where(p => p[0].Length > 0 && p[1].Length > 0).Select(p => (p[0], p[1])).ToArray();
        var words = lines.Where(l => !l.Contains("=>")).Select(l => l.ToLowerInvariant()).ToHashSet();
        return Editorial.Writing(course, speller, words, terms, page);
    }

    /// <summary>Writes a suggestion over the words it was made for, as one step that undo takes back.</summary>
    public Edited Accept(WritingIssue issue, string suggestion) => ReplaceText(course.Header.Revision,
        [new TextHit(issue.Node, issue.Field, issue.Label, issue.Start, issue.Match.Length, "", issue.Match, "")], suggestion);
}

internal sealed partial class Workspace
{
    private string language = CultureInfo.CurrentUICulture.Name is { Length: > 0 } name ? name : "en-US";
    private string dictionaryText = "";
    private WritingIssue[] issues = [];
    private readonly HashSet<WritingIssue> dismissed = [];
    private string linkReport = "";

    internal Func<string, ISpeller?> Spellers { get; set; } = WindowsSpeller.For;
    internal Func<string, Task<bool>> Reachable { get; set; } = Answers;

    private void GoTo(Guid node)
    {
        CloseTool();
        Select(node);
    }

    private void ShowConsistency()
    {
        if (!Tools.Active(DesktopModules.Consistency)) return;
        linkReport = "";
        OpenTool(new("Editorial consistency", desk =>
        {
            var column = new List<Blob> { Hint("Titles, unfinished text and words written two ways. Nothing leaves this device.") };
            var found = Editorial.Check(desk.Course);
            if (found.Length == 0) column.Add(new Banner("Nothing found.", Tone.Info));
            for (var i = 0; i < found.Length && i < 100; i++)
            {
                var finding = found[i];
                column.Add(Line(finding.Message));
                if (finding.Node is { } node)
                    column.Add(Buttons($"consistency-{i}", new ActionButton("Go to it", () => GoTo(node), ButtonVariant.Outline)
                        { AccessibilityName = $"Go to: {finding.Message}" }));
            }
            var links = Editorial.Links(desk.Course).Where(l => l.Address.StartsWith("http", StringComparison.Ordinal)).ToArray();
            column.Add(Heading("Web links", 15));
            if (links.Length == 0) column.Add(Hint("The course links to no web address."));
            else
            {
                foreach (var link in links) column.Add(Line(link.Address));
                column.Add(Hint("Checking them asks each web site, from this device."));
                column.Add(Buttons("check-links", new ActionButton("Check web links", () => Run(async () =>
                {
                    var broken = new List<string>();
                    foreach (var link in links.Take(100))
                        if (!await Reachable(link.Address)) broken.Add(link.Address);
                    linkReport = broken.Count == 0 ? "Every address answered."
                        : "No answer from: " + string.Join(", ", broken);
                    Rebuild();
                }), ButtonVariant.Outline)));
                if (linkReport.Length > 0) column.Add(new Banner(linkReport, Tone.Info));
            }
            return column;
        }));
    }

    private static async Task<bool> Answers(string address)
    {
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            using var response = await client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead);
            return response.IsSuccessStatusCode;
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or InvalidOperationException
            or UriFormatException) { return false; }
    }

    private void ShowWriting()
    {
        if (!Tools.Active(DesktopModules.Writing) || shown is not { } open || !Apply()) return;
        dictionaryText = open.Dictionary;
        dismissed.Clear();
        issues = [];
        var checkedOnce = false;
        ISpeller? speller = null;
        void Check(Desk desk)
        {
            speller = Spellers(language);
            issues = desk.CheckWriting(speller);
            checkedOnce = true;
            Rebuild();
        }
        OpenTool(new("Writing check", desk =>
        {
            var column = new List<Blob>
            {
                Hint("Spelling uses the dictionaries Windows has. Grammar is limited to repeated words, spacing and your terms."),
                new TextField(language, text => language = text.Trim(), "en-US")
                    { Label = "Language", AccessibilityName = "Language", MaxLength = 20 },
                new TextArea(dictionaryText, text => dictionaryText = text, "Words and terms")
                    { Label = "Course words, and “avoid => use” lines", AccessibilityName = "Course dictionary" },
                Buttons("writing", new ActionButton("Check", () =>
                {
                    if (!desk.ReadOnly) desk.Dictionary = dictionaryText;
                    Check(desk);
                }, ButtonVariant.Primary)),
            };
            if (!checkedOnce) return column;
            if (speller is null) column.Add(new Banner($"Windows has no dictionary for “{language}”, so spelling was not checked.", Tone.Warning));
            var open2 = issues.Where(i => !dismissed.Contains(i)).ToArray();
            if (open2.Length == 0) column.Add(new Banner("Nothing to suggest.", Tone.Info));
            else column.Add(Heading($"{open2.Length} suggestions", 15));
            for (var i = 0; i < open2.Length && i < 60; i++)
            {
                var issue = open2[i];
                column.Add(Line($"{issue.Label}: “{issue.Match}”. {issue.Message}"));
                var actions = new List<Blob>();
                if (!desk.ReadOnly)
                    foreach (var suggestion in issue.Suggestions)
                        actions.Add(new ActionButton($"Use “{suggestion}”", () =>
                        {
                            if (desk.Accept(issue, suggestion).Problem is { } problem) launcher.Say(problem);
                            Check(desk);
                        }, ButtonVariant.Outline) { Key = suggestion });
                actions.Add(new ActionButton("Go to it", () => GoTo(issue.Node), ButtonVariant.Ghost));
                actions.Add(new ActionButton("Dismiss", () => { dismissed.Add(issue); Rebuild(); }, ButtonVariant.Ghost)
                    { AccessibilityName = $"Dismiss: {issue.Match} in {issue.Label}" });
                column.Add(Buttons($"issue-{i}", [.. actions]));
            }
            return column;
        }));
    }
}
