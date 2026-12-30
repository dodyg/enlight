using System.Globalization;
using Goo;
using Goo.Widgets;

internal sealed partial class Workspace
{
    private enum ViewMode { Edit, Split, Preview, Focus }
    private const double SplitMinimum = 740, OutlineRoom = SplitMinimum + 210;
    private ViewMode mode = ViewMode.Split, previousMode = ViewMode.Split;
    private ViewMode? modeBeforeTransfer;
    // drawer shows the outline for a moment without changing what is saved.
    private bool pendingPreviewFocus, outlineHidden, previewRequested, drawer, detached;
    private double outlineShare = .18, editorShare = 42d / 82;

    // Narrow windows temporarily hide panes without changing the saved proportions.
    private ViewMode EffectiveMode =>
        mode == ViewMode.Split && !detached && editorWidth < SplitMinimum ? ViewMode.Edit : mode;
    private bool PreviewDocked => !detached && EffectiveMode is ViewMode.Split or ViewMode.Preview;
    private bool PreviewVisible => detached ? shown is not null : previewRequested && PreviewDocked;
    private bool OutlineDocked => !outlineHidden && EffectiveMode is ViewMode.Edit or ViewMode.Split
        && (!(PreviewDocked && EffectiveMode == ViewMode.Split) || editorWidth >= OutlineRoom);
    private bool OutlineVisible => OutlineDocked || drawer && EffectiveMode != ViewMode.Preview;
    // In Split the drawer takes the editor's place, so the preview does not move.
    private bool EditorVisible => EffectiveMode != ViewMode.Preview
        && !(OutlineVisible && !OutlineDocked && EffectiveMode == ViewMode.Split && PreviewDocked);
    // Learner testing: nothing of the author's is drawn over the course and clicks select nothing.
    private bool Testing => mode == ViewMode.Preview;

    private void ShowPreview(int visible)
    {
        previewRequested = visible != 0;
        RefreshPreviewVisibility();
    }

    private void RefreshPreviewVisibility() => SetPreviewVisible(PreviewVisible ? 1 : 0);

    private void ChangeMode(ViewMode next)
    {
        if (next == ViewMode.Focus && mode != next) previousMode = mode;
        // Full-width testing happens in the main window.
        if (next == ViewMode.Preview && detached) Detach(false);
        mode = next;
        drawer = false;
        RefreshPreviewVisibility();
        // Also brings the preview back to the author's lesson after the learner moved elsewhere.
        Render();
        Rebuild();
    }

    private void Detach(bool away)
    {
        if (away && mode == ViewMode.Preview) mode = ViewMode.Split;
        detached = DetachPreview(away ? 1 : 0) != 0;
        drawer = false;
        RefreshPreviewVisibility();
        Render();
        Rebuild();
    }

    // The detached window can be closed by its own title bar.
    private void FollowDetached()
    {
        if (detached == (PreviewDetached() != 0)) return;
        detached = !detached;
        RefreshPreviewVisibility();
        Render();
        Rebuild();
    }

    private void ReturnFromPreview()
    {
        var restore = modeBeforeTransfer ?? mode;
        modeBeforeTransfer = null;
        if (restore == ViewMode.Preview) restore = ViewMode.Edit;
        if (restore != mode) ChangeMode(restore);
        if (!OutlineDocked) drawer = true;
        Rebuild();
        FocusSelected();
    }

    private void ToggleOutline()
    {
        if (mode is ViewMode.Focus or ViewMode.Preview)
        {
            outlineHidden = false;
            ChangeMode(ViewMode.Edit);
            return;
        }
        if (EffectiveMode == ViewMode.Split && PreviewDocked && editorWidth < OutlineRoom) drawer = !drawer;
        else if (drawer) drawer = false;
        else outlineHidden = !outlineHidden;
        Rebuild();
        if (drawer) FocusSelected();
    }

    private void ResetLayout()
    {
        (outlineShare, editorShare, outlineHidden) = (.18, 42d / 82, false);
        if (detached) Detach(false);
        ChangeMode(ViewMode.Split);
    }

    // A hidden pane stays mounted, so it keeps its caret, selection, scroll position and undo history.
    private static Blob Pane(bool visible, Blob content) => new Column(content)
    {
        Display = visible ? Display.Flex : Display.None, FlexGrow = 1, MinWidth = 0, MinHeight = 0
    };

    private static readonly Style Gone = new() { Display = Display.None };

    private Blob WorkspacePanes(Desk desk)
    {
        var split = PreviewDocked && EffectiveMode == ViewMode.Split;
        var remaining = split ? SplitMinimum : 440;
        var share = Math.Clamp(editorWidth * outlineShare, 200, Math.Max(200, editorWidth - remaining));
        var left = OutlineDocked ? share : 0;
        if (OutlineVisible && !OutlineDocked)
            left = EditorVisible ? 260 : Math.Clamp(editorWidth * editorShare, 260, Math.Max(260, editorWidth - 340));
        var available = editorWidth - left;
        var editorPane = !EditorVisible ? 0 : split ? Math.Clamp(available * editorShare, 380, Math.Max(380, available - 340)) : available;

        var inner = new SplitPane
        {
            First = Pane(EditorVisible, Inspector(desk)),
            Second = new Column
            {
                Handle = canvas, FlexGrow = 1, Margin = new Edges(0, 1),
                Display = PreviewDocked ? Display.Flex : Display.None
            },
            Value = editorPane, Unit = SplitUnit.Pixels,
            MinimumFirst = split && EditorVisible ? 380 : 0, MinimumSecond = split && EditorVisible ? 340 : 0,
            AccessibilityName = "Resize editor and preview",
            DividerStyle = split && EditorVisible ? default : Gone,
            OnChange = value => { if (split && EditorVisible) editorShare = value / available; Rebuild(); },
        };
        return new SplitPane
        {
            First = Pane(OutlineVisible, Outline(desk)), Second = inner,
            Value = left, Unit = SplitUnit.Pixels,
            MinimumFirst = OutlineDocked ? 200 : 0, MinimumSecond = OutlineDocked ? remaining : 0,
            AccessibilityName = "Resize outline",
            DividerStyle = OutlineDocked ? default : Gone,
            OnChange = value => { if (OutlineDocked) outlineShare = value / editorWidth; Rebuild(); },
        };
    }

    private void LoadLayout(string path)
    {
        try
        {
            if (File.ReadAllLines(path) is [var view, var prior, var hidden, var left, var center]
                && Enum.TryParse<ViewMode>(view, out var current) && Enum.IsDefined(current)
                && Enum.TryParse<ViewMode>(prior, out var last) && Enum.IsDefined(last) && last != ViewMode.Focus
                && bool.TryParse(hidden, out var collapsed)
                && double.TryParse(left, CultureInfo.InvariantCulture, out var a) && a is > 0 and < 1
                && double.TryParse(center, CultureInfo.InvariantCulture, out var b) && b is > 0 and < 1)
                (mode, previousMode, outlineHidden, outlineShare, editorShare) = (current, last, collapsed, a, b);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private void SaveLayout(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllLines(path, [(modeBeforeTransfer ?? mode).ToString(), previousMode.ToString(),
                outlineHidden.ToString(), outlineShare.ToString(CultureInfo.InvariantCulture),
                editorShare.ToString(CultureInfo.InvariantCulture)]);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
