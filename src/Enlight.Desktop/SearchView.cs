using Enlight.Application;
using Goo;
using Goo.Widgets;

// The search and replace page of its module.
internal sealed partial class Workspace
{
    private bool searching;
    private string findText = "", replaceWith = "";
    private bool matchCase, lessonOnly;
    private SearchKind searchKind;
    private readonly HashSet<TextHit> passed = [];
    private (long Revision, TextHit[] Hits) search = (-1, []);
    private readonly ElementHandle findBox = new();

    private const int MostShown = 200;

    private void ShowSearch(bool open)
    {
        if (open && (!Tools.Active(DesktopModules.Search) || !Apply())) return;
        searching = open;
        passed.Clear();
        search = (-1, []);
        launcher.Say("");
        ShowPreview(!open && shown is not null ? 1 : 0);
        Reload();
        Render();
        Rebuild();
        if (open) FocusWhenShown(findBox);
        else FocusSelected();
    }

    private void Find()
    {
        passed.Clear();
        if (shown is not { } desk) return;
        search = (desk.Course.Header.Revision, CourseSearch.Find(desk.Course, findText, matchCase,
            lessonOnly ? desk.PageOf(selected) : null, searchKind, launcher.Modules.EditorModules(desk)));
        Rebuild();
    }

    // To the field that holds the occurrence, with the words selected where the field allows it.
    private void GoTo(TextHit hit)
    {
        searching = false;
        ShowPreview(1);
        if (mode == ViewMode.Preview) ChangeMode(ViewMode.Edit);
        Select(hit.Node, focus: false);
        var label = hit.Field switch { "text" => "Text", "detail" => "Disclosure text", _ => null };
        if (label == "Disclosure text") propertiesOpen = true;
        if (label is not null && shown!.Find(hit.Node)?.Activity?.SchemaVersion == Enlight.Contracts.MarkdownTextData.Schema)
        {
            var value = label == "Text" ? fields.Text : fields.Detail;
            var source = SourceOf(hit.Node, label, value);
            source.Controller.Selection = new(new TextPosition(hit.Start, default),
                new TextPosition(hit.Start + hit.Length, default));
        }
        Render();
        Rebuild();
        if (label == "Text") FocusWhenShown(primaryBox);
        else if (hit.Field == "title") FocusWhenShown(titleBox);
        else FocusSelected();
    }

    private void ReplaceChosen()
    {
        if (shown is not { } desk) return;
        var chosen = search.Hits.Where(h => !passed.Contains(h)).ToArray();
        var result = desk.ReplaceText(search.Revision, chosen, replaceWith);
        launcher.Say(result.Problem ?? $"Replaced {chosen.Length}. Undo returns them all.");
        Reload();
        Render();
        Find();
    }

    private Blob SearchPage(Desk desk)
    {
        var column = new List<Blob>();
        if (launcher.Message.Length > 0) column.Add(new Banner(launcher.Message, Tone.Info));
        column.Add(new TextField(findText, text => { findText = text; Find(); }, "Words to find")
            { Label = "Find", AccessibilityName = "Find", Handle = findBox });
        column.Add(new TextField(replaceWith, text => replaceWith = text, "Replacement")
            { Label = "Replace with", AccessibilityName = "Replace with" });
        column.Add(Buttons("search-options",
            new Checkbox(matchCase, on => { matchCase = on; Find(); }, "Match case"),
            new Checkbox(lessonOnly, on => { lessonOnly = on; Find(); }, "This lesson only")));
        column.Add(Buttons("search-kinds", [.. Enum.GetValues<SearchKind>().Select(kind =>
            (Blob)new ActionButton(kind.ToString(), () => { searchKind = kind; Find(); },
                searchKind == kind ? ButtonVariant.Primary : ButtonVariant.Ghost) { Pressed = searchKind == kind })]));
        column.Add(Hint("IDs, answer keys, settings, code and link addresses are not searched."));
        var hits = search.Hits;
        if (findText.Length > 0)
            column.Add(Heading(hits.Length == 1 ? "1 match" : $"{hits.Length} matches", 15));
        for (var i = 0; i < Math.Min(hits.Length, MostShown); i++)
        {
            var hit = hits[i];
            var number = i + 1;
            var row = new List<Blob>();
            if (!desk.ReadOnly)
                row.Add(new Checkbox(!passed.Contains(hit), on =>
                {
                    if (on) passed.Remove(hit); else passed.Add(hit);
                    Rebuild();
                }, "") { AccessibilityName = $"Replace match {number}" });
            row.Add(new Column(new Text(hit.Label) { FontSize = 12, Color = Slate },
                new Text($"{hit.Before}⟦{hit.Match}⟧{hit.After}")) { FlexBasis = 0, FlexGrow = 1, MinWidth = 0, Gap = 2 });
            row.Add(new ActionButton("Go to", () => GoTo(hit), ButtonVariant.Ghost)
                { AccessibilityName = $"Go to match {number}" });
            column.Add(new Row([.. row]) { Key = $"hit-{i}", Gap = 10, AlignItems = AlignItems.Center, FlexShrink = 0 });
        }
        if (hits.Length > MostShown)
            column.Add(Hint($"The first {MostShown} are listed. Replace includes the rest; narrow the search to see them."));
        if (!desk.ReadOnly && hits.Length > 0)
            column.Add(new ActionButton($"Replace {hits.Length - passed.Count}", ReplaceChosen, ButtonVariant.Primary)
                { Disabled = hits.Length == passed.Count, AccessibilityName = "Replace chosen" });
        return Page("Search and replace", () => ShowSearch(false), column);
    }
}
