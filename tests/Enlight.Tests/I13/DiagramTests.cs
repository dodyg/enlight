using Enlight.Contracts;
using Microsoft.Playwright;

namespace Enlight.Tests.I13;

[NotInParallel]
public sealed class DiagramTests : InteractionEditor
{
    [Test]
    public async Task Author_play_and_resume()
    {
        var (course, id) = Author(LearnerContract.DiagramModule);
        await using var browser = await L02.Browser.Open(360);
        await browser.Start(course);
        var page = browser.Page;
        page.SetDefaultTimeout(4000);
        Must(!(await browser.State()).CompletedActivities.Contains(id), "Viewing alone does not complete the activity.");
        await page.Locator(".enl-graph g").First.ClickAsync();
        await Assertions.Expect(browser.Button("Input")).ToHaveAttributeAsync("aria-pressed", "true");
        await browser.Button("From Input to Process").PressAsync("Enter");
        await Resume(browser, course);
        await Assertions.Expect(browser.Button("Process")).ToHaveAttributeAsync("aria-pressed", "true");
        await browser.Button("From Process to Output").ClickAsync();
        Must((await browser.State()).CompletedActivities.Contains(id), "Complete the interaction.");
        await Assert.That(browser.Errors).IsEmpty();
    }
}
