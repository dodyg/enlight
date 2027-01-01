using System.Text.Json;
using System.Text.Json.Nodes;
using Enlight.Application;
using Enlight.Contracts;
using Microsoft.Playwright;
using AccessibilityRole = Goo.AccessibilityRole;

namespace Enlight.Tests.DESIGN01;

[NotInParallel]
public sealed class BrandTests : HeadlessEditor
{
    [Test]
    public void A_look_is_saved_and_given_to_a_course()
    {
        Open();
        var store = new BrandKitStore(Directory.CreateTempSubdirectory("enlight-kits-").FullName);
        Must(store.Save("  ", new(), null) is not null, "A kit needs a name.");
        var logo = Warehouse.Media("crossing.png");
        Must(store.Save("Acme", new("dark", "#e0a8f0") { Certificate = true }, logo) is null, "It is saved.");
        var kit = store.All().Single();
        Must(Desk.ApplyBrand(kit, store.LogoPath(kit)).Problem is null, "It is applied.");
        Must(Desk.Theme is { Preset: "dark", Accent: "#e0a8f0", Logo: not null, Certificate: false },
            "The look is the kit's and the certificate stays the course's.");
        foreach (var built in BrandKitStore.Gallery)
            Must(CourseRules.Contrast(built.Theme).Length == 0, $"{built.Name} is readable.");
    }

    [Test]
    public void Kits_are_drawn_and_the_one_in_use_is_marked()
    {
        Open(height: 2600);
        Must(launcher!.Brands.Save("Odd", new("light", "no colour"), null) is null, "It is saved.");
        Must(launcher.Brands.Save("Acme", new("dark", "#e0a8f0"), null) is null, "It is saved.");
        Click(AccessibilityRole.Button, "Course");
        foreach (var (shelf, preset) in new[] { ("Light kits", "light"), ("Dark kits", "dark") })
        {
            Click(AccessibilityRole.Button, $"brand kits: {shelf}");
            foreach (var kit in BrandKitStore.Gallery.Where(k => k.Theme.Preset == preset))
                Must(Has(AccessibilityRole.Button, $"Use the {kit.Name} look"), $"{kit.Name} is shown.");
        }
        Click(AccessibilityRole.Checkbox, "Show the learner's progress");
        Must(Desk.Theme.HideProgress, "Progress is hidden.");
        Click(AccessibilityRole.Button, "brand kits: Saved kits");
        Must(Has(AccessibilityRole.Button, "Use the Odd brand kit"), "A kit with a wrong colour is still drawn.");
        Click(AccessibilityRole.Button, "brand kits: Dark kits");
        Click(AccessibilityRole.Button, "Use the Library look");
        Must(Desk.Theme is { Preset: "dark", Font: "serif", Spacing: "roomy", Accent: "#e3c178" }, "It is applied.");
        Must(Desk.Theme.HideProgress, "A kit leaves the learner options alone.");
        Must(Has(AccessibilityRole.Button, "Use the Library look, in use"), "The look in use is marked.");
        if (Environment.GetEnvironmentVariable("ENLIGHT_SHOT") is { } shot) host!.Capture().SavePng(shot);
        Click(AccessibilityRole.Button, "typeface: Sans");
        Must(!Has(AccessibilityRole.Button, "Use the Library look, in use"), "An adjusted look is no longer the kit's.");
        Click(AccessibilityRole.Button, "brand kits: Saved kits");
        Click(AccessibilityRole.Button, "Use the Acme brand kit");
        Must(Has(AccessibilityRole.Button, "Use the Acme brand kit, in use"), "So is a saved kit.");
    }
}

[NotInParallel]
public sealed class CertificateTests
{
    [Test]
    public async Task A_certificate_appears_only_after_completion()
    {
        var course = Templates.Blank("Induction");
        var text = course.Nodes.First(n => n.Activity is not null);
        course = course with
        {
            Nodes = [.. course.Nodes.Select(n => n.Id == text.Id
                ? n with { Activity = n.Activity! with { Required = true, Trigger = "acknowledge" } } : n)],
        };
        var json = JsonNode.Parse(JsonSerializer.SerializeToUtf8Bytes(
            LearnerProjection.Create(course), LearnerJson.Default.LearnerCourse))!.AsObject();
        await using var browser = await L02.Browser.Open();
        await browser.Start(json);
        await browser.Page.EvaluateAsync("async t => { const { themeFrom } = await import('./dist/theme.js'); window.player.setTheme(themeFrom(t)); }",
            PlayerTheme.Json(course, new() { Certificate = true, CertificateNote = "Issued by Acme" }));
        var certificate = browser.Page.Locator(".enl-certificate");
        await Assertions.Expect(certificate).ToBeHiddenAsync();
        await browser.Page.GetByRole(AriaRole.Button, new() { Name = "Mark as done" }).ClickAsync();
        await Assertions.Expect(certificate).ToBeVisibleAsync();
        await browser.Page.GetByLabel("Your name").FillAsync("Sam");
        await Assertions.Expect(certificate).ToContainTextAsync("Sam");
        await Assertions.Expect(certificate).ToContainTextAsync("Issued by Acme");
    }
}
