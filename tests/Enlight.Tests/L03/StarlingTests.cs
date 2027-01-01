using Goo;

namespace Enlight.Tests.L03;

// The real preview inside the real workspace: its frames are drawn by Goo, and it answers the pointer and keys.
[NotInParallel]
public sealed class StarlingTests : HeadlessEditor
{
    private readonly StarlingPreview starling = new();
    private protected override IPreview Stage => starling;

    public override void Dispose()
    {
        base.Dispose();
        starling.Dispose();
    }

    [Test]
    public void The_workspace_shows_the_course_and_takes_keys_back()
    {
        Open();
        var picked = 0;
        var left = false;
        starling.Picked += _ => picked++;
        starling.Left += help => left |= !help;
        Wait(() => starling.Status() != 0);
        Must(starling.Status() == 1, starling.Problem);
        // Long enough for the page and the player to draw.
        var until = Environment.TickCount64 + 4000;
        while (Environment.TickCount64 < until)
        {
            Thread.Sleep(30);
            Frame();
        }
        if (Environment.GetEnvironmentVariable("ENLIGHT_SHOT") is { } shot)
        {
            host!.Capture().SavePng(shot);
        }
        Click(AccessibilityRole.Group, "Course preview. F6 returns to the outline.");
        Press(Key.F6);
        Must(left, "F6 leaves the preview.");
    }
}
