using Enlight.Contracts;
using Microsoft.Playwright;

namespace Enlight.Tests.I15;

[NotInParallel]
public sealed class DownloadTests : InteractionEditor
{
    [Test]
    public async Task Author_play_and_resume()
    {
        var (course, id) = Author(LearnerContract.ResourcesModule);
        await using var browser = await L02.Browser.Open(360);
        await browser.Start(course);
        var page = browser.Page;
        page.SetDefaultTimeout(4000);
        Must(!(await browser.State()).CompletedActivities.Contains(id), "Viewing alone does not complete the activity.");
        var link = page.Locator(".enl-resources a");
        await page.RouteAsync("**/*.pdf", route => route.FulfillAsync(new() { ContentType = "application/pdf", Body = "%PDF-1.4" }));
        var file = await page.RunAndWaitForDownloadAsync(() => link.ClickAsync());
        Must(file.SuggestedFilename == "Worksheet.pdf", "Readable filename.");
        await Resume(browser, course);
        await Assertions.Expect(page.GetByText("1 of 1 downloads requested")).ToBeVisibleAsync();
        Must((await browser.State()).CompletedActivities.Contains(id), "Complete the interaction.");
        await Assert.That(browser.Errors).IsEmpty();
    }
}
