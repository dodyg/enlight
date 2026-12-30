using Enlight.Contracts;
using Goo;

namespace Enlight.Tests.AUTH04;

[NotInParallel]
public sealed class StatisticsTests : HeadlessEditor
{
    [Test]
    public void Words_are_counted_without_Markdown_and_practice_by_its_parts()
    {
        Open(height: 2000);
        var before = CourseStatistics.Measure(Desk)[0];
        SelectText();
        var text = Desk.Children(Block.Id)[0];
        Press(Key.Down);
        Frame();
        var fields = Desk.FieldsOf(text);
        var was = CourseStatistics.Measure(Desk)[0].Words;
        Desk.Type(Desk.Compose(text, fields with { Text = fields.Text + "\n\n## Two **wo**rds\n\n- and [three more here](https://example.com)" }).Node!);
        Must(Desk.Save(), "Saved.");
        var words = CourseStatistics.Measure(Desk)[0].Words;
        Must(words - was == 6, $"{words - was} words added.");

        Desk.InsertParts(text.Id, LearnerContract.TabsModule, "Tabs", new("One", ""), new("Two", ""));
        var after = CourseStatistics.Measure(Desk)[0];
        Must(after.PracticeSeconds - before.PracticeSeconds == 2 * CourseStatistics.PartSeconds, $"{after.PracticeSeconds}");
        Must(after.RequiredPracticeSeconds == before.RequiredPracticeSeconds, "Unrequired tabs add no required time.");

        Press(Key.K, KeyModifiers.Primary);
        Frame();
        host!.TypeText("Course statistics");
        Press(Key.Enter);
        Wait(() => workspace!.Counting);
    }
}
