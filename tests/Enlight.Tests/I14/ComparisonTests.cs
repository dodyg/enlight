using Enlight.Contracts;
using Microsoft.Playwright;

namespace Enlight.Tests.I14;

[NotInParallel]
public sealed class ComparisonTests : InteractionEditor
{
    [Test]
    public async Task Author_play_and_resume()
    {
        var (course, id) = Author(LearnerContract.ComparisonModule);
        await using var browser = await L02.Browser.Open(360);
        await browser.Start(course);
        var page = browser.Page;
        page.SetDefaultTimeout(4000);
        Must(!(await browser.State()).CompletedActivities.Contains(id), "Viewing alone does not complete the activity.");
        var slider = page.GetByRole(AriaRole.Slider, new() { Name = "Compare images" });
        await slider.PressAsync("ArrowRight");
        await Resume(browser, course);
        await Assertions.Expect(slider).ToHaveValueAsync("51");
        var bounds = (await page.Locator(".enl-compare-stack").BoundingBoxAsync())!;
        await page.Mouse.MoveAsync(bounds.X + bounds.Width / 2, bounds.Y + 2);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(bounds.X + bounds.Width / 4, bounds.Y + 2);
        await page.Mouse.UpAsync();
        Must(Math.Abs(int.Parse(await slider.InputValueAsync()) - 25) <= 1, "Drag the divider.");
        Must((await browser.State()).CompletedActivities.Contains(id), "Complete the interaction.");
        await Assert.That(browser.Errors).IsEmpty();
    }
}
