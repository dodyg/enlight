using Enlight.Contracts;

using Enlight.Storage;

namespace Enlight.Tests.L03;

// The preview's own engine: the published player draws in it, takes input and says what was clicked.
[NotInParallel]
public sealed class BrowserTests
{
    [Test]
    public async Task The_preview_engine_shows_the_player_and_reports_a_click()
    {
        var course = Templates.Starter("Induction");
        await using var browser = new CourseBrowser(Path.Combine(AppContext.BaseDirectory, "player"));
        byte[] frame = [];
        var frames = 0;
        var picked = new TaskCompletionSource<Guid>();
        browser.Frame += (_, _, pixels) => (frame, frames) = (pixels, frames + 1);
        browser.Picked += id => picked.TrySetResult(id);
        browser.Resize(900, 700, 1);
        browser.Show("", "", PreviewScript.Theme(course, new CourseTheme()) + ";"
            + PreviewScript.Testing(false) + ";" + PreviewScript.Show(course, course.Nodes.First(n =>
                n.Kind == Contracts.NodeKind.Page).Id));
        var deadline = Environment.TickCount64 + 20000;
        // The player draws a heading below the editor's toolbar; click down the page until a part answers.
        for (var y = 90; !picked.Task.IsCompleted && Environment.TickCount64 < deadline; y = y > 600 ? 90 : y + 40)
        {
            browser.Mark(PreviewScript.Mark(null) + PreviewScript.Normal);
            browser.Down(450, y, false, false);
            browser.Up(450, y, false, false);
            await Task.Delay(400);
        }
        var shot = Environment.GetEnvironmentVariable("ENLIGHT_SHOT");
        if (shot is not null && frame.Length > 0)
            await File.WriteAllBytesAsync(shot, [.. "P6\n900 700\n255\n"u8,
                .. frame.Chunk(4).SelectMany(p => p.Take(3))]);
        await Assert.That(browser.Problem).IsEmpty();
        await Assert.That(browser.Status).IsEqualTo(1);
        await Assert.That(picked.Task.IsCompleted).IsTrue();
        await Assert.That(course.Nodes.Select(n => n.Id)).Contains(await picked.Task);
    }
}
