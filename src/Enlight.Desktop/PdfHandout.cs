using System.Text;
using System.Text.Json;
using Enlight.Application;
using Enlight.Contracts;
using SkiaSharp;

/// <summary>
/// A printable handout of the course. A learner's copy holds no answer keys; an instructor's copy is marked as
/// one on every page. What cannot be printed, such as a video, is described in place.
/// </summary>
internal sealed class PdfHandout : IDisposable
{
    // A4 in points, with margins.
    private const float Width = 595, Height = 842, Margin = 56;

    private readonly SKDocument document;
    private readonly SKTypeface plain = SKTypeface.FromFamilyName("Segoe UI") ?? SKTypeface.Default;
    private readonly SKTypeface bold = SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold) ?? SKTypeface.Default;
    private readonly SKPaint ink = new() { Color = SKColors.Black, IsAntialias = true };
    private readonly string footer;
    private SKCanvas? page;
    private float y;
    private int pages;

    private PdfHandout(Stream target, string title, bool instructor)
    {
        document = SKDocument.CreatePdf(target);
        footer = instructor ? $"INSTRUCTOR COPY WITH ANSWERS · {title}" : title;
    }

    public static int Write(string path, CourseContent course, IReadOnlyList<LearnerModule> modules, string assetFolder, bool instructor)
    {
        var learner = LearnerProjection.Create(course, modules, placeholders: true);
        using var target = File.Create(path);
        using var pdf = new PdfHandout(target, course.Header.Title, instructor);
        pdf.Course(learner, assetFolder, instructor);
        pdf.Finish();
        return pdf.pages;
    }

    private void Course(LearnerCourse course, string assetFolder, bool instructor)
    {
        var children = course.Nodes.ToLookup(n => n.ParentId);
        var assets = course.Assets.ToDictionary(a => a.Id);
        Text(course.Title, 22, true);
        void Walk(Guid parent, int depth)
        {
            foreach (var node in children[parent].OrderBy(n => n.Kind == "component" ? n.ReadingOrder : 0))
            {
                if (node.Kind is "group" or "page") { Gap(14); Text(node.Title, node.Kind == "page" ? 17 : 19, true); }
                else if (node.Kind == "article") Text(node.Title, 14, true);
                else if (node.Activity is { } activity)
                {
                    Gap(6);
                    Text(node.Title, 12, true);
                    Activity(activity, instructor);
                    foreach (var id in node.AssetIds)
                        if (assets.TryGetValue(id, out var asset) && asset.MediaType.StartsWith("image/", StringComparison.Ordinal))
                            Picture(Path.Combine(assetFolder, Path.GetFileName(asset.Path)));
                }
                Walk(node.Id, depth + 1);
            }
        }
        Walk(course.CourseId, 0);
    }

    private void Activity(LearnerActivity activity, bool instructor)
    {
        var data = activity.Data;
        string Said(string name) => data.ValueKind == JsonValueKind.Object && data.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";
        JsonElement[] List(string name) => data.ValueKind == JsonValueKind.Object && data.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.Array ? [.. value.EnumerateArray()] : [];
        static string Of(JsonElement item, string name) => item.TryGetProperty(name, out var value) ? value.ToString() : "";
        var module = activity.ModuleId;

        if (data.ValueKind == JsonValueKind.Object && data.TryGetProperty("body", out var formatted))
        {
            Markdown(formatted);
            if (Said("summary") is { Length: > 0 } summary)
            {
                Text(summary, 11, true);
                if (data.TryGetProperty("detail", out var detail)) Markdown(detail);
            }
            return;
        }
        if (module is LearnerContract.QuizModule or LearnerContract.MultipleResponseModule || LearnerContract.IsExercise(module))
        {
            Text(Said("question"), 11, false);
            var correct = List("correct").Select(c => c.GetInt32()).ToArray();
            var choices = List("choices").Select(c => c.GetString()!).ToArray();
            var options = List("options").Select(c => c.GetString()!).ToArray();
            if (module is LearnerContract.QuizModule or LearnerContract.MultipleResponseModule)
                for (var i = 0; i < choices.Length; i++)
                    Text($"{(instructor && correct.Contains(i) ? "■" : "□")}  {choices[i]}", 11, false, 12);
            else if (module is LearnerContract.CategorizeModule or LearnerContract.MatchingModule)
            {
                Text("Choose from: " + string.Join(", ", options), 11, false, 12);
                for (var i = 0; i < choices.Length; i++)
                    Text($"{choices[i]}: {(instructor ? options[correct[i]] : "______")}", 11, false, 12);
            }
            else if (module == LearnerContract.OrderingModule)
                foreach (var (choice, i) in (instructor ? correct.Select(at => choices[at]) : choices).Select((c, i) => (c, i)))
                    Text(instructor ? $"{i + 1}.  {choice}" : $"___  {choice}", 11, false, 12);
            else if (module == LearnerContract.BlanksModule)
            {
                var parts = List("parts").Select(p => p.GetString()!).ToArray();
                var accepted = List("accepted").Select(a => string.Join(" / ", a.EnumerateArray().Select(x => x.GetString()))).ToArray();
                var passage = new StringBuilder();
                for (var i = 0; i < parts.Length; i++)
                    passage.Append(parts[i]).Append(i < accepted.Length ? instructor ? $"[{accepted[i]}]" : "________" : "");
                Text(passage.ToString(), 11, false, 12);
            }
            else if (module == LearnerContract.PinModule)
            {
                var places = List("places");
                for (var i = 0; i < places.Length; i++)
                    Text($"{(instructor && correct.Contains(i) ? "■" : "□")}  {i + 1}. {Of(places[i], "title")}", 11, false, 12);
            }
            else
            {
                Text("Answer: ______________________", 11, false, 12);
                if (instructor)
                    Text("Accepted: " + (module == LearnerContract.NumericModule ? $"{Said("value")}{Of(data, "value")} ± {Of(data, "tolerance")}"
                        : string.Join(" / ", List("accepted").SelectMany(a => a.EnumerateArray()).Select(x => x.GetString()))), 11, false, 12);
            }
            if (instructor && Said("feedbackCorrect") is { Length: > 0 } yes) Text("When correct: " + yes, 10, false, 12);
            if (instructor && Said("feedbackIncorrect") is { Length: > 0 } no) Text("When not correct: " + no, 10, false, 12);
            return;
        }
        if (module == LearnerContract.SurveyModule)
        {
            Text(Said("question"), 11, false);
            Text("Answer each with: " + string.Join(", ", List("options").Select(o => o.GetString())), 10, false, 12);
            foreach (var statement in List("choices")) Text($"{statement.GetString()}  ______", 11, false, 12);
            return;
        }
        foreach (var section in List("sections"))
        {
            Text(Of(section, "title"), 11, true, 12);
            Text(Of(section, "body"), 11, false, 12);
        }
        if (module == LearnerContract.TextModule)
        {
            Text(Said("text"), 11, false);
            if (Said("summary") is { Length: > 0 } heading) { Text(heading, 11, true); Text(Said("detail"), 11, false); }
        }
        if (Said("alt") is { Length: > 0 } alt) Text("Picture: " + alt, 10, false);
        if (Said("caption") is { Length: > 0 } caption) Text(caption, 10, false);
        if (module is LearnerContract.AudioModule or LearnerContract.VideoModule or LearnerContract.InteractiveVideoModule)
        {
            Text(module == LearnerContract.AudioModule ? "[Audio, in the online course]" : "[Video, in the online course]", 10, false);
            if (Said("transcript") is { Length: > 0 } transcript) Text(transcript, 10, false, 12);
        }
        foreach (var cue in List("cues")) Text($"At {Of(cue, "at")} s: {Of(cue, "title")}. {Of(cue, "text")}", 10, false, 12);
        if (!LearnerContract.IsBuiltIn(module)) Text("[An interactive activity, in the online course]", 10, false);
    }

    private void Markdown(JsonElement nodes)
    {
        static void Flat(JsonElement node, StringBuilder text)
        {
            if (node.TryGetProperty("text", out var own)) text.Append(own.GetString());
            if (node.GetProperty("type").GetString() == "br") text.Append('\n');
            if (node.TryGetProperty("children", out var children))
                foreach (var child in children.EnumerateArray()) Flat(child, text);
        }
        foreach (var node in nodes.EnumerateArray())
        {
            var type = node.GetProperty("type").GetString();
            if (type is "ul" or "ol" or "quote" or "callout" or "table" or "dl" or "footnotes" or "footnote")
            {
                if (node.TryGetProperty("children", out var children)) Markdown(children);
                continue;
            }
            var text = new StringBuilder();
            if (type == "row" && node.TryGetProperty("children", out var cells))
                text.AppendJoin("  |  ", cells.EnumerateArray().Select(cell => { var one = new StringBuilder(); Flat(cell, one); return one.ToString(); }));
            else Flat(node, text);
            if (type == "li") text.Insert(0, "•  ");
            Text(text.ToString(), type == "heading" ? 12 : 11, type == "heading", type == "li" ? 12 : 0);
        }
    }

    private void Gap(float points) => y += points;

    private SKCanvas Page(float needed)
    {
        if (page is not null && y + needed <= Height - Margin) return page;
        Close();
        page = document.BeginPage(Width, Height);
        pages++;
        y = Margin;
        using var small = new SKFont(plain, 8);
        page.DrawText($"{footer} · page {pages}", Margin, Height - 28, SKTextAlign.Left, small, ink);
        return page;
    }

    private void Text(string text, float size, bool strong, float indent = 0)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        using var font = new SKFont(strong ? bold : plain, size);
        var room = Width - 2 * Margin - indent;
        foreach (var paragraph in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var rest = paragraph.TrimEnd();
            do
            {
                var fits = rest.Length == 0 ? 0 : (int)font.BreakText(rest, room);
                if (fits < rest.Length && rest.LastIndexOf(' ', Math.Max(0, fits - 1)) is > 0 and var space) fits = space;
                var line = rest[..Math.Max(Math.Min(1, rest.Length), fits)];
                Page(size * 1.45f).DrawText(line, Margin + indent, y + size, SKTextAlign.Left, font, ink);
                y += size * 1.45f;
                rest = rest[line.Length..].TrimStart();
            } while (rest.Length > 0);
        }
        y += 3;
    }

    private void Picture(string path)
    {
        if (!File.Exists(path)) return;
        using var image = SKImage.FromEncodedData(path);
        if (image is null) return;
        var scale = Math.Min(1f, Math.Min((Width - 2 * Margin) / image.Width, 300f / image.Height));
        var (w, h) = (image.Width * scale, image.Height * scale);
        var canvas = Page(h + 8);
        canvas.DrawImage(image, new SKRect(Margin, y, Margin + w, y + h), new SKSamplingOptions(SKFilterMode.Linear));
        y += h + 8;
    }

    private void Close()
    {
        if (page is null) return;
        document.EndPage();
        page = null;
    }

    private void Finish()
    {
        Close();
        document.Close();
    }

    public void Dispose()
    {
        document.Dispose();
        ink.Dispose();
    }
}

internal sealed partial class Desk
{
    public int WritePdf(string path, IReadOnlyList<LearnerModule> modules, bool instructor)
    {
        Flush();
        return PdfHandout.Write(path, course, modules, Path.Combine(Folder, "assets", "originals"), instructor);
    }
}
