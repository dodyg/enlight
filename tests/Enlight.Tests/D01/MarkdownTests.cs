using System.Text;
using System.Text.Json;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Storage;
using Microsoft.Extensions.Time.Testing;

namespace Enlight.Tests.D01;

// The dialect enlight-markdown-v1, its limits, the schema 1 conversion and what a learner receives.
public sealed class MarkdownTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("enlight-markdown-").FullName;
    public void Dispose() => Directory.Delete(root, true);

    private sealed class Immediate : IUiDispatcher
    {
        public void Post(Action action) => action();
    }

    private static string Shape(IEnumerable<MarkdownNode> nodes) => string.Concat(nodes.Select(n =>
        n.Type == "text" ? n.Text : $"<{n.Type}{n.Level}{(n.Checked is { } done ? done ? "+" : "-" : "")}>"
            + (n.Text ?? "") + Shape(n.Children ?? []) + "</>"));

    [Test]
    public async Task The_dialect_reads_the_documented_syntax()
    {
        static string Of(string source) => Shape(EnlightMarkdown.Parse(source).Nodes);
        await Assert.That(Of("## Before entry\n\nWear **protective** *footwear* ~~maybe~~ `A1`.")).IsEqualTo(
            "<heading2>Before entry</><p>Wear <strong>protective</> <em>footwear</> <del>maybe</> <codeSpan>A1</>.</>");
        await Assert.That(Of("3. three\n4. four\n\n- [x] done\n- [ ] open")).IsEqualTo(
            "<ol3><li>three</><li>four</></><ul><li+> done</><li-> open</></>");
        await Assert.That(Of("> [!WARNING]\n> Follow the signs.\n\n---\n\n```\n<b> **x**\n```")).IsEqualTo(
            "<callout>warning<p>Follow the signs.</></><hr></><code><b> **x**</>");
        await Assert.That(Of("| Zone | Rule |\n| --- | --- |\n| A | Vest |")).IsEqualTo(
            "<table><row><th>Zone</><th>Rule</></><row><td>A</><td>Vest</></></>");
        await Assert.That(Of("Term\n:   Meaning")).IsEqualTo("<dl><dt>Term</><dd>Meaning</></>");
        await Assert.That(Of("A claim.[^1]\n\n[^1]: The source.")).IsEqualTo(
            "<p>A claim.<footnoteRef1></></><footnotes><footnote1><p>The source.</></></>");
        await Assert.That(Of("Unicode: café 漢字 👷 &amp;")).IsEqualTo("<p>Unicode: café 漢字 👷 &</>");
    }

    [Test]
    public async Task Html_and_unsafe_addresses_stay_inert_and_are_reported_where_they_are()
    {
        var read = EnlightMarkdown.Parse(
            "<script>alert(1)</script>\n\n[run](javascript:alert(1)) [ok](https://example.org)\n\n![chart](c.png)");
        var all = JsonSerializer.Serialize(read.Nodes);
        await Assert.That(Shape(read.Nodes)).Contains("<script>alert(1)</script>");
        await Assert.That(all).DoesNotContain("javascript:");
        await Assert.That(Shape(read.Nodes)).Contains("<link>ok</>");
        await Assert.That(read.Diagnostics.Select(d => (d.Code, d.Line)).ToArray()).IsEquivalentTo(
            new[] { ("raw-html", 1), ("unsafe-link", 3), ("unsupported-image", 5) });
        await Assert.That(read.Blocked).IsFalse();
    }

    [Test]
    public async Task Oversized_and_deeply_nested_text_is_refused_without_failing()
    {
        var long1 = EnlightMarkdown.Parse(new string('a', EnlightMarkdown.MostCharacters + 1));
        await Assert.That(long1.Diagnostics.Single().Code).IsEqualTo("too-long");
        await Assert.That(long1.Blocked).IsTrue();
        var deep = EnlightMarkdown.Parse(new string('>', 2000) + " x");
        await Assert.That(deep.Blocked).IsTrue();
        await Assert.That(deep.Diagnostics[0].Code).IsEqualTo("too-deep");
        foreach (var broken in new[] { "[", "**", "```", "|--|", "[^", "> [!", "\0\u0001", "\uD800" })
            await Assert.That(EnlightMarkdown.Parse(broken).Nodes).IsNotNull();
    }

    [Test]
    [Arguments("Two * 3 * 4 is **not** bold*.")]
    [Arguments("# not a heading\n> not a quote\n+ not a list")]
    [Arguments("- one\n- **two**\n\n1) first\n7) second\n\nLine one\n  line two")]
    [Arguments("2. a\n\ntext with [brackets](and) <tags> `ticks` _under_ ~tilde~ | pipes &amp; back\\slash")]
    [Arguments("====\n: not a definition\n\n1999. A year")]
    public async Task Converted_plain_text_reads_as_it_did(string plain)
    {
        var converted = MarkdownConversion.FromPlain(plain);
        var read = EnlightMarkdown.Parse(converted);
        await Assert.That(read.Diagnostics.Where(d => d.Code != "raw-html")).IsEmpty();
        // Every character the learner saw is still there, and nothing gained a meaning.
        var expected = plain.Replace("**not**", "not").Replace("**two**", "two").Replace("- one", "one")
            .Replace("- two", "two").Replace("1) ", "").Replace("7) ", "").Replace("2. ", "").Replace("1999. ", "");
        static string Squash(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c)));
        await Assert.That(Squash(EnlightMarkdown.VisibleText(read.Nodes))).IsEqualTo(Squash(expected));
        await Assert.That(read.Nodes.Select(n => n.Type).Except(["p", "ul", "ol"])).IsEmpty();
    }

    [Test]
    public async Task The_learner_receives_content_and_never_the_source()
    {
        var course = Templates.Blank("Induction");
        var node = course.Nodes.Single(n => n.Activity is not null);
        CourseContent With(Activity activity) => course with
        {
            Nodes = [.. course.Nodes.Select(n => n.Id == node.Id ? n with { Activity = activity } : n)],
        };
        var written = Templates.Text("**Wear** a vest. <!-- author note -->", "Why?", "Because of [traffic](https://x.test).");
        var learner = LearnerProjection.Create(With(written)).Nodes.Single(n => n.Activity is not null).Activity!;
        await Assert.That(learner.SchemaVersion).IsEqualTo(MarkdownTextData.Schema);
        var data = learner.Data.GetRawText();
        await Assert.That(data).DoesNotContain("**");
        await Assert.That(data).DoesNotContain("dialect");
        await Assert.That(data).Contains("\"type\":\"strong\"");
        await Assert.That(learner.Data.GetProperty("summary").GetString()).IsEqualTo("Why?");

        var other = written with
        {
            Payload = Encoding.UTF8.GetBytes("""{"dialect":"enlight-markdown-v9","text":"x","summary":"","detail":""}"""),
        };
        await Assert.That(() => LearnerProjection.Create(With(other))).Throws<InvalidDataException>();
        var preview = LearnerProjection.Create(With(other), placeholders: true)
            .Nodes.Single(n => n.Activity is not null).Activity!.Data.GetRawText();
        await Assert.That(preview).Contains("Not shown");
        await Assert.That(CourseRules.Check(With(other)).Select(f => f.Message).Any(m => m.Contains("v9"))).IsTrue();
        var lost = Templates.Text($"[next](enlight://lesson/{Guid.NewGuid()})");
        await Assert.That(CourseRules.Check(With(lost)).Any(f => f.Message.Contains("not in the course"))).IsTrue();
    }

    [Test]
    public async Task A_schema_1_course_opens_and_reopens_unchanged()
    {
        var course = Templates.Blank("Old");
        var old = new Activity(Templates.TextModule, 1, false, "view",
            JsonSerializer.SerializeToUtf8Bytes(new LessonText("2 * 3", "", ""), LessonJson.Default.LessonText));
        course = course with { Nodes = [.. course.Nodes.Select(n => n.Activity is null ? n : n with { Activity = old })] };
        var folder = Path.Combine(root, "old.enlight");
        Project.Create(folder, course).Dispose();
        var clock = new FakeTimeProvider();
        for (var opened = 0; opened < 2; opened++)
        {
            using var desk = Desk.Open(folder, new Reactive.Timers(clock, new Immediate()));
            var node = desk.Course.Nodes.Single(n => n.Activity is not null);
            desk.Type(Desk.Compose(node, Desk.FieldsOf(node)).Node!);
            desk.Flush();
            await Assert.That(desk.Course.Header.Revision).IsEqualTo(0L);
            await Assert.That(node.Activity!.SchemaVersion).IsEqualTo(1);
            await Assert.That(node.Activity.Payload.AsSpan().SequenceEqual(old.Payload)).IsTrue();
        }
    }
}
