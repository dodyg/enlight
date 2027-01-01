using System.Globalization;
using Enlight.Application;
using Enlight.Contracts;
using Goo;
using Goo.Widgets;

// The course page (problems, completion, scoring and theme) and the rules part of the inspector.
internal sealed partial class Workspace
{
    private bool settling;
    private string passMark = "";
    private CourseTheme look = new();

    private void ShowCourseSettings(bool open)
    {
        if (open && !Apply()) return;
        settling = open;
        asked = null;
        passMark = shown?.Course.Assessment?.PassPercent.ToString(CultureInfo.InvariantCulture) ?? "";
        look = shown?.Theme ?? new();
        shelf = null;
        launcher.Say("");
        ShowPreview(!open && shown is not null ? 1 : 0);
        Reload();
        Render();
        Rebuild();
        if (!open) FocusSelected();
    }

    // A rule change from the inspector. Focus stays on the control that made it.
    private void Rule(Func<Desk, Edited> edit)
    {
        if (shown is not { } desk || !Apply()) return;
        launcher.Say(edit(desk).Problem ?? "");
        Reload();
        Render();
        Rebuild();
    }

    // One of a few, each a button that says whether it is the one in force.
    private Blob Choice(string name, string current, Action<string> choose, params (string Value, string Label)[] options) =>
        Buttons(name, [.. options.Select(o => (Blob)new ActionButton(o.Label, () => choose(o.Value),
            o.Value == current ? ButtonVariant.Primary : ButtonVariant.Outline)
            { Pressed = o.Value == current, AccessibilityName = $"{name}: {o.Label}" })]);

    private void Rules(List<Blob> column, List<Blob> properties, List<Blob> completion, Desk desk, CourseNode node)
    {
        foreach (var finding in desk.Findings.Where(f => f.Node == node.Id))
            column.Add(new Banner(finding.Message, Tone.Warning));

        if (node.Kind == NodeKind.Block)
            column.Add(new Checkbox(node.Paired, value => Rule(d => d.SetPaired(node.Id, value)),
                "Two columns where there is room"));

        if (node.Activity is { } activity)
        {
            var question = CourseRules.IsQuestion(activity.ModuleId);
            var graded = desk.IsGraded(node.Id);
            if (question)
                completion.Add(new Checkbox(graded, value => Rule(d => d.SetGraded(node.Id, value)),
                    "Graded: counts toward the score"));
            if (!graded)
                completion.Add(new Checkbox(activity.Required,
                    value => Rule(d => d.SetCompletion(node.Id, value, activity.Trigger)), "Required to complete"));
            var triggers = CourseRules.Triggers(activity.ModuleId)
                .Where(t => ModuleOf(node) is not { } module || module.Triggers.Contains(t)).ToArray();
            if (activity.Required && triggers.Length > 1)
            {
                completion.Add(new Text("Completes when the learner") { FontSize = 13 });
                completion.Add(Choice("trigger", activity.Trigger,
                    trigger => Rule(d => d.SetCompletion(node.Id, activity.Required, trigger)),
                    [.. triggers.Select(t => (t, t switch
                    {
                        "view" => "sees it", "acknowledge" => "marks it done", "open" => "opens it",
                        "ended" => "plays it through", _ => "finishes it",
                    }))]));
            }
            if (question) Expected(completion, desk);
        }

        if (node.Kind == NodeKind.Group) return;

        // Links: the other lessons, and anything this part already links to.
        var destinations = desk.Pages.Where(p => desk.PageOf(node.Id) != p.Id).Select(p => p.Id)
            .Concat(node.Links).Distinct().Select(desk.Find).OfType<CourseNode>().ToArray();
        if (destinations.Length > 0)
        {
            properties.Add(new Text("Offers a button that goes to") { FontSize = 13 });
            foreach (var target in destinations)
                properties.Add(new Checkbox(node.Links.Contains(target.Id),
                    value => Rule(d => d.SetLink(node.Id, target.Id, value)), target.Title)
                    { Key = $"link-{node.Id}-{target.Id}" });
        }

        // Navigation: the lessons this part waits for, and any other lock it already has.
        var pages = desk.Pages.Where(p => desk.PageOf(node.Id) != p.Id).Select(p => p.Id);
        var targets = pages.Concat(node.Prerequisites).Distinct().Select(desk.Find).OfType<CourseNode>().ToArray();
        if (targets.Length == 0) return;
        completion.Add(new Text("Stays locked until the learner completes") { FontSize = 13 });
        foreach (var target in targets)
            completion.Add(new Checkbox(node.Prerequisites.Contains(target.Id),
                value => Rule(d => d.SetLock(node.Id, target.Id, value)), target.Title)
                { Key = $"lock-{node.Id}-{target.Id}" });
    }

    private void Expected(List<Blob> column, Desk desk)
    {
        foreach (var line in CourseRules.Expected(desk.Course)) column.Add(new Text(line) { FontSize = 13 });
    }

    private void SetLook(CourseTheme next) => Do(() =>
    {
        var result = shown!.SetTheme(next);
        if (result.Problem is { } problem) launcher.Say(problem);
        else
        {
            look = next;
            launcher.Say("");
        }
    });

    private Blob CoursePage(Desk desk)
    {
        var column = new List<Blob> { Section(Icon.Bullets, "Course checks") };
        var findings = desk.Findings;
        if (findings.Length == 0) column.Add(new Banner("No issues blocking completion.", Tone.Info));
        for (var i = 0; i < findings.Length; i++)
        {
            var finding = findings[i];
            column.Add(new Banner(finding.Message, Tone.Warning));
            if (finding.Node is { } node)
                column.Add(Buttons($"finding-{i}", new ActionButton("Go to it",
                    () => { ShowCourseSettings(false); (rulesOpen, propertiesOpen) = (true, true); Select(node); },
                    ButtonVariant.Outline)
                    { AccessibilityName = $"Go to: {finding.Message}" }));
        }

        column.Add(Heading("Accessibility review"));
        column.Add(Hint("Check heading order, meaningful descriptions, accurate captions and contrast. In the outline, show reading and focus order. At each preview width use Tab and Shift+Tab to check focus, names and keyboard access inside every activity."));
        foreach (var issue in Desk.Accessibility(desk.Course))
        {
            column.Add(new Banner(issue.Message, Tone.Warning));
            column.Add(Buttons($"review-{issue.Node}-{issue.Field}", new ActionButton("Review in editor",
                () =>
                {
                    ShowCourseSettings(false);
                    Select(issue.Node);
                    if (desk.ReadOnly) return;
                    var handle = issue.Field switch
                    {
                        ReviewField.Description => descriptionBox,
                        ReviewField.Transcript => transcriptBox,
                        ReviewField.Captions => captionButton,
                        _ => titleBox,
                    };
                    Goo.Application.Post(() =>
                    {
                        if (shown == desk && selected == issue.Node && handle.IsMounted) handle.Focus();
                    });
                }, ButtonVariant.Outline) { AccessibilityName = $"Review in editor · {issue.Message}" }));
        }
        foreach (var weak in CourseRules.Contrast(desk.Theme)) column.Add(new Banner(weak, Tone.Warning));

        var checks = Panel(column);
        column = [Section(Icon.Ticked, "Completion and score")];
        Expected(column, desk);
        if (desk.Course.Assessment is { } assessment)
        {
            foreach (var id in assessment.Questions)
                if (desk.Find(id) is { } question)
                    column.Add(new Text($"Graded: {question.Title}, on {desk.Find(desk.PageOf(id)!.Value)!.Title}")
                        { FontSize = 13 });
            if (!desk.ReadOnly)
            {
                void Passing(int percent, int submissions) => Change(() => desk.SetPassing(percent, submissions));
                column.Add(new TextField(passMark, text => passMark = text, "Pass mark")
                {
                    Label = "Pass mark, percent", AccessibilityName = "Pass mark, percent", MaxLength = 3,
                    OnSubmit = _ => Passing(Percent(), assessment.MaxSubmissions),
                });
                column.Add(Buttons("pass", new ActionButton("Set the pass mark",
                    () => Passing(Percent(), assessment.MaxSubmissions), ButtonVariant.Outline)));
                column.Add(new Text("Submissions allowed") { FontSize = 13 });
                column.Add(Choice("submissions", assessment.MaxSubmissions.ToString(CultureInfo.InvariantCulture),
                    value => Passing(assessment.PassPercent, int.Parse(value, CultureInfo.InvariantCulture)),
                    ("1", "1"), ("2", "2"), ("3", "3"), ("4", "4"), ("5", "5")));
            }
        }
        else column.Add(new Text("Mark a question as graded under its Completion rules to add an assessment.") { FontSize = 13 });

        var left = new List<Blob> { checks, Panel(column) };
        var options = new List<Blob>();
        var theme = new List<Blob>();
        if (!desk.ReadOnly)
        {
            LearnerRows(options, desk);
            if (Tools.Active(DesktopModules.Appearance)) ThemeRows(theme, desk);
        }
        if (options.Count > 0)
            left.Add(Panel([Section(Icon.Eye, "Learner options"),
                Hint("What this course offers its learners. A brand kit never changes these."), .. options]));
        var side = new Column([.. left]) { Gap = 22, FlexShrink = 0 };
        var body = theme.Count == 0 ? side : Pair(side, Panel(theme));
        return Page("Course settings", () => ShowCourseSettings(false),
            launcher.Message.Length > 0 ? [new Banner(launcher.Message, Tone.Info), body] : [body]);
    }

    private int Percent() => int.TryParse(passMark, CultureInfo.InvariantCulture, out var value) ? value : -1;

    private void ThemeRows(List<Blob> column, Desk desk)
    {
        column.Add(Section(Icon.Pencil, "Appearance"));
        var kits = Tools.Active(DesktopModules.Brands);
        column.Add(Hint(kits
            ? "How the course looks to learners. Start from a brand kit, then adjust any part of it. Preview answers are kept."
            : "How the course looks to learners. Preview answers are kept."));
        if (kits)
        {
            KitRows(column, desk);
            column.Add(Heading("Adjust the look"));
            column.Add(Hint("These show what the kit filled in. Changing one affects this course only, never the kit."));
        }
        column.Add(Heading("Theme", 14));
        column.Add(Choice("colours", look.Preset, v => SetLook(look with { Preset = v }),
            ("light", "Light"), ("dark", "Dark")));
        column.Add(Heading("Typeface", 14));
        column.Add(Choice("typeface", look.Font, v => SetLook(look with { Font = v }),
            ("system", "Sans"), ("serif", "Serif"), ("mono", "Monospace")));
        column.Add(Heading("Spacing", 14));
        column.Add(Choice("spacing", look.Spacing, v => SetLook(look with { Spacing = v }),
            ("compact", "Compact"), ("normal", "Normal"), ("roomy", "Roomy")));
        var colours = CourseRules.Colours(desk.Theme);
        column.Add(Heading("Colours", 14));
        column.Add(Hint("Enter a hex value or clear a field to use the preset."));
        Blob Colour(string name, string current, string? value, Func<string?, CourseTheme> with)
        {
            var hex = Convert.ToInt32(current[1..], 16);
            var swatch = new Column
            {
                Height = 8, BorderRadius = 4, BorderWidth = 1, BorderColor = LineColor,
                BackgroundColor = Color.Rgb((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex)
            };
            return new Column(swatch,
                new TextField(value ?? "", text => look = with(text.Trim() is { Length: > 0 } t ? t : null), current)
                {
                    Label = name, AccessibilityName = $"{name} colour, currently {current}",
                    MaxLength = 7, OnSubmit = _ => SetLook(look)
                }) { Gap = 6, FlexGrow = 1, FlexBasis = 108 };
        }
        column.Add(Buttons("colour-fields",
            Colour("Accent", colours.Accent, look.Accent, v => look with { Accent = v }),
            Colour("Background", colours.Background, look.Background, v => look with { Background = v }),
            Colour("Text", colours.Text, look.Text, v => look with { Text = v })));
        column.Add(Buttons("colour-apply", new ActionButton("Apply colours", () => SetLook(look), ButtonVariant.Primary),
            new ActionButton("Preset colours", () => SetLook(look with { Accent = null, Background = null, Text = null }),
                ButtonVariant.Ghost)));
        foreach (var weak in CourseRules.Contrast(desk.Theme)) column.Add(new Banner(weak, Tone.Warning));

        LogoRows(column, desk);
        if (kits) SaveKitRows(column, desk);
    }

    private void LogoRows(List<Blob> column, Desk desk)
    {
        column.Add(Heading("Logo", 14));
        var logo = look.Logo is { } id ? desk.FindAsset(id) : null;
        column.Add(new Text(logo is null ? "No logo." : "A logo is set.") { FontSize = 13 });
        var actions = new List<Blob>
        {
            new ActionButton("Choose a logo", () => Choose("Choose a logo", "png;jpg;jpeg;webp", path => Do(() =>
            {
                var stored = desk.Import(path);
                if (stored.Node is { } asset)
                    SetLook(look with { Logo = asset, LogoAlt = Path.GetFileNameWithoutExtension(path) });
                else launcher.Say(stored.Problem ?? "");
            })), ButtonVariant.Outline),
        };
        if (logo is not null)
        {
            column.Add(new TextField(look.LogoAlt, text => look = look with { LogoAlt = text }, "What the logo says")
            {
                Label = "Logo description", AccessibilityName = "Logo description", MaxLength = 120,
                OnSubmit = _ => SetLook(look),
            });
            actions.Add(new ActionButton("Save the description", () => SetLook(look), ButtonVariant.Outline));
            actions.Add(new ActionButton("Remove the logo", () => SetLook(look with { Logo = null, LogoAlt = "" }),
                ButtonVariant.Ghost));
        }
        column.Add(Buttons("logo", [.. actions]));
    }
}
