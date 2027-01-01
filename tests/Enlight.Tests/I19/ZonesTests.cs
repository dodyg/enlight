using Enlight.Contracts;
using Microsoft.Playwright;

namespace Enlight.Tests.I19;

[NotInParallel]
public sealed class ZonesTests : InteractionEditor
{
    [Test]
    public async Task Author_play_and_resume()
    {
        var (course, id) = Author(LearnerContract.ZonesModule);
        await using var browser = await L02.Browser.Open(360);
        await browser.Start(course);
        var page = browser.Page;
        page.SetDefaultTimeout(4000);
        Must(!(await browser.State()).CompletedActivities.Contains(id), "Viewing alone does not complete the activity.");
        await page.GetByLabel("Destination for Helmet").SelectOptionAsync(new SelectOptionValue { Label = "Carry" });
        await page.GetByLabel("Destination for Hammer").SelectOptionAsync(new SelectOptionValue { Label = "Carry" });
        Must(!(await browser.State()).CompletedActivities.Contains(id), "Wrong placement allows retry.");
        await Resume(browser, course);
        await Assertions.Expect(page.GetByLabel("Destination for Hammer")).ToHaveValueAsync("1");
        await page.Locator(".enl-drag-item").First.DragToAsync(page.Locator(".enl-dropzone").Filter(new() { HasText = "Wear" }));
        Must((await browser.State()).CompletedActivities.Contains(id), "Complete the interaction.");
        await Assert.That(browser.Errors).IsEmpty();
    }
}
