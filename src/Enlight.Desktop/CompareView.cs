using Goo;
using Goo.Widgets;

// Phone, tablet and desktop widths of one revision side by side (QA03). Each is a learner of its own.
internal sealed partial class Workspace
{
    private static readonly (int Width, string Name)[] Screens = [(360, "Phone"), (768, "Tablet"), (1280, "Desktop")];

    private readonly List<IPreview> comparing = [];
    private string? comparedTheme;

    internal Func<IPreview> AnotherPreview { get; set; } = () => new StarlingPreview();

    private void ShowComparison()
    {
        if (!Tools.Active(DesktopModules.Compare) || !Apply()) return;
        comparedTheme = null;
        OpenTool(new("Compare widths", _ =>
        [
            Hint("The same revision at three widths. Each keeps its own answers, so a path can be tried without changing another."),
            Choice("compare-theme", comparedTheme ?? "", value =>
            {
                comparedTheme = value.Length == 0 ? null : value;
                Render();
                Rebuild();
            }, ("", "Course theme"), ("light", "Light"), ("dark", "Dark")),
            Buttons("compare-restart", new ActionButton("Start all again", StartComparison, ButtonVariant.Outline)),
            new Row([.. comparing.Select((other, i) => (Blob)new Column(
                new Text($"{Screens[i].Name}, {Screens[i].Width} px") { FontSize = 13 },
                new Column(other.Surface()) { Height = 620, BorderWidth = 1, BorderColor = LineColor })
                { FlexGrow = Screens[i].Width, FlexBasis = 0, MinWidth = 0, Gap = 6, Key = Screens[i].Name })])
                { Gap = 14 },
        ], StopComparison));
        StartComparison();
    }

    private void StartComparison()
    {
        StopComparison();
        foreach (var (width, _) in Screens)
        {
            var other = AnotherPreview();
            other.Pin(width);
            comparing.Add(other);
        }
        Render();
        Rebuild();
    }

    private void StopComparison()
    {
        foreach (var other in comparing) (other as IDisposable)?.Dispose();
        comparing.Clear();
    }
}
