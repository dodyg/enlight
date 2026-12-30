using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Enlight.Contracts;

namespace Enlight.Application;

public enum ImportedKind { OneAnswer, SeveralAnswers, ShortAnswer, Numeric, Matching }

/// <param name="Choices">The choices, or the accepted answers, or “left = right” pairs.</param>
/// <param name="Correct">Which choices are right.</param>
public sealed record ImportedQuestion(ImportedKind Kind, string Title, string Question, string[] Choices, int[] Correct,
    double Value = 0, double Tolerance = 0, string FeedbackCorrect = "", string FeedbackIncorrect = "",
    int Points = 1, string Topic = "");

public sealed record QuestionImportResult(ImportedQuestion[] Questions, string[] Skipped);

/// <summary>
/// Questions from CSV, Moodle XML and QTI 2.x item files. What cannot be kept is named per item; a question is
/// never brought in with different grading.
/// </summary>
public static partial class QuestionImport
{
    public const string CsvColumns = "question,type,choice1…choice8,correct,points,topic,feedback";

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tags();

    private static string Plain(string? html) => html is null ? ""
        : System.Net.WebUtility.HtmlDecode(Tags().Replace(html.Replace("<br", "\n<br").Replace("</p>", "\n"), "")).Trim();

    public static QuestionImportResult Read(string fileName, string content)
    {
        if (fileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) return Csv(content);
        XDocument document;
        try
        {
            using var reader = XmlReader.Create(new StringReader(content),
                new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            document = XDocument.Load(reader);
        }
        catch (XmlException error) { return new([], [$"Not readable XML: {error.Message}"]); }
        return document.Root?.Name.LocalName switch
        {
            "quiz" => Moodle(document.Root),
            "assessmentItem" => Qti([document.Root]),
            _ => new([], ["Only Moodle XML and QTI 2.x item files are read."]),
        };
    }

    // type: one, several, short, numeric or match. correct: choice numbers from 1, separated by ;.
    private static QuestionImportResult Csv(string content)
    {
        var rows = Rows(content);
        if (rows.Count < 2) return new([], ["The file has no questions."]);
        var header = rows[0].Select(h => h.Trim().ToLowerInvariant()).ToArray();
        if (!header.Contains("question")) return new([], [$"The first line must name the columns: {CsvColumns}."]);
        var found = new List<ImportedQuestion>();
        var skipped = new List<string>();
        foreach (var (row, line) in rows.Skip(1).Select((r, i) => (r, i + 2)))
        {
            string Cell(string name) => Array.IndexOf(header, name) is >= 0 and var at && at < row.Length ? row[at].Trim() : "";
            var question = Cell("question");
            if (question.Length == 0) continue;
            var choices = Enumerable.Range(1, 8).Select(n => Cell($"choice{n}")).Where(c => c.Length > 0).ToArray();
            var right = Cell("correct").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(v => int.TryParse(v, CultureInfo.InvariantCulture, out var n) ? n - 1 : -1).Distinct().ToArray();
            var points = int.TryParse(Cell("points"), CultureInfo.InvariantCulture, out var p) && p is > 0 and <= 100 ? p : 1;
            var type = Cell("type").ToLowerInvariant();
            void Skip(string why) => skipped.Add($"Line {line}: {why}");
            var made = new ImportedQuestion(ImportedKind.OneAnswer, question, question, choices, right,
                FeedbackCorrect: Cell("feedback"), FeedbackIncorrect: Cell("feedback"), Points: points, Topic: Cell("topic"));
            if (type is "" or "one" or "several")
            {
                if (choices.Length < 2) Skip("write at least two choices.");
                else if (right.Length == 0 || right.Any(i => i < 0 || i >= choices.Length)) Skip("“correct” must name choices by number.");
                else found.Add(made with { Kind = type == "several" || right.Length > 1 ? ImportedKind.SeveralAnswers : ImportedKind.OneAnswer });
            }
            else if (type == "short" && choices.Length > 0) found.Add(made with { Kind = ImportedKind.ShortAnswer, Correct = [] });
            else if (type == "numeric" && choices.Length > 0
                && double.TryParse(choices[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                found.Add(made with
                {
                    Kind = ImportedKind.Numeric, Choices = [], Correct = [], Value = value,
                    Tolerance = choices.Length > 1 && double.TryParse(choices[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var t) ? t : 0,
                });
            else if (type == "match" && choices.Length >= 2 && choices.All(c => c.Contains('=')))
                found.Add(made with { Kind = ImportedKind.Matching, Correct = [] });
            else Skip($"the type “{type}” or its choices are not understood.");
        }
        return new([.. found], [.. skipped]);
    }

    private static List<string[]> Rows(string text)
    {
        var rows = new List<string[]>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c != '"') cell.Append(c);
                else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else quoted = false;
            }
            else if (c == '"' && cell.Length == 0) quoted = true;
            else if (c == ',') { row.Add(cell.ToString()); cell.Clear(); }
            else if (c == '\n')
            {
                row.Add(cell.ToString().TrimEnd('\r'));
                cell.Clear();
                rows.Add([.. row]);
                row.Clear();
            }
            else cell.Append(c);
        }
        if (cell.Length > 0 || row.Count > 0) { row.Add(cell.ToString()); rows.Add([.. row]); }
        return rows;
    }

    private static QuestionImportResult Moodle(XElement quiz)
    {
        var found = new List<ImportedQuestion>();
        var skipped = new List<string>();
        var topic = "";
        foreach (var item in quiz.Elements("question"))
        {
            var type = item.Attribute("type")?.Value ?? "";
            string Said(string name) => Plain(item.Element(name)?.Element("text")?.Value);
            if (type == "category") { topic = Said("category").Split('/')[^1]; continue; }
            var name = Said("name");
            var question = Said("questiontext");
            void Skip(string why) => skipped.Add($"“{(name.Length > 0 ? name : question)}”: {why}");
            if (question.Length == 0) { Skip("it has no question text."); continue; }
            if (item.Element("questiontext")?.Elements("file").Any() == true) { Skip("its pictures or files are not imported."); continue; }
            var answers = item.Elements("answer").Select(a => (
                Text: Plain(a.Element("text")?.Value),
                Fraction: double.TryParse(a.Attribute("fraction")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : 0,
                Feedback: Plain(a.Element("feedback")?.Element("text")?.Value),
                Tolerance: double.TryParse(a.Element("tolerance")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var t) ? t : 0))
                .ToArray();
            var points = double.TryParse(item.Element("defaultgrade")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var grade)
                ? (int)Math.Clamp(Math.Round(grade), 1, 100) : 1;
            var made = new ImportedQuestion(ImportedKind.OneAnswer, name.Length > 0 ? name : question, question,
                [.. answers.Select(a => a.Text)], [.. answers.Select((a, i) => (a, i)).Where(x => x.a.Fraction > 0).Select(x => x.i)],
                FeedbackCorrect: First(Said("correctfeedback"), answers.FirstOrDefault(a => a.Fraction > 0).Feedback, Said("generalfeedback")),
                FeedbackIncorrect: First(Said("incorrectfeedback"), answers.FirstOrDefault(a => a.Fraction <= 0).Feedback, Said("generalfeedback")),
                Points: points, Topic: topic);
            var partial = answers.Any(a => a.Fraction is > 0 and < 100);
            switch (type)
            {
                case "multichoice":
                    var single = item.Element("single")?.Value != "false";
                    if (single && partial) Skip("it gives part of the score to some answers, which is not supported.");
                    else if (made.Correct.Length == 0 || answers.Length is < 2 or > 8) Skip("it needs 2 to 8 answers with a right one.");
                    else found.Add(made with { Kind = single && made.Correct.Length == 1 ? ImportedKind.OneAnswer : ImportedKind.SeveralAnswers });
                    break;
                case "truefalse":
                    found.Add(made);
                    break;
                case "shortanswer":
                    if (partial) Skip("it gives part of the score to some answers, which is not supported.");
                    else if (answers.Any(a => a.Fraction > 0 && a.Text.Contains('*'))) Skip("wildcard answers are not supported.");
                    else found.Add(made with { Kind = ImportedKind.ShortAnswer, Choices = [.. answers.Where(a => a.Fraction > 0).Select(a => a.Text)], Correct = [] });
                    break;
                case "numerical":
                    var right = answers.Where(a => a.Fraction > 0).ToArray();
                    if (right.Length != 1 || partial || item.Element("units") is not null
                        || !double.TryParse(right[0].Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                        Skip("only one numeric answer without units is supported.");
                    else found.Add(made with { Kind = ImportedKind.Numeric, Choices = [], Correct = [], Value = value, Tolerance = right[0].Tolerance });
                    break;
                case "matching":
                    var pairs = item.Elements("subquestion").Select(s => (Left: Plain(s.Element("text")?.Value),
                        Right: Plain(s.Element("answer")?.Element("text")?.Value))).Where(p => p.Left.Length > 0).ToArray();
                    if (pairs.Length < 2) Skip("it needs two pairs.");
                    else found.Add(made with { Kind = ImportedKind.Matching, Choices = [.. pairs.Select(p => $"{p.Left} = {p.Right}")], Correct = [] });
                    break;
                default:
                    Skip($"the type “{type}” is not supported.");
                    break;
            }
        }
        return new([.. found], [.. skipped]);
    }

    private static string First(params string?[] said) => said.FirstOrDefault(s => !string.IsNullOrEmpty(s)) ?? "";

    // QTI 2.x: choice and text-entry items graded by the match-correct template.
    private static QuestionImportResult Qti(XElement[] items)
    {
        var found = new List<ImportedQuestion>();
        var skipped = new List<string>();
        foreach (var item in items)
        {
            IEnumerable<XElement> All(string name) => item.Descendants().Where(e => e.Name.LocalName == name);
            var title = item.Attribute("title")?.Value ?? "Question";
            void Skip(string why) => skipped.Add($"“{title}”: {why}");
            var processing = All("responseProcessing").FirstOrDefault();
            if (processing is not null && processing.Attribute("template")?.Value.EndsWith("match_correct", StringComparison.Ordinal) != true)
            {
                Skip("its grading rules are not supported.");
                continue;
            }
            var values = All("correctResponse").SelectMany(c => c.Elements()).Select(v => v.Value.Trim()).ToArray();
            var choice = All("choiceInteraction").ToArray();
            var typed = All("textEntryInteraction").ToArray();
            var body = All("itemBody").FirstOrDefault();
            if (body is null || values.Length == 0 || choice.Length + typed.Length != 1) { Skip("it needs one choice or text interaction and a correct response."); continue; }
            var prompt = All("prompt").FirstOrDefault()?.Value.Trim();
            var question = First(prompt, string.Join(" ", body.Elements().Where(e => e.Name.LocalName == "p")
                .Select(p => p.Value.Trim())).Trim(), title);
            if (typed.Length == 1)
                found.Add(new(ImportedKind.ShortAnswer, title, question, values, []));
            else
            {
                var choices = choice[0].Elements().Where(e => e.Name.LocalName == "simpleChoice").ToArray();
                var correct = choices.Select((c, i) => (Id: c.Attribute("identifier")?.Value, i))
                    .Where(x => x.Id is not null && values.Contains(x.Id)).Select(x => x.i).ToArray();
                if (choices.Length is < 2 or > 8 || correct.Length != values.Length) Skip("its choices or correct response are not supported.");
                else found.Add(new(choice[0].Attribute("maxChoices")?.Value == "1" ? ImportedKind.OneAnswer : ImportedKind.SeveralAnswers,
                    title, question, [.. choices.Select(c => c.Value.Trim())], correct));
            }
        }
        return new([.. found], [.. skipped]);
    }
}
