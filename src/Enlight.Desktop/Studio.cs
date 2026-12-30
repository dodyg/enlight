// Icon paths, SVG cache and result rows adapted from Larik Desktop/Look.cs (MIT).
using System.Collections.Concurrent;
using Goo;
using Goo.Widgets;

internal sealed partial class Workspace
{
    private static readonly Color Ink = Color.Rgb(24, 37, 61);
    private static readonly Color Slate = Color.Rgb(79, 96, 121);
    private static readonly Color Paper = Color.Rgb(244, 247, 252);
    private static readonly Color LineColor = Color.Rgb(218, 226, 239);
    private static readonly Color Blue = Color.Rgb(37, 83, 201);
    private static readonly Color Mist = Color.Rgb(230, 239, 255);
    private static readonly Color White = Color.Rgb(255, 255, 255);
    private enum Icon { Help, Search, Undo, Redo, Close, NewDocument, Document, Folder, Book, Outline, Eye, Bullets, Pencil, Shelf, Picture, Plus, Blocks, Sliders, Send, Fetch,
        TitleText, Bold, Italic, Strike, Link, Numbers, Quote, Code, Table, Callout,
        Article, Frame, Paragraph, Pin, Speaker, Film, PlayCircle, Ticked, Question, Rows, Grip }
    private static readonly ConcurrentDictionary<(Icon Icon, Color Tint), SvgSource> Drawn = new();
    private static string Stroke(Icon icon) => icon switch
    {
        Icon.Search => "M17 10 A7 7 0 1 1 3 10 A7 7 0 1 1 17 10 M15 15 L21 21",
        Icon.Help => "M22 12 A10 10 0 1 1 2 12 A10 10 0 1 1 22 12 M9 9 A3 3 0 1 1 13 12 L12 13 V14 M12 17 H12.01",
        Icon.Undo => "M8 4 L3 9 L8 14 M3 9 H14 A6 6 0 0 1 14 21 H9",
        Icon.Redo => "M16 4 L21 9 L16 14 M21 9 H10 A6 6 0 0 0 10 21 H15",
        Icon.Close => "M7 7 L17 17 M17 7 L7 17",
        Icon.NewDocument => "M12 21 H5 V3 H13 L18 8 V11 M13 3 V8 H18 M18 15 V21 M15 18 H21",
        Icon.Document => "M6 3 H14 L19 8 V21 H6 Z M14 3 V8 H19 M9 13 H15 M9 17 H15",
        Icon.Folder => "M3 19 V5 H9 L11 8 H21 V19 Z",
        Icon.Book => "M12 6 C10 4 6 4 3 5 V19 C6 18 10 18 12 20 C14 18 18 18 21 19 V5 C18 4 14 4 12 6 V20",
        Icon.Outline => "M3 6 H15 M8 12 H20 M13 18 H21",
        Icon.Eye => "M2 12 C5 7 8.5 5.5 12 5.5 C15.5 5.5 19 7 22 12 C19 17 15.5 18.5 12 18.5 C8.5 18.5 5 17 2 12 Z M12 9 A3 3 0 1 0 12 15 A3 3 0 1 0 12 9",
        Icon.Bullets => "M9 6 H20 M9 12 H20 M9 18 H20 M4 6 H4.01 M4 12 H4.01 M4 18 H4.01",
        Icon.Pencil => "M4 20 L5 15 L16 4 L20 8 L9 19 Z M13.5 6.5 L17.5 10.5",
        Icon.Shelf => "M4 4 V20 M9 4 V20 M14 4 V20 M17 5 L21 19",
        Icon.Picture => "M4 5 H20 V19 H4 Z M4 16 L9 11 L14 16 L17 13 L20 16 M15 9 H15.01",
        Icon.Plus => "M12 5 V19 M5 12 H19",
        Icon.Blocks => "M4 4 H10 V10 H4 Z M4 14 H10 V20 H4 Z M14 14 H20 V20 H14 Z M17 3 L21 7 L17 11 L13 7 Z",
        Icon.Sliders => "M4 8 H12 M16 8 H20 M14 6 A2 2 0 1 0 14 10 A2 2 0 1 0 14 6 M4 16 H8 M12 16 H20 M10 14 A2 2 0 1 0 10 18 A2 2 0 1 0 10 14",
        Icon.Send => "M12 15 V4 M7 9 L12 4 L17 9 M4 15 V20 H20 V15",
        Icon.Fetch => "M12 4 V15 M7 10 L12 15 L17 10 M4 15 V20 H20 V15",
        Icon.TitleText => "M6 4 V20 M18 4 V20 M6 12 H18",
        Icon.Bold => "M7 4 H13 A4 4 0 0 1 13 12 H7 Z M7 12 H14 A4 4 0 0 1 14 20 H7 Z",
        Icon.Italic => "M10 4 H18 M6 20 H14 M14 4 L10 20",
        Icon.Strike => "M16 5 H11 A3.5 3.5 0 0 0 11 12 H13 A4 4 0 0 1 13 20 H7 M4 12 H20",
        Icon.Link => "M10 14 A4 4 0 0 0 16 14 L19 11 A4 4 0 0 0 13 5 L12 6 M14 10 A4 4 0 0 0 8 10 L5 13 A4 4 0 0 0 11 19 L12 18",
        Icon.Numbers => "M10 6 H20 M10 12 H20 M10 18 H20 M4 4 L5 3.5 V8 M3.5 10.5 H6 L3.5 14 H6 M3.5 16.5 H6 L4.5 18.5 A1.5 1.5 0 1 1 3.5 21",
        Icon.Quote => "M5 6 H10 V12 A5 5 0 0 1 6 17 M5 6 V12 H10 M14 6 H19 V12 A5 5 0 0 1 15 17 M14 6 V12 H19",
        Icon.Code => "M8 7 L3 12 L8 17 M16 7 L21 12 L16 17 M13.5 5 L10.5 19",
        Icon.Table => "M3 5 H21 V19 H3 Z M3 10 H21 M3 14.5 H21 M12 10 V19",
        Icon.Callout => "M4 4 H20 V17 H11 L6 21 V17 H4 Z M12 7.5 V11.5 M12 14 H12.01",
        Icon.Article => "M4 3 H20 V21 H4 Z M8 8 H16 M8 12 H16 M8 16 H12",
        Icon.Frame => "M3 5 H21 V19 H3 Z M3 10 H21",
        Icon.Paragraph => "M4 6 H20 M4 10.5 H20 M4 15 H20 M4 19.5 H13",
        Icon.Pin => "M12 21 C8 16 5 13 5 9.5 A7 7 0 0 1 19 9.5 C19 13 16 16 12 21 Z M12 7 A2.5 2.5 0 1 0 12 12 A2.5 2.5 0 1 0 12 7",
        Icon.Speaker => "M4 9 H8 L13 5 V19 L8 15 H4 Z M16 9 A4 4 0 0 1 16 15 M18.5 6.5 A8 8 0 0 1 18.5 17.5",
        Icon.Film => "M3 6 H15 V18 H3 Z M15 10 L21 7 V17 L15 14",
        Icon.PlayCircle => "M22 12 A10 10 0 1 1 2 12 A10 10 0 1 1 22 12 M10 8 L16 12 L10 16 Z",
        Icon.Ticked => "M4 4 H20 V20 H4 Z M8 12 L11 15 L16 9",
        Icon.Question => "M22 12 A10 10 0 1 1 2 12 A10 10 0 1 1 22 12 M9 9 A3 3 0 1 1 13 12 L12 13 V14 M12 17 H12.01",
        Icon.Rows => "M3 4 H21 V9 H3 Z M3 12 H21 M3 16 H21 M3 20 H21",
        Icon.Grip => "M9 6 H9.01 M15 6 H15.01 M9 12 H9.01 M15 12 H15.01 M9 18 H9.01 M15 18 H15.01",
        _ => throw new ArgumentOutOfRangeException(nameof(icon))
    };

    private static Blob Draw(Icon icon, Color? color = null, int size = 16)
    {
        var tint = color ?? Slate;
        var source = Drawn.GetOrAdd((icon, tint), static key => SvgSource.Parse(
            $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\"><path d=\"{Stroke(key.Icon)}\" fill=\"none\" "
            + $"stroke=\"#{key.Tint.R:X2}{key.Tint.G:X2}{key.Tint.B:X2}\" stroke-width=\"1.8\" "
            + "stroke-linecap=\"round\" stroke-linejoin=\"round\"/></svg>"));
        return new Goo.Svg(source) { Width = size, Height = size, FlexShrink = 0 };
    }


    private static Text Heading(string label, int size = 18) =>
        new(label) { FontWeight = 600, FontSize = size, Color = Ink };
    private static Text Hint(string label) => new(label) { FontSize = 14, Color = Slate };
    private static Blob Space() => new Column { FlexGrow = 1 };
    private static Blob Section(Icon icon, string label) => new Row(
        new Column(Draw(icon, Blue, 20)) { BackgroundColor = Mist, BorderRadius = 9, Padding = 9 },
        Heading(label, 20)) { AlignItems = AlignItems.Center, Gap = 12, FlexShrink = 0 };
    private static Blob Panel(params IEnumerable<Blob> items) => new Column([.. items])
    {
        Padding = 24, Gap = 14, FlexShrink = 0, BorderWidth = 1, BorderColor = LineColor,
        BackgroundColor = White, BorderRadius = 14
    };

    private static Blob Nav(Icon icon, string label, Action action, ElementHandle? handle = null) =>
        new Button(action, new Row(Draw(icon, White, 17),
            new Text(label) { Color = White, FontSize = 14, FontWeight = 600 })
            { Gap = 8, AlignItems = AlignItems.Center })
        {
            Handle = handle, AccessibilityName = label, Padding = new Edges(9, 12), BorderRadius = 7,
            BackgroundColor = Ink, HoverStyle = new Style { BackgroundColor = Slate }
        };

    private static Blob Header(params Blob[] actions) => new Row([
        new Column(Draw(Icon.Book, White, 22)) { Padding = 6, BorderRadius = 8, BackgroundColor = Blue },
        new Text("Enlight") { Color = White, FontWeight = 700, FontSize = 21 },
        Space(), .. actions])
    {
        Padding = new Edges(12, 22), Gap = 8, AlignItems = AlignItems.Center, BackgroundColor = Ink, FlexWrap = FlexWrap.Wrap, FlexShrink = 0
    };

    private static Blob Pair(Blob left, Blob right) => new Row(
        new Column(left) { FlexGrow = 1, FlexBasis = 410, MinWidth = 0 },
        new Column(right) { FlexGrow = 1, FlexBasis = 410, MinWidth = 0 })
    {
        Gap = 22, FlexWrap = FlexWrap.Wrap, FlexShrink = 0
    };

    private Blob Page(string title, Action? back, params IEnumerable<Blob> content) => new Column(
        Header(HelpNav(), back == null ? Nav(Icon.Blocks, "Modules", () => ShowModules(true))
            : Nav(Icon.Close, shown == null ? "Back to courses  (Esc)" : "Back to editor  (Esc)", back)),
        new Column(new Row(new Column([Heading(title, 32), .. content])
        {
            MaxWidth = 1170, AlignSelf = AlignSelf.Stretch, FlexGrow = 1, FlexBasis = 0, MinWidth = 0, Gap = 22
        })
        {
            JustifyContent = JustifyContent.Center,
            Padding = new Edges(38, 32), FlexShrink = 0
        }) { FlexGrow = 1, OverflowY = Overflow.Scroll })
    {
        FlexGrow = 1, BackgroundColor = Paper,
        OnKeyDown = key =>
        {
            if (!key.IsComposing && key.Key == Goo.Key.F1) { OpenHelp(); return true; }
            if (back == null || key.IsComposing || key.Key != Goo.Key.Escape) return false;
            back();
            return true;
        }
    };
}
