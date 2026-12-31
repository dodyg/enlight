using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using SkiaSharp;

// Only geometry reaches Skia. Never store or display source XML in the course or the player.
internal static class SourceIcons
{
    public static readonly IReadOnlyDictionary<string, string> Shapes = new Dictionary<string, string>
    {
        ["Check"] = "M2 12 L5 9 L10 14 L19 4 L22 7 L10 20 Z",
        ["Play"] = "M5 2 L22 12 L5 22 Z",
        ["Arrow"] = "M2 10 H15 L10 5 L13 2 L23 12 L13 22 L10 19 L15 14 H2 Z",
        ["Star"] = "M12 1 L15 8 L23 9 L17 15 L19 23 L12 19 L5 23 L7 15 L1 9 L9 8 Z"
    };

    public static void Render(string svg, string destination)
    {
        using var reader = XmlReader.Create(new StringReader(svg), new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 65536
        });
        var root = XElement.Load(reader);
        XNamespace ns = "http://www.w3.org/2000/svg";
        var box = ((string?)root.Attribute("viewBox") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (root.Name != ns + "svg" || box.Length != 4 || box[0] != "0" || box[1] != "0" ||
            !float.TryParse(box[2], CultureInfo.InvariantCulture, out var w) || w is not (> 0 and <= 8192) ||
            !float.TryParse(box[3], CultureInfo.InvariantCulture, out var h) || h is not (> 0 and <= 8192) ||
            root.Attributes().Any(a => !a.IsNamespaceDeclaration && a.Name != "viewBox" && a.Name != "width" && a.Name != "height") ||
            root.Elements().Count() is < 1 or > 128)
            throw new InvalidDataException("Use an SVG with a zero-origin viewBox and simple filled paths.");
        using var bitmap = new SKBitmap(512, 512);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        var scale = 512 / Math.Max(w, h);
        canvas.Translate((512 - w * scale) / 2, (512 - h * scale) / 2);
        canvas.Scale(scale);
        using var paint = new SKPaint { IsAntialias = true };
        foreach (var node in root.Elements())
        {
            var color = (string?)node.Attribute("fill") ?? "#000000";
            if (node.Name != ns + "path" || node.HasElements ||
                node.Attributes().Any(a => a.Name != "d" && a.Name != "fill") ||
                color.Length != 7 || color[0] != '#' || !SKColor.TryParse(color, out var fill) ||
                (string?)node.Attribute("d") is not { Length: > 0 and <= 8192 } commands)
                throw new InvalidDataException("Only paths with optional #RRGGBB fills are supported.");
            using var path = SKPath.ParseSvgPathData(commands);
            if (path == null || path.IsEmpty || path.Bounds.Left is not (>= -8192 and <= 8192)
                || path.Bounds.Right is not (>= -8192 and <= 8192) || path.Bounds.Top is not (>= -8192 and <= 8192)
                || path.Bounds.Bottom is not (>= -8192 and <= 8192)) throw new InvalidDataException("Invalid SVG path.");
            paint.Color = fill;
            canvas.DrawPath(path, paint);
        }
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        using var output = File.Open(destination, FileMode.CreateNew);
        png.SaveTo(output);
    }
}
