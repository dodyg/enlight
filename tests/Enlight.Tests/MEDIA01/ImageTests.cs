using Enlight.Assets;

namespace Enlight.Tests.MEDIA01;

[NotInParallel]
public sealed class ImageTests : HeadlessEditor
{
    [Test]
    public void An_edit_makes_a_new_file_for_one_component_and_can_be_undone()
    {
        Open(height: 2000);
        var asset = Desk.Import(Warehouse.Media("crossing.png")).Node!.Value;
        SelectText();
        var first = Desk.InsertHotspots(asset, Desk.Children(Block.Id)[0].Id, "One").Node!.Value;
        var second = Desk.InsertHotspots(asset, first, "Two").Node!.Value;
        var (width, height) = ImageEdit.Size(Path.Combine(Desk.Folder, Desk.FindAsset(asset)!.RelativePath))!.Value;

        var result = Desk.EditImage(first, new(10, 0, 40, 0, 90, 0, "jpeg", 80));
        Must(result.Problem is null, result.Problem ?? "");
        var edited = Desk.Picture(Desk.Find(first)!)!;
        var size = ImageEdit.Size(Path.Combine(Desk.Folder, edited.RelativePath))!.Value;
        Must(edited.Id != asset && edited.MediaType == "image/jpeg", edited.MediaType);
        Must(size == (height, width - width * 10 / 100 - width * 40 / 100), $"{size} from {width}x{height}");
        Must(Desk.Picture(Desk.Find(second)!)!.Id == asset, "The other use keeps the original.");

        var again = Desk.EditImage(first, new(0, 0, 0, 0, 0, 20, "png", 85));
        Must(again.Problem is null && Desk.OriginalOf(Desk.Find(first)!)!.Id == asset, "An edit of an edit goes back to the first.");
        Must(Desk.EditImage(first, new(60, 0, 60, 0, 0, 0, "png", 85)).Problem is not null, "Cutting everything is refused.");
    }
}
