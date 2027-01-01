using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Enlight.Plugin.Hosting;
using Enlight.Publishers.Scorm12;
using Enlight.Publishers.Html5;
using Enlight.Publishers.Scorm2004;
using Enlight.Publishers.Xapi;
using Enlight.Publishing;

/// <summary>
/// Application-owned tools. They register UI actions and build targets, never course-supplied code.
/// Installed packages have a separate lifetime, trust decision and worker in ModuleDesk.CheckAsync.
/// </summary>
internal sealed class DesktopModules : IDisposable
{
    public const string Media = "org.enlight.editor.media";
    public const string Templates = "org.enlight.editor.templates";
    public const string Appearance = "org.enlight.editor.appearance";
    public const string Markdown = "org.enlight.editor.markdown";
    public const string Search = "org.enlight.editor.search";
    public const string Exchange = "org.enlight.editor.exchange";
    public const string Health = "org.enlight.editor.health";
    public const string CourseTemplates = "org.enlight.editor.coursetemplates";
    public const string History = "org.enlight.editor.history";
    public const string Banks = "org.enlight.editor.banks";
    public const string Review = "org.enlight.editor.accessibility";
    public const string Questions = "org.enlight.editor.questions";
    public const string Brands = "org.enlight.editor.brands";
    public const string Certificates = "org.enlight.editor.certificates";
    public const string Timeline = "org.enlight.editor.timeline";
    public const string Process = "org.enlight.editor.process";
    public const string Glossary = "org.enlight.editor.glossary";
    public const string Carousel = "org.enlight.editor.carousel";
    public const string Sources = "org.enlight.editor.sources";
    public const string Shared = "org.enlight.editor.shared";
    public const string Catalog = "org.enlight.editor.catalog";
    public const string Compare = "org.enlight.editor.compare";
    public const string Consistency = "org.enlight.editor.consistency";
    public const string Writing = "org.enlight.editor.writing";
    public const string Assessment = "org.enlight.editor.assessment";
    public const string Handout = "org.enlight.editor.handout";
    public const string Scenario = "org.enlight.editor.scenario";
    public const string Map = "org.enlight.editor.map";
    public const string LearnerTools = "org.enlight.editor.learner-tools";
    public const string Translation = "org.enlight.editor.translation";
    public const string Comments = "org.enlight.editor.comments";
    public const string Reports = "org.enlight.editor.reports";
    public const string Clipboard = "org.enlight.editor.clipboard";
    public const string Import = "org.enlight.editor.question-import";
    public const string Screen = "org.enlight.editor.screen";
    public const string Images = "org.enlight.editor.images";
    public const string Inspection = "org.enlight.editor.inspection";
    public const string Statistics = "org.enlight.editor.statistics";
    public const string Flashcards = "org.enlight.editor.flashcards";
    public const string Tabs = "org.enlight.editor.tabs";
    public const string Hotspots = "org.enlight.editor.hotspots";
    public const string References = "org.enlight.editor.references";
    public const string Timing = "org.enlight.editor.timing";
    public const string InteractiveVideo = "org.enlight.editor.interactivevideo";
    public const string Image = Media + ".image", Audio = Media + ".audio", Video = Media + ".video";
    public const string SaveTemplate = Templates + ".save";

    private sealed record Publisher(string Id, string Name, string Suffix, Func<PublisherContribution> Create);
    private static readonly Publisher[] Publishers =
    [
        new(Scorm12Publisher.Id, "SCORM 1.2", "scorm12", Scorm12Publisher.Create),
        new(Scorm2004Publisher.Id, "SCORM 2004 4th Edition", "scorm2004", Scorm2004Publisher.Create),
        new(Html5Publisher.Id, "Standalone HTML5", "html5", Html5Publisher.Create),
        new(Scorm2004Publisher.ThirdId, "SCORM 2004 3rd Edition", "scorm2004-3", Scorm2004Publisher.CreateThird),
        new(XapiPublishers.Xapi, "xAPI", "xapi", XapiPublishers.CreateXapi),
        new(XapiPublishers.Cmi5, "cmi5", "cmi5", XapiPublishers.CreateCmi5)
    ];

    private const string Version = "1.0.0";
    private static PluginManifest Manifest(string id, string name) =>
        new(PluginManifest.CurrentVersion, id, name, "Enlight", "MIT", Version, new(PluginApi.Current, PluginApi.Current))
        { Optional = true };

    public event Action<string>? Requested;
    public BundledPlugin[] Registry { get; }
    private readonly ModulePin[] defaults;
    private PluginHost? host;
    public Edition[] Editions { get; private set; } = [];
    public IReadOnlyList<Registered<CommandContribution>> Commands => host?.Commands ?? [];
    public bool Active(string id) => host?.Active.Contains(id) == true;

    public DesktopModules()
    {
        BundledPlugin Tool(string id, string name, params (string Id, string Label)[] commands) =>
            BundledPlugins.Define(Manifest(id, name) with
            {
                Contributes = [.. commands.Select(c => new ContributionDeclaration(ContributionKind.Command, c.Id, c.Label))]
            }, () => [.. commands.Select(c => new CommandContribution(c.Id, () => Requested?.Invoke(c.Id)))]);

        Registry =
        [
            Tool(Sources, "Asset sourcing", (Sources, "Browse asset sources")),
            Tool(Shared, "Shared libraries", (Shared, "Open shared libraries")),
            Tool(Media, "Media library", (Media, "Open media library"), (Image, "Insert image…"),
                (Audio, "Insert audio…"), (Video, "Insert video…")),
            Tool(Templates, "Block templates", (Templates, "Open block templates"), (SaveTemplate, "Save as block template")),
            Tool(Appearance, "Appearance editor", (Appearance, "Edit course appearance")),
            Tool(Search, "Search and replace", (Search, "Search and replace")),
            Tool(Exchange, "Markdown import and export", (Exchange + ".file", "Import a Markdown document"),
                (Exchange + ".folder", "Import a folder of Markdown"), (Exchange + ".export", "Export as Markdown")),
            Tool(Health, "Course Health", (Health, "Course Health")),
            Tool(Compare, "Preview comparison", (Compare, "Compare preview widths")),
            Tool(Consistency, "Editorial consistency", (Consistency, "Editorial consistency")),
            Tool(Writing, "Writing check", (Writing, "Check writing")),
            Tool(Assessment, "Assessment designer", (Assessment, "Design the assessment")),
            Tool(Handout, "PDF handout", (Handout + ".learner", "Export a learner handout (PDF)"),
                (Handout + ".instructor", "Export an instructor copy (PDF)")),
            Tool(Scenario, "Branching scenarios", (Scenario, "Insert a scenario")),
            Tool(Map, "Course map", (Map, "Course map")),
            Tool(LearnerTools, "Learner tools", (LearnerTools, "Learner tools setting")),
            Tool(Translation, "Translation", (Translation, "Translate the course")),
            Tool(Comments, "Offline review", (Comments, "Review comments")),
            Tool(Reports, "Question reporting", (Reports, "Question reporting setting")),
            Tool(Clipboard, "Copy between courses", (Clipboard + ".copy", "Copy to the course clipboard"),
                (Clipboard + ".paste", "Paste from the course clipboard")),
            Tool(Import, "Question import", (Import, "Import questions")),
            Tool(Screen, "Screen recording", (Screen, "Record the screen")),
            Tool(Images, "Image editor", (Images, "Edit the selected image")),
            Tool(Inspection, "Package inspection", (Inspection, "Inspect a package")),
            Tool(Statistics, "Course statistics", (Statistics, "Course statistics")),
            Tool(Review, "Accessibility review", (Review, "Accessibility review")),
            Tool(CourseTemplates, "Course templates", (CourseTemplates, "Save course as template")),
            Tool(History, "Version history", (History, "Version history")),
            Tool(Banks, "Question banks", (Banks, "Question banks")),
            Tool(Questions, "More question types",
                [(Questions + ".truefalse", "Insert true or false"),
                    .. ExerciseTypes.All.Select(t => ($"{Questions}.{t.Module}", $"Insert {t.Name.ToLowerInvariant()}"))]),
            Tool(Brands, "Brand kits", (Brands, "Brand kits")),
            Tool(Certificates, "Certificates", (Certificates, "Certificate settings")),
            Tool(Timeline, "Timeline", (Timeline, "Insert timeline")),
            Tool(Process, "Process steps", (Process, "Insert process steps")),
            Tool(Glossary, "Glossary", (Glossary, "Insert glossary")),
            .. InteractionTool.All.Select(t => Tool(t.Command, t.Title, (t.Command, $"Insert {t.Title.ToLowerInvariant()}"))),
            Tool(Carousel, "Carousel", (Carousel, "Insert carousel")),
            Tool(Catalog, "Course catalog", (Catalog, "Course catalog")),
            Tool(Flashcards, "Flashcards", (Flashcards, "Insert flashcards")),
            Tool(Tabs, "Tabs", (Tabs, "Insert tabs")),
            Tool(Hotspots, "Image hotspots", (Hotspots, "Insert image hotspots…")),
            Tool(Timing, "Audio and captions", (Timing, "Record narration, or stop recording")),
            Tool(InteractiveVideo, "Interactive video", (InteractiveVideo, "Insert interactive video…")),
            Tool(References, "References in text", (References, "Add picture to text…")),
            Tool(Markdown, "Markdown editing", [.. new (string, string)[]
            {
                ("heading", "Heading"), ("bold", "Bold"), ("italic", "Italic"), ("strike", "Strikethrough"),
                ("link", "Link"), ("bullets", "Bulleted list"), ("numbers", "Numbered list"), ("quote", "Quote"),
                ("code", "Code"), ("table", "Table"), ("callout", "Callout"),
            }.Select(c => ($"{Markdown}.{c.Item1}", $"Format: {c.Item2}"))]),
            .. Publishers.Select(p => BundledPlugins.Define(Manifest(p.Id, p.Name) with
            {
                Targets = [p.Name],
                Contributes = [new(ContributionKind.Publisher, p.Id, p.Name)]
            }, () => [p.Create()]))
        ];
        defaults = [.. Registry.Select(plugin => ModuleChange.Pin(new(plugin.Manifest)))];
    }

    public bool Owns(string id) => defaults.Any(pin => pin.ModuleId == id);

    // Existing courses have no pins for the features that used to be unconditional. Never write on open.
    public ModulePin[] Effective(ModulePin[] pins) =>
        [.. pins, .. defaults.Where(defaultPin => !pins.Any(p => p.ModuleId == defaultPin.ModuleId))];

    public void Refresh(ModulePin[] pins, IReadOnlyList<string> denied, bool safeMode = false)
    {
        Dispose();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var available = Registry.Select(p => new AvailableModule(p.Manifest)).ToArray();
        var resolution = ModuleResolver.Resolve(Effective(pins).Where(p => Owns(p.ModuleId)), available,
            denied: denied.ToHashSet(StringComparer.Ordinal), safeMode: safeMode);
        // Only the statically compiled, synchronous factories above can run here.
        host = CourseModules.StartAsync(new(safeMode ? OpenMode.Safe : OpenMode.Trusted, resolution, []), Registry).GetAwaiter().GetResult();
        Editions = [.. host.Of<PublisherContribution>().Select(p =>
            new Edition(p.Contribution, Version, p.Declaration.Title, Publishers.Single(x => x.Id == p.ModuleId).Suffix))];
        Started = clock.Elapsed;
    }

    /// <summary>How long the last start of the built-in modules took, all of them together.</summary>
    public TimeSpan Started { get; private set; }
    public IReadOnlyList<PluginFailure> Failures => host?.Failures ?? [];

    public void Dispose()
    {
        if (host is null) return;
        host.DisposeAsync().AsTask().GetAwaiter().GetResult();
        host = null;
        Editions = [];
    }
}
