using Enlight.Contracts;
using Microsoft.Playwright;

namespace Enlight.Tests.I16;

[NotInParallel]
public sealed class ChecklistTests : InteractionEditor
{
    [Test]
    public async Task Author_play_and_resume()
    {
        var (course, id) = Author(LearnerContract.ChecklistModule);
        await using var browser = await L02.Browser.Open(360);
        await browser.Start(course);
        var page = browser.Page;
        page.SetDefaultTimeout(4000);
        Must(!(await browser.State()).CompletedActivities.Contains(id), "Viewing alone does not complete the activity.");
        await page.GetByLabel("First task").CheckAsync();
        await Resume(browser, course);
        await Assertions.Expect(page.GetByLabel("First task")).ToBeCheckedAsync();
        await page.GetByLabel("Second task").CheckAsync();
        Must((await browser.State()).CompletedActivities.Contains(id), "Complete the interaction.");
        await Assert.That(browser.Errors).IsEmpty();
    }
}
