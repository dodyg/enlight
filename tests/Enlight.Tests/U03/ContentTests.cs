using System.Text.Json;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Storage;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Playwright;

namespace Enlight.Tests.U03;

// Accordions, lesson groups, links, paired columns, question feedback and the progress setting.
public sealed class ContentTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("enlight-content-").FullName;
    private readonly FakeTimeProvider clock = new();
    public void Dispose() => Directory.Delete(root, true);

    private sealed class Immediate : IUiDispatcher
    {
        public void Post(Action action) => action();
    }

    private Desk Open()
    {
        var folder = Path.Combine(root, "course.enlight");
        if (!Directory.Exists(folder)) Project.Create(folder, Templates.Starter("Induction")).Dispose();
        return Desk.Open(folder, new Reactive.Timers(clock, new Immediate()));
    }

    private static CourseNode Block(Desk desk, int page) =>
        desk.Children(desk.Children(desk.Pages[page].Id)[0].Id)[0];

    private static void Write(Desk desk, Guid id, Func<Fields, Fields> change)
    {
        var node = desk.Find(id)!;
        var (composed, problem) = Desk.Compose(node, change(Desk.FieldsOf(node)));
        if (composed is null) throw new InvalidOperationException(problem);
        desk.Type(composed);
        desk.Flush();
    }

    private static string Json(CourseContent course) =>
        JsonSerializer.Serialize(course, ProjectJson.Default.CourseContent);

    [Test]
    public async Task Groups_accordions_links_and_columns_are_edited_and_survive_reopening()
    {
        Guid group, accordion, block, linked;
        using (var desk = Open())
        {
            // A course that uses none of the new things is written as before.
            await Assert.That(Json(desk.Course)).DoesNotContain("paired");
            var (first, second) = (desk.Pages[0].Id, desk.Pages[1].Id);

            group = desk.Insert(Insertable.Group, first).Node!.Value;
            await Assert.That(desk.Children(group).Single().Kind).IsEqualTo(NodeKind.Page);
            await Assert.That(desk.MoveToGroup(second, group).Problem).IsNull();
            await Assert.That(desk.Find(second)!.ParentId).IsEqualTo(group);
            await Assert.That(desk.Pages.Length).IsEqualTo(3);
            var added = desk.Insert(Insertable.Page, group).Node!.Value;
            await Assert.That(desk.Find(added)!.ParentId).IsEqualTo(group);
            await Assert.That(desk.MoveToGroup(group, group).Problem).IsNotNull();
            await Assert.That(desk.MoveToGroup(added, desk.Course.Header.Id).Problem).IsNull();

            block = Block(desk, 0).Id;
            accordion = desk.Insert(Insertable.Accordion, block).Node!.Value;
            await Assert.That(Desk.Compose(desk.Find(accordion)!,
                Desk.FieldsOf(desk.Find(accordion)!) with { Sections = [new(" ", "x")] }).Problem).IsNotNull();
            Write(desk, accordion, f => f with { Sections = [new("Boots", "Steel toes."), new("Vest", "Bright.")] });
            await Assert.That(desk.SetCompletion(accordion, true, "open").Problem).IsNull();

            await Assert.That(desk.SetPaired(block, true).Problem).IsNull();
            await Assert.That(desk.SetPaired(first, true).Problem).IsNotNull();
            var copy = desk.Duplicate(block).Node!.Value;
            await Assert.That(desk.Find(copy)!.Paired).IsTrue();
            await Assert.That(desk.Shift(copy, 1).Problem).IsNull();
            await Assert.That(desk.Find(copy)!.Paired).IsTrue();
            var store = new TemplateStore(Path.Combine(root, "templates"));
            var template = store.Save(desk, block, "Pair");
            await Assert.That(store.List("Boots").Single().Nodes[0].Paired).IsTrue();
            var placed = store.Insert(desk, template, block).Node!.Value;
            await Assert.That(desk.Find(placed)!.Paired).IsTrue();

            linked = desk.Find(second)!.Id;
            await Assert.That(desk.SetLink(block, linked, true).Problem).IsNull();
            await Assert.That(desk.SetLink(block, group, true).Problem).IsNotNull();
            await Assert.That(desk.Delete(linked).Problem).IsNotNull();
        }

        using var again = Open();
        await Assert.That(again.Find(group)!.Kind).IsEqualTo(NodeKind.Group);
        await Assert.That(again.Find(block)!.Paired).IsTrue();
        await Assert.That(again.Find(block)!.Links.Single()).IsEqualTo(linked);
        await Assert.That(Desk.FieldsOf(again.Find(accordion)!).Sections!.Select(s => s.Title))
            .IsEquivalentTo(new[] { "Boots", "Vest" });
        await Assert.That(again.Findings).IsEmpty();
        await Assert.That(again.SetLink(block, linked, false).Problem).IsNull();
        await Assert.That(again.Find(block)!.Links).IsEmpty();
    }

    [Test]
    public async Task The_preview_shows_columns_feedback_links_groups_and_can_hide_progress()
    {
        using var desk = Open();
        var first = desk.Pages[0].Id;
        var block = Block(desk, 0).Id;
        desk.Insert(Insertable.Accordion, block);
        var question = desk.Insert(Insertable.Question, block).Node!.Value;
        Write(desk, question, f => f with { FeedbackCorrect = "Boots protect <toes>.", FeedbackIncorrect = "Look again." });
        desk.SetPaired(block, true);
        var second = desk.Pages[1];
        desk.SetLink(block, second.Id, true);
        var group = desk.Insert(Insertable.Group, first).Node!.Value;
        Write(desk, group, f => f with { Title = "Later lessons" });

        await using var preview = await L03.PreviewTests.Fixture.Open();
        await preview.Page.SetViewportSizeAsync(1280, 900);
        await preview.Page.EvaluateAsync(PreviewScript.Show(desk.Course, first));
        await preview.Until("window.enlightPreview.ready");
        var player = preview.Player;
        var paired = player.Locator(".enl-paired").First;
        await Assertions.Expect(paired.Locator(":scope > div")).ToHaveCountAsync(3);
        var left = await paired.Locator(".enl-component").Nth(0).BoundingBoxAsync();
        var right = await paired.Locator(".enl-component").Nth(1).BoundingBoxAsync();
        await Assert.That(right!.X).IsGreaterThan(left!.X + left.Width - 1);
        await preview.Page.GetByLabel("Width").SelectOptionAsync("360px");
        await Assert.That(async () =>
        {
            var (a, b) = (await paired.Locator(".enl-component").Nth(0).BoundingBoxAsync(),
                await paired.Locator(".enl-component").Nth(1).BoundingBoxAsync());
            return b!.Y >= a!.Y + a.Height - 1;
        }).Eventually(x => x.IsTrue(), TimeSpan.FromSeconds(5));
        await preview.Page.GetByLabel("Width").SelectOptionAsync("100%");

        await player.GetByLabel("First choice").CheckAsync();
        await player.GetByRole(AriaRole.Button, new() { Name = "Check answer" }).ClickAsync();
        await Assertions.Expect(player.Locator(".enl-feedback").First).ToHaveTextAsync("Correct. Boots protect <toes>.");
        await Assertions.Expect(player.GetByRole(AriaRole.Button, new() { Name = $"Go to {second.Title}" }))
            .ToHaveCountAsync(1);
        await Assertions.Expect(player.Locator(".enl-group")).ToHaveTextAsync(["Later lessons"]);

        var progress = player.Locator(".enl-progress");
        await Assertions.Expect(progress).ToBeVisibleAsync();
        await preview.Page.EvaluateAsync(PreviewScript.Theme(desk.Course, new(HideProgress: true)));
        await Assertions.Expect(progress).ToBeHiddenAsync();
        await Assert.That(preview.Errors).IsEmpty();
    }

    [Test]
    public async Task Choices_are_edited_one_by_one_with_their_own_correct_mark()
    {
        using var desk = Open();
        var question = desk.Insert(Insertable.Question, Block(desk, 0).Id).Node!.Value;

        // A choice left empty is not kept, and the correct mark stays with its text.
        Write(desk, question, f => f with { Answers = [new("Hat"), new(""), new("  Boots, steel toed  ", true)] });
        var kept = Desk.FieldsOf(desk.Find(question)!).Answers!;
        await Assert.That(kept).IsEquivalentTo(new Answer[] { new("Hat"), new("Boots, steel toed", true) });

        var node = desk.Find(question)!;
        string? Problem(params Answer[] answers) => Desk.Compose(node, Desk.FieldsOf(node) with { Answers = answers }).Problem;
        await Assert.That(Problem(new("Hat"), new("Boots"))).IsEqualTo("Mark the one correct choice.");
        await Assert.That(Problem(new("Hat", true), new(""))).IsEqualTo("Enter at least two choices.");
        await Assert.That(Problem(new("Hat"), new("Boots"), new(" ", true))).IsEqualTo("Give every correct choice some text.");
    }

    [Test]
    public async Task A_click_in_the_preview_names_the_part_and_links_name_nothing()
    {
        using var desk = Open();
        var first = desk.Pages[0].Id;
        var article = desk.Children(first)[0].Id;
        var block = Block(desk, 0).Id;
        var component = desk.Children(block)[0].Id;
        desk.SetLink(block, desk.Pages[1].Id, true);

        await using var preview = await L03.PreviewTests.Fixture.Open();
        await preview.Page.EvaluateAsync(PreviewScript.Show(desk.Course, first));
        await preview.Until("window.enlightPreview.ready");
        var player = preview.Player;
        Task<string?> Picked() => preview.Frame().EvaluateAsync<string?>(PreviewScript.Pick);
        await Assert.That(await Picked()).IsNull();

        await player.Locator($"[data-node='{component}'] p").First.ClickAsync();
        await Assert.That(await Picked()).IsEqualTo(component.ToString());
        await Assert.That(await Picked()).IsNull();
        await player.Locator("h2").ClickAsync();
        await Assert.That(await Picked()).IsEqualTo(first.ToString());
        // The article and block have no words of their own here, so their edges are clicked.
        await player.Locator($"[data-part='{block}']").DispatchEventAsync("click");
        await Assert.That(await Picked()).IsEqualTo(block.ToString());
        await player.Locator($"[data-part='{article}']").DispatchEventAsync("click");
        await Assert.That(await Picked()).IsEqualTo(article.ToString());

        await player.GetByRole(AriaRole.Button, new() { Name = $"Go to {desk.Pages[1].Title}" }).ClickAsync();
        await Assert.That(await Picked()).IsNull();
        await Assert.That(preview.Errors).IsEmpty();
    }
}
