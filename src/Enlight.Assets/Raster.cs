using SkiaSharp;
namespace Enlight.Assets;

public sealed record Inspection(string? Format, int Width, int Height, string? Problem)
{
    internal static Inspection Refused(string problem) => new(null, 0, 0, problem);
}


internal static class Raster
{
    private const long MaximumPixels = 50_000_000;
    internal static Inspection InspectRaster(ReadOnlyMemory<byte> bytes, string format)
    {
        using var data = SKData.CreateCopy(bytes.Span);
        using var codec = SKCodec.Create(data);
        if (codec is null || codec.Info.Width <= 0 || codec.Info.Height <= 0)
        {
            return Inspection.Refused("The image cannot be read.");
        }

        var (width, height) = (codec.Info.Width, codec.Info.Height);
        if ((long)width * height > MaximumPixels)
        {
            return Inspection.Refused("The image has too many pixels.");
        }

        // Decoding everything finds a truncated or damaged file now instead of at export.
        using var bitmap = new SKBitmap(new SKImageInfo(width, height));
        return codec.GetPixels(bitmap.Info, bitmap.GetPixels()) == SKCodecResult.Success
            ? new(format, width, height, null)
            : Inspection.Refused("The image is incomplete or damaged.");
    }
}
