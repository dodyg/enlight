using Enlight.Application;
using Enlight.Contracts;

namespace Enlight.Tests.AUTH05;

[NotInParallel]
public sealed class ReuseTests : HeadlessEditor
{
    [Test]
    public void Questions_are_read_and_what_cannot_be_graded_alike_is_left_out()
    {
        var csv = QuestionImport.Read("q.csv", "question,type,choice1,choice2,correct,points,topic,feedback\n"
            + "\"Pick, one\",one,A,B,2,3,Signs,Read it\nSpeed?,numeric,8,1,,,,\nBroken,one,A,,1,,,\n");
        Must(csv.Questions is [{ Correct: [1], Points: 3, Topic: "Signs" }, { Value: 8, Tolerance: 1 }]
            && csv.Skipped.Length == 1, $"{csv.Questions.Length} {string.Join(' ', csv.Skipped)}");
        var moodle = QuestionImport.Read("q.xml", """
            <quiz><question type="multichoice"><name><text>Part</text></name><questiontext><text><![CDATA[<p>Half?</p>]]></text></questiontext>
            <single>true</single><answer fraction="100"><text>Yes</text></answer><answer fraction="50"><text>Nearly</text></answer></question>
            <question type="essay"><name><text>Essay</text></name><questiontext><text>Write.</text></questiontext></question>
            <question type="truefalse"><name><text>TF</text></name><questiontext><text>Wet floors slip.</text></questiontext>
            <answer fraction="100"><text>true</text></answer><answer fraction="0"><text>false</text></answer></question></quiz>
            """);
        Must(moodle.Questions.Length == 1 && moodle.Skipped.Length == 2, string.Join(' ', moodle.Skipped));
        var qti = QuestionImport.Read("item.xml", """
            <assessmentItem xmlns="http://www.imsglobal.org/xsd/imsqti_v2p1" title="Q">
            <responseDeclaration identifier="R"><correctResponse><value>b</value></correctResponse></responseDeclaration>
            <itemBody><choiceInteraction maxChoices="1"><prompt>Which?</prompt><simpleChoice identifier="a">A</simpleChoice>
            <simpleChoice identifier="b">B</simpleChoice></choiceInteraction></itemBody>
            <responseProcessing template="http://www.imsglobal.org/question/qti_v2p1/rptemplates/match_correct"/></assessmentItem>
            """);
        Must(qti.Questions is [{ Correct: [1], Kind: ImportedKind.OneAnswer }], string.Join(' ', qti.Skipped));
        Must(QuestionImport.Read("x.xml", "<!DOCTYPE a [<!ENTITY e 'x'>]><quiz/>").Skipped.Length == 1, "No DTD.");

        Open();
        var pages = Desk.Pages.Length;
        var (written, skipped) = Desk.ImportQuestions(csv.Questions);
        Must(written.Problem is null && skipped.Length == 0, written.Problem ?? string.Join(' ', skipped));
        Must(Desk.Pages.Length == pages + 1 && Desk.Course.Assessment is { Draws: [{ Topic: "Signs" }] } assessment
            && assessment.Rules!.Weights is [{ Points: 3 }], "Graded, weighted and banked.");
        Desk.Undo();
        Must(Desk.Pages.Length == pages, "One undo.");
    }

    [Test]
    public void A_lesson_is_copied_into_another_course_with_new_identities_and_one_undo()
    {
        var folder = Directory.CreateTempSubdirectory("enlight-clip-").FullName;
        var store = new TemplateStore(folder);
        Open();
        var page = Desk.Pages[0];
        var parts = store.Keep(Desk, [Desk.Find(page.Id)!], "Lesson");
        Must(parts.Nodes.Length > 3 && parts.Nodes[0].Kind == NodeKind.Page, "The whole lesson.");
        var pages = Desk.Pages.Length;
        var pasted = store.Insert(Desk, parts, page.Id);
        Must(pasted.Problem is null && Desk.Pages.Length == pages + 1 && pasted.Node != page.Id
            && Desk.Children(pasted.Node!.Value).Length == Desk.Children(page.Id).Length, pasted.Problem ?? "Pasted.");
        Desk.Undo();
        Must(Desk.Pages.Length == pages, "One undo.");
    }
}
