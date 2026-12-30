using Enlight.Assets;
using Enlight.Contracts;
using SkiaSharp;

namespace Enlight.Tests.MEDIA03;

[NotInParallel]
public sealed class VideoTests : HeadlessEditor
{
    // Six seconds of frames that turn from dark to light. Nothing of the screen is read.
    private static string Made()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("enlight-video-").FullName, "made.mp4");
        using var writer = new Video.Writer(path, 320, 240, 10);
        var frame = new byte[320 * 240 * 4];
        for (var i = 0; i < 60; i++)
        {
            Array.Fill(frame, (byte)(i * 4));
            writer.Add(frame);
        }
        writer.Finish();
        return path;
    }

    [Test]
    public async Task Frames_are_written_cut_without_encoding_and_read_back()
    {
        var path = Made();
        await Assert.That(MediaLength.Of(path)!.Value).IsBetween(5.5, 6.5);
        using var early = SKBitmap.Decode(Video.Frame(path, 0.5));
        using var late = SKBitmap.Decode(Video.Frame(path, 5.5));
        await Assert.That((early.Width, early.Height)).IsEqualTo((320, 240));
        await Assert.That((int)late.GetPixel(100, 100).Red).IsGreaterThan(early.GetPixel(100, 100).Red + 100);
        var cut = Path.Combine(Path.GetDirectoryName(path)!, "cut.mp4");
        var start = Video.Trim(path, cut, 2, 4);
        await Assert.That(start).IsBetween(0d, 2d);
        await Assert.That(MediaLength.Of(cut)!.Value).IsBetween(4 - start - 0.3, 4 - start + 0.3);
        await Assert.That(() => Video.Trim(path, cut, 4, 2)).Throws<InvalidDataException>();
    }

    [Test]
    public void A_cut_video_moves_its_stops_and_keeps_its_poster_in_one_undo()
    {
        var whole = Made();
        Open();
        SelectText();
        var video = Desk.Import(whole).Node!.Value;
        var added = Desk.InsertInteractiveVideo(video, Desk.Pages[0].Id, "Film").Node!.Value;
        var poster = Desk.Import(Warehouse.Media(Path.GetFileName(Directory.GetFiles(
            Path.GetDirectoryName(Warehouse.Media("stop.mp4"))!, "*.png")[0]))).Node!.Value;
        Must(Desk.SetPoster(added, poster).Problem is null, "A poster.");
        var cut = Path.Combine(Path.GetDirectoryName(whole)!, "cut.mp4");
        var start = Video.Trim(whole, cut, 2, 4);
        var shorter = Desk.Import(cut).Node!.Value;
        Must(Desk.UseTrimmed(added, shorter, null, start, 4).Problem is null, "Cut.");
        var node = Desk.Find(added)!;
        Must(node.AssetIds.Contains(shorter) && node.AssetIds.Contains(poster) && !node.AssetIds.Contains(video), "Files.");
        Desk.Undo();
        Must(Desk.Find(added)!.AssetIds.Contains(video), "One undo brings the whole video back.");
    }
}
