namespace Enlight.Tests.U01;

public sealed class HelpTests
{
    [Test]
    public async Task Every_context_opens_a_readable_topic_offline()
    {
        foreach (var id in new[] { "start", "editor", "quiz", "text", "course", "preview", "modules", "media", "publish" })
            await Assert.That(new HelpGuide(id, []).Current?.Id).IsEqualTo(id);
        var book = new HelpGuide("unknown", []);
        await Assert.That(book.Current?.Id).IsEqualTo("start");
        await Assert.That(book.Results.Select(t => t.Id).Distinct().Count()).IsEqualTo(book.Results.Length);
        foreach (var topic in book.Results)
        {
            await Assert.That(topic.Steps.Length).IsGreaterThanOrEqualTo(3);
            await Assert.That(topic.Steps.All(s => s.Heading.Length > 0 && s.Body.Length > 0)).IsTrue();
        }
    }

    [Test]
    public async Task Search_uses_steps_and_aliases_and_recovers_from_no_matches()
    {
        var book = new HelpGuide("editor", []);
        book.Search("  sCoRm   Moodle ");
        await Assert.That(book.Current?.Id).IsEqualTo("publish");
        book.Search("subtitles WebVTT");
        await Assert.That(book.Current?.Id).IsEqualTo("media");
        book.Search("Ctrl+Z");
        await Assert.That(book.Results.Any(t => t.Id == "keys")).IsTrue();
        book.Choose(book.Results.Single(t => t.Id == "keys"));
        book.Search("");
        await Assert.That(book.Current?.Id).IsEqualTo("keys");
        book.Search("doesnotexist");
        await Assert.That(book.Current).IsNull();
        await Assert.That(book.Results).IsEmpty();
        book.Search(" ");
        await Assert.That(book.Current?.Id).IsEqualTo("start");
    }
}
