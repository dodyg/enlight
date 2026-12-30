using System.Text.Json;
using System.Text.Json.Nodes;
using Enlight.Contracts;
using Enlight.Tests.L03;
using Microsoft.Playwright;
using static Enlight.Tests.L02.Browser;

namespace Enlight.Tests.U04;

public sealed class ReviewTests
{
    [Test]
    public async Task An_unnamed_plugin_control_is_detected_until_it_has_an_accessible_name()
    {
        const string code = """
            window.enlightComponent(({root}) => {
                const button = document.createElement('button');
                root.append(button);
            });
            """;
        await using var preview = await PreviewTests.Fixture.Open(code);
        var course = Lesson();
        var node = course["nodes"]!.AsArray().First(n => n!["id"]!.GetValue<string>() == Id(14))!;
        node["activity"] = JsonNode.Parse(
            """{"moduleId":"org.example.probe","schemaVersion":1,"required":true,"trigger":"completed","data":{}}""");
        await preview.Show(course, Id(10));
        var component = preview.Player.FrameLocator($"[data-node='{Id(14)}'] iframe");
        var unnamed = component.GetByRole(AriaRole.Button, new() { Name = "", Exact = true });
        await Assertions.Expect(unnamed).ToHaveCountAsync(1);
        await unnamed.EvaluateAsync("el => el.setAttribute('aria-label','Complete checklist')");
        await Assertions.Expect(unnamed).ToHaveCountAsync(0);
        await Assertions.Expect(component.GetByRole(AriaRole.Button, new() { Name = "Complete checklist" })).ToBeVisibleAsync();
    }

    [Test]
    public async Task Review_marks_do_not_take_focus_or_change_selection()
    {
        await using var preview = await PreviewTests.Fixture.Open();
        await preview.Show(Lesson(), Id(10));
        var frame = preview.Frame();
        var button = frame.Locator(".enl-disclosure").First;
        foreach (var width in new[] { "360px", "768px", "1280px" })
        {
            await preview.Page.GetByLabel("Width").SelectOptionAsync(width);
            await button.FocusAsync();
            await frame.EvaluateAsync(PreviewScript.Review);
            await frame.EvaluateAsync(PreviewScript.Review);
            var marks = frame.Locator("#enlight-order");
            await Assertions.Expect(marks).ToHaveCountAsync(1);
            await Assertions.Expect(marks).ToContainTextAsync("R1");
            await Assertions.Expect(marks).ToContainTextAsync("T1");
            await Assertions.Expect(button).ToBeFocusedAsync();
            await button.ClickAsync();
            var source = await button.EvaluateAsync<string>("b => b.closest('[data-node]').dataset.node");
            await Assert.That(await frame.EvaluateAsync<string?>(PreviewScript.Normal)).IsEqualTo(source);
            await Assertions.Expect(marks).ToHaveCountAsync(0);
        }
        await Assert.That(preview.Errors).IsEmpty();
    }

    [Test]
    public async Task Media_review_names_the_source_until_repaired()
    {
        var course = Templates.Blank("Workshop");
        var node = course.Nodes.Single(n => n.Activity is not null);
        CourseContent Image(string alt) => course with
        {
            Nodes = [.. course.Nodes.Select(n => n != node ? n : n with
            {
                Activity = new(LearnerContract.ImageModule, 1, false, "view",
                    JsonSerializer.SerializeToUtf8Bytes(new ImageData(alt, false, ""), LessonJson.Default.ImageData))
            })]
        };
        var issue = Desk.Accessibility(Image("")).Single();
        await Assert.That((issue.Node, issue.Field)).IsEqualTo((node.Id, ReviewField.Description));
        await Assert.That(Desk.Accessibility(Image("A blocked emergency exit."))).IsEmpty();
    }
}
