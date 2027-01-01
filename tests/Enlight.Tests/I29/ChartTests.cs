using Enlight.Contracts;
using Microsoft.Playwright;

namespace Enlight.Tests.I29;

[NotInParallel]
public sealed class ChartTests : InteractionEditor
{
    [Test]
    public async Task Author_play_and_resume()
    {
        var (course, id) = Author(LearnerContract.ChartModule);
        await using var browser = await L02.Browser.Open(360);
        await browser.Start(course);
        var page = browser.Page;
        page.SetDefaultTimeout(4000);
        Must(!(await browser.State()).CompletedActivities.Contains(id), "Viewing alone does not complete the activity.");
        await browser.Button("A: 20").ClickAsync();
        await Resume(browser, course);
        await Assertions.Expect(browser.Button("A: 20")).ToHaveAttributeAsync("aria-pressed", "true");
        await page.GetByText("Data table", new() { Exact = true }).ClickAsync();
        await page.Locator(".enl-chart table button").Last.PressAsync("Enter");
        Must((await browser.State()).CompletedActivities.Contains(id), "Complete the interaction.");
        await Assert.That(browser.Errors).IsEmpty();
    }
}
