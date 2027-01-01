using Enlight.Contracts;
using Microsoft.Playwright;

namespace Enlight.Tests.I21;

[NotInParallel]
public sealed class SequenceTests : InteractionEditor
{
    [Test]
    public async Task Author_play_and_resume()
    {
        var (course, id) = Author(LearnerContract.SequenceModule);
        await using var browser = await L02.Browser.Open(360);
        await browser.Start(course);
        var page = browser.Page;
        page.SetDefaultTimeout(4000);
        Must(!(await browser.State()).CompletedActivities.Contains(id), "Viewing alone does not complete the activity.");
        await Assertions.Expect(page.Locator(".enl-steps li").First).ToContainTextAsync("Second action");
        await browser.Button("Move First action up").PressAsync("Enter");
        await Resume(browser, course);
        await Assertions.Expect(page.Locator(".enl-steps li").First).ToContainTextAsync("First action");
        Must((await browser.State()).CompletedActivities.Contains(id), "Complete the interaction.");
        await Assert.That(browser.Errors).IsEmpty();
    }
}
