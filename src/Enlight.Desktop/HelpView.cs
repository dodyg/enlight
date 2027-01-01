// Search and topic navigation adapted from Larik Desktop/HelpView.cs (MIT).
using Enlight.Contracts;
using Goo;
using Goo.Widgets;

internal sealed partial class Workspace
{
    private HelpGuide? guide;
    private readonly ElementHandle helpSearch = new();
    private readonly ElementHandle helpBack = new();
    private bool HelpFromEditor => shown is not null && !(managing || publishing || settling || browsing);
    private string HelpContext => managing ? "modules" : publishing ? "publish" : settling ? "course"
        : browsing ? "media" : shown is null ? "start" : "editor";

    private Blob HelpNav() => Nav(Icon.Help, "Help", OpenHelp, helpBack);

    private void OpenHelp() => OpenHelp(HelpFromEditor ? Selected?.Activity?.ModuleId switch
    {
        Templates.QuizModule or LearnerContract.MultipleResponseModule => "quiz",
        LearnerContract.ImageModule or LearnerContract.AudioModule or LearnerContract.VideoModule => "media",
        Templates.TextModule or LearnerContract.AccordionModule => "text",
        LearnerContract.TabsModule => "tabs",
        LearnerContract.FlashcardsModule => "flashcards",
        LearnerContract.TimelineModule or LearnerContract.ProcessModule => "sequences",
        var tool when LearnerContract.IsInteraction(tool) => "interactions",
        LearnerContract.CarouselModule => "carousel",
        LearnerContract.GlossaryModule => "glossary",
        LearnerContract.ScenarioModule => "scenarios",
        var exercise when ExerciseTypes.Is(exercise) => "question-types",
        LearnerContract.HotspotsModule => "hotspots",
        LearnerContract.InteractiveVideoModule => "interactive",
        _ => "editor",
    } : HelpContext);

    private void OpenHelp(string start)
    {
        if (guide is not null || palette) return;
        // Stay on the underlying screen. No submit, save or learner attempt reset on a help request.
        GuideTopic[] contributed = [];
        if (shown is { } desk)
        {
            try { contributed = launcher.Modules.Help(desk); }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                // The built-in troubleshooting guide must be available even with damaged module settings.
            }
        }
        guide = new(start, contributed);
        if (HelpFromEditor) ShowPreview(0);
        Rebuild();
        Goo.Application.Post(() => { if (guide is not null) helpSearch.Focus(); });
    }

    private void CloseHelp()
    {
        guide = null;
        if (HelpFromEditor) ShowPreview(1);
        Rebuild();
        Goo.Application.Post(() =>
        {
            if (guide is not null) return;
            if (HelpFromEditor) FocusSelected();
            else helpBack.Focus();
        });
    }

    private Blob HelpPage(HelpGuide book)
    {
        var destination = HelpContext switch
        {
            "modules" => "modules", "publish" => "publish", "course" => "course settings",
            "media" => "library", "editor" => "editor", _ => "courses"
        };
        var list = new List<Blob>();
        string? group = null;
        void Choose(GuideTopic topic)
        {
            book.Choose(topic);
            Rebuild();
        }
        foreach (var topic in book.Results)
        {
            if (book.Query.Trim().Length == 0 && group != topic.Group)
            {
                group = topic.Group;
                list.Add(new Text(group) { FontSize = 13, FontWeight = 600, Color = Slate, Margin = new Edges(10, 8) });
            }
            var active = book.Current == topic;
            list.Add(new Button(() => Choose(topic), new Text(topic.Title)
            {
                FontSize = 15, FontWeight = active ? 600 : 400, Color = active ? Blue : Ink
            })
            {
                Key = topic.Id, Padding = new Edges(9, 10), BorderRadius = 7, FlexShrink = 0,
                BackgroundColor = active ? Mist : White, HoverStyle = new Style { BackgroundColor = Mist },
                AccessibilityName = active ? $"{topic.Title}, selected" : topic.Title, AlignItems = AlignItems.Stretch
            });
        }
        bool HelpKey(Goo.KeyEvent key)
        {
            if (key.IsComposing) return false;
            if (key.Key is Goo.Key.Escape or Goo.Key.F1) { CloseHelp(); return true; }
            if (key.Modifiers.HasPrimary && key.Key == Goo.Key.F) { helpSearch.Focus(); return true; }
            return false;
        }
        // Like Larik's Kit.Search, use TextEntry because TextField consumes Escape.
        var search = new Row(Draw(Icon.Search), new TextEntry
        {
            Value = book.Query, OnChange = text => { book.Search(text); Rebuild(); },
            Handle = helpSearch, AccessibilityName = "Search help", Placeholder = "Search help",
            PlaceholderColor = Slate, Color = Ink, CaretColor = Blue, OnKeyDown = HelpKey,
            FlexGrow = 1, FlexBasis = 0, MinWidth = 0,
            OnSubmit = _ => { if (book.Results.FirstOrDefault() is { } first) Choose(first); }
        })
        {
            Padding = new Edges(9, 10), AlignItems = AlignItems.Center, Gap = 8, FlexShrink = 0,
            BorderWidth = 1, BorderColor = Slate, BorderRadius = 7, BackgroundColor = White
        };
        var sidebar = new Column(
            new Row(Draw(Icon.Book, Blue, 21), Heading("Help", 22), Space(), Hint("Ctrl+F"))
                { AlignItems = AlignItems.Center, Gap = 9, FlexShrink = 0 },
            search,
            new Column([.. list]) { Key = "topics-" + book.Query, MinHeight = 0, Gap = 2, FlexGrow = 1, FlexBasis = 0,
                OverflowY = Overflow.Scroll })
        {
            Width = 264, MinHeight = 0, FlexShrink = 0, Gap = 12, Padding = 16, BackgroundColor = White,
            BorderWidth = new Edges(0, 1, 0, 0), BorderColor = LineColor
        };
        var page = new List<Blob>();
        if (book.Current is not { } current)
        {
            page.Add(Heading("No matching topics", 24));
            page.Add(Hint("Try a shorter search, such as “quiz”, “captions” or “SCORM”."));
            page.Add(Buttons("clear", new ActionButton("Show all topics", () =>
            {
                book.Search("");
                Rebuild();
                helpSearch.Focus();
            }, ButtonVariant.Outline)));
        }
        else
        {
            var index = Array.IndexOf(book.Results, current);
            page.Add(new Text($"{current.Group}   /   {index + 1} of {book.Results.Length}")
                { FontSize = 14, FontWeight = 600, Color = Blue });
            page.Add(Heading(current.Title, 28));
            page.Add(new Text(current.Intro) { FontSize = 17, Color = Slate });
            var sections = new List<Blob>();
            var number = 0;
            foreach (var (heading, body) in current.Steps)
            {
                sections.Add(new Row(
                    new Column(new Text((++number).ToString()) { Color = Blue, FontSize = 14, FontWeight = 600 })
                        { Width = 28, Height = 28, BorderRadius = 14, BackgroundColor = Mist,
                            AlignItems = AlignItems.Center, JustifyContent = JustifyContent.Center, FlexShrink = 0 },
                    new Column(Heading(heading, 17), new Text(body) { FontSize = 16, Color = Ink })
                        { FlexGrow = 1, FlexBasis = 0, MinWidth = 0, Gap = 6 })
                    { Gap = 12, FlexShrink = 0 });
            }
            page.Add(Panel(sections));
            page.Add(new Column(new Text(current.Tip) { FontSize = 15, Color = Ink })
                { Padding = 16, BorderRadius = 10, BackgroundColor = Mist, FlexShrink = 0 });
            var links = new List<Blob>();
            if (index > 0) links.Add(new ActionButton("Previous", () => Choose(book.Results[index - 1]), ButtonVariant.Outline));
            if (index + 1 < book.Results.Length)
                links.Add(new ActionButton("Next topic", () => Choose(book.Results[index + 1]), ButtonVariant.Primary));
            if (book.Query.Length > 0)
                links.Add(new ActionButton("Show all topics", () => { book.Search(""); Rebuild(); }, ButtonVariant.Ghost));
            page.Add(Buttons("help-links", [.. links]));
        }
        var reader = new Column(new Row(new Column([.. page])
        {
            MaxWidth = 790, MinWidth = 0, FlexBasis = 0, FlexGrow = 1, Gap = 18
        }) { JustifyContent = JustifyContent.Center, FlexShrink = 0, Padding = 26 })
        {
            Key = "article-" + book.Current?.Id, BackgroundColor = Paper, OverflowY = Overflow.Scroll,
            FlexGrow = 1, FlexBasis = 0, MinWidth = 0
        };
        return new Column(Header(Nav(Icon.Close, $"Back to {destination}  (Esc)", CloseHelp)),
            new Row(sidebar, reader) { FlexGrow = 1, FlexBasis = 0, MinHeight = 0 })
        {
            FlexGrow = 1, MinHeight = 0, OnKeyDown = HelpKey, AccessibilityName = "Help"
        };
    }
}
