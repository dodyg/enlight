using SkiaSharp;

namespace Enlight.Assets;

/// <param name="Left">How much is cut from each side, in hundredths of the picture as it is.</param>
/// <param name="Rotate">0, 90, 180 or 270 degrees clockwise, after cutting.</param>
/// <param name="MaxWidth">The widest the result may be in pixels, and 0 for no limit. Nothing is made larger.</param>
/// <param name="Format">png or jpeg.</param>
public sealed record ImageChange(int Left, int Top, int Right, int Bottom, int Rotate, int MaxWidth, string Format,
    int Quality);

public sealed record EditedImage(byte[] Bytes, int Width, int Height);

/// <summary>Makes a new picture from a file. The file is left as it is (MEDIA01).</summary>
public static class ImageEdit
{
    public static (int Width, int Height)? Size(string path)
    {
        using var codec = SKCodec.Create(path);
        return codec is null ? null : (codec.Info.Width, codec.Info.Height);
    }

    /// <summary>The changed picture, or null with what is wrong.</summary>
    public static (EditedImage? Image, string? Problem) Apply(string path, ImageChange change)
    {
        if (change.Left < 0 || change.Top < 0 || change.Right < 0 || change.Bottom < 0
            || change.Left + change.Right > 95 || change.Top + change.Bottom > 95)
            return (null, "Cut from 0 to 95 hundredths across and down.");
        if (change.Rotate is not (0 or 90 or 180 or 270)) return (null, "Turn by 0, 90, 180 or 270 degrees.");
        if (change.MaxWidth is < 0 or > 10000 || change.Quality is < 1 or > 100 || change.Format is not ("png" or "jpeg"))
            return (null, "Give a width up to 10000 and a quality from 1 to 100.");
        using var source = SKBitmap.Decode(path);
        if (source is null) return (null, "The image cannot be read.");

        var (x, y) = (source.Width * change.Left / 100, source.Height * change.Top / 100);
        var width = Math.Max(1, source.Width - x - source.Width * change.Right / 100);
        var height = Math.Max(1, source.Height - y - source.Height * change.Bottom / 100);
        var turned = change.Rotate is 90 or 270;
        var (across, down) = turned ? (height, width) : (width, height);
        var scale = change.MaxWidth > 0 && across > change.MaxWidth ? change.MaxWidth / (double)across : 1;
        var (w, h) = (Math.Max(1, (int)Math.Round(across * scale)), Math.Max(1, (int)Math.Round(down * scale)));

        using var target = new SKBitmap(new SKImageInfo(w, h));
        using (var canvas = new SKCanvas(target))
        {
            // JPEG has no transparency, so what was clear is white.
            canvas.Clear(change.Format == "jpeg" ? SKColors.White : SKColors.Transparent);
            canvas.Translate(w / 2f, h / 2f);
            canvas.RotateDegrees(change.Rotate);
            var (dw, dh) = turned ? (h, w) : (w, h);
            using var image = SKImage.FromBitmap(source);
            canvas.DrawImage(image, new SKRect(x, y, x + width, y + height), new SKRect(-dw / 2f, -dh / 2f, dw / 2f, dh / 2f),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        }
        using var made = SKImage.FromBitmap(target);
        using var encoded = made.Encode(
            change.Format == "jpeg" ? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Png, change.Quality);
        return (new(encoded.ToArray(), w, h), null);
    }
}
