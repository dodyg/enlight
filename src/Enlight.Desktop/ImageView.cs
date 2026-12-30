using System.Globalization;
using Enlight.Assets;
using Enlight.Contracts;
using Goo;
using Goo.Widgets;

// The image editor (MEDIA01): cut, turn, resize and recompress one component's picture into a new file.
internal sealed partial class Desk
{
    private const string ImageEditsFile = "image-edits.txt";

    // Which edited picture came from which, so that the original can be brought back. A note, not course content.
    private Dictionary<Guid, Guid> ImageSources()
    {
        var path = Path.Combine(Folder, ImageEditsFile);
        var made = new Dictionary<Guid, Guid>();
        if (!File.Exists(path)) return made;
        foreach (var line in File.ReadAllLines(path))
            if (line.Split(' ') is [var edited, var from] && Guid.TryParse(edited, out var e) && Guid.TryParse(from, out var f))
                made[e] = f;
        return made;
    }

    /// <summary>The picture a component shows.</summary>
    public Asset? Picture(CourseNode node) =>
        node.AssetIds.Select(FindAsset).FirstOrDefault(a => a?.MediaType.StartsWith("image/", StringComparison.Ordinal) == true);

    public Asset? OriginalOf(CourseNode node) =>
        Picture(node) is { } picture && ImageSources().TryGetValue(picture.Id, out var from) ? FindAsset(from) : null;

    public Edited EditImage(Guid component, ImageChange change)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        if (Find(component) is not { } node || Picture(node) is not { } picture) return Edited.Refused("Select an image.");
        var (image, why) = ImageEdit.Apply(Path.Combine(Folder, picture.RelativePath), change);
        if (image is null) return Edited.Refused(why!);
        var from = ImageSources().TryGetValue(picture.Id, out var first) ? first : picture.Id;
        var temporary = Directory.CreateTempSubdirectory("enlight-image-").FullName;
        try
        {
            var path = Path.Combine(temporary, $"edited.{(change.Format == "jpeg" ? "jpg" : "png")}");
            File.WriteAllBytes(path, image.Bytes);
            var stored = Import(path);
            if (stored.Node is not { } asset) return stored;
            var result = SetMediaFile(component, asset);
            if (result.Problem is null && asset != from)
                File.AppendAllLines(Path.Combine(Folder, ImageEditsFile), [$"{asset} {from}"]);
            return result;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Edited.Refused($"Not saved: {error.Message}");
        }
        finally { Directory.Delete(temporary, true); }
    }
}

internal sealed partial class Workspace
{
    private sealed class ImageWork
    {
        public Guid Node;
        public string Left = "0", Top = "0", Right = "0", Bottom = "0", Width = "0", Quality = "85";
        public int Rotate;
        public string Format = "png";
        public string Estimate = "";
    }

    private ImageWork? imaging;

    private void ImageFields(List<Blob> column, Desk desk, CourseNode node)
    {
        if (!Tools.Active(DesktopModules.Images) || desk.ReadOnly || desk.Picture(node) is not { } picture) return;
        if (imaging?.Node != node.Id)
        {
            column.Add(new ActionButton("Edit the image…", () =>
            {
                imaging = new() { Node = node.Id, Format = picture.MediaType == "image/jpeg" ? "jpeg" : "png" };
                Rebuild();
            }, ButtonVariant.Outline));
            return;
        }
        var work = imaging;
        var path = Path.Combine(desk.Folder, picture.RelativePath);
        var size = ImageEdit.Size(path);
        column.Add(Heading("Edit the image", 15));
        column.Add(Hint($"Now {size?.Width} × {size?.Height} pixels, {new FileInfo(path).Length:N0} bytes. The original is kept."));
        Blob Number(string label, string value, Action<string> set) => new TextField(value, text => { set(text); work.Estimate = ""; }, label)
            { Label = label, AccessibilityName = label, MaxLength = 5, Key = $"image-{label}" };
        column.Add(Number("Cut from the left, %", work.Left, v => work.Left = v));
        column.Add(Number("Cut from the top, %", work.Top, v => work.Top = v));
        column.Add(Number("Cut from the right, %", work.Right, v => work.Right = v));
        column.Add(Number("Cut from the bottom, %", work.Bottom, v => work.Bottom = v));
        column.Add(Number("Widest, pixels (0 for no limit)", work.Width, v => work.Width = v));
        column.Add(Hint("Turn"));
        column.Add(Choice("image-turn", work.Rotate.ToString(CultureInfo.InvariantCulture),
            v => { work.Rotate = int.Parse(v, CultureInfo.InvariantCulture); work.Estimate = ""; Rebuild(); },
            ("0", "None"), ("90", "Right"), ("180", "Half"), ("270", "Left")));
        column.Add(Hint("Save as"));
        column.Add(Choice("image-format", work.Format, v => { work.Format = v; work.Estimate = ""; Rebuild(); },
            ("png", "PNG"), ("jpeg", "JPEG")));
        if (work.Format == "jpeg") column.Add(Number("JPEG quality, 1 to 100", work.Quality, v => work.Quality = v));
        ImageChange Change()
        {
            static int Read(string text) => int.TryParse(text, CultureInfo.InvariantCulture, out var n) ? n : -1;
            return new(Read(work.Left), Read(work.Top), Read(work.Right), Read(work.Bottom), work.Rotate, Read(work.Width),
                work.Format, Read(work.Quality));
        }
        if (work.Estimate.Length > 0) column.Add(new Banner(work.Estimate, Tone.Info));
        if (node.Activity!.ModuleId == LearnerContract.HotspotsModule)
            column.Add(new Banner("Cutting or turning moves what is under the places. Check them afterwards.", Tone.Warning));
        column.Add(Buttons("image-actions",
            new ActionButton("Estimate the size", () =>
            {
                var (image, problem) = ImageEdit.Apply(path, Change());
                work.Estimate = image is null ? problem! : $"{image.Width} × {image.Height} pixels, {image.Bytes.Length:N0} bytes.";
                Rebuild();
            }, ButtonVariant.Outline),
            new ActionButton("Apply", () =>
            {
                imaging = null;
                Act(d => d.EditImage(node.Id, Change()));
            }, ButtonVariant.Primary),
            new ActionButton("Cancel", () => { imaging = null; Rebuild(); }, ButtonVariant.Ghost)));
        if (desk.OriginalOf(node) is { } original)
            column.Add(new ActionButton("Use the original again", () =>
            {
                imaging = null;
                Act(d => d.SetMediaFile(node.Id, original.Id));
            }, ButtonVariant.Outline));
    }
}
