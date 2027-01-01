using System.Globalization;
using Enlight.Contracts;
using Goo;
using Goo.Widgets;

/// <summary>Image hotspots: the module that inserts them, and their inspector.</summary>
internal sealed partial class Workspace
{
    private const float PictureWidth = 360;
    // The place that a click on the picture moves.
    private int placing;
    private (Guid Asset, ImageSource Source)? marked;

    private void InsertHotspotImage() => Choose("Choose the image to mark", "png;jpg;jpeg;webp", path => Act(desk =>
    {
        var stored = desk.Import(path);
        return stored.Node is { } asset
            ? desk.InsertHotspots(asset, selected, Path.GetFileNameWithoutExtension(path)) : stored;
    }));

    private void SpotFields(List<Blob> column, Desk desk, CourseNode node)
    {
        var spots = fields.Spots ?? [];
        placing = Math.Clamp(placing, 0, Math.Max(0, spots.Length - 1));
        void Restructure(IEnumerable<Hotspot> next)
        {
            Type(fields with { Spots = [.. next] });
            Rebuild();
        }
        void Set(int at, Func<Hotspot, Hotspot> change)
        {
            var next = (fields.Spots ?? []).ToArray();
            next[at] = change(next[at]);
            Type(fields with { Spots = next });
        }
        if (Picture(desk, node) is { } picture)
        {
            var height = PictureWidth * picture.Height / Math.Max(1, picture.Width);
            column.Add(Hint($"Click the picture to move place {placing + 1}. The preview shows every marker."));
            column.Add(new Column(new Image(picture) { Width = PictureWidth, Height = height })
            {
                Width = PictureWidth, Height = height, FlexShrink = 0,
                AccessibilityName = "Place on the picture", AccessibilityRole = AccessibilityRole.Group,
                OnPointerDown = e =>
                {
                    double Part(double at, double of) => Math.Round(Math.Clamp(at * 100 / of, 0, 100), 1);
                    var (x, y) = (Part(e.Position.X, PictureWidth), Part(e.Position.Y, height));
                    Set(placing, s => s with { X = x, Y = y });
                    Submit();
                    Rebuild();
                },
            });
        }
        for (var i = 0; i < spots.Length; i++)
        {
            var at = i;
            var number = at + 1;
            TextField Field(string label, string value, Action<string> typed) => new(value, typed, label)
            {
                Key = $"spot-{node.Id}-{at}-{label}", Label = $"Place {number} {label}",
                AccessibilityName = $"Place {number} {label}", OnSubmit = _ => Submit(),
            };
            void Number(string text, Func<Hotspot, double, Hotspot> change)
            {
                if (double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out var value) && value is >= 0 and <= 100)
                    Set(at, s => change(s, value));
            }
            column.Add(Field("name", spots[at].Title, text => Set(at, s => s with { Title = text })));
            column.Add(new TextArea(spots[at].Body, text => Set(at, s => s with { Body = text }), "Text")
                { Key = $"spot-{node.Id}-{at}-body", Label = $"Place {number} text", AccessibilityName = $"Place {number} text" });
            column.Add(new Row(
                Field("across %", spots[at].X.ToString(CultureInfo.CurrentCulture), text => Number(text, (s, v) => s with { X = v })),
                Field("down %", spots[at].Y.ToString(CultureInfo.CurrentCulture), text => Number(text, (s, v) => s with { Y = v })))
                { Gap = 8, FlexShrink = 0 });
            var actions = new List<Blob>
            {
                new ActionButton(at == placing ? "Placing by click" : "Place by click", () => { placing = at; Rebuild(); },
                    at == placing ? ButtonVariant.Primary : ButtonVariant.Outline)
                    { AccessibilityName = $"Place number {number} by clicking" },
            };
            if (spots.Length > 1)
                actions.Add(new ActionButton("Remove", () => Restructure(fields.Spots!.Where((_, j) => j != at)),
                    ButtonVariant.Ghost) { AccessibilityName = $"Remove place {number}" });
            column.Add(Buttons($"spot-actions-{at}", [.. actions]));
        }
        if (spots.Length < 30)
            column.Add(new ActionButton("Add a place", () =>
            {
                placing = spots.Length;
                Restructure([.. fields.Spots ?? [], new($"Place {spots.Length + 1}", "", 50, 50)]);
            }, ButtonVariant.Outline));
    }

    private ImageSource? Picture(Desk desk, CourseNode node)
    {
        if (node.AssetIds.Select(desk.FindAsset).FirstOrDefault(a => a?.MediaType.StartsWith("image/", StringComparison.Ordinal) == true)
            is not { } asset) return null;
        if (marked is { } held && held.Asset == asset.Id) return held.Source;
        try
        {
            using var file = File.OpenRead(Path.Combine(desk.Folder, asset.RelativePath));
            marked = (asset.Id, ImageSource.FromStream(file));
            return marked.Value.Source;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }
}
