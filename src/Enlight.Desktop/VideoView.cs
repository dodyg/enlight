using Enlight.Assets;
using Enlight.Contracts;
using Goo;
using Goo.Widgets;

/// <summary>Interactive video: the module that inserts it, and its inspector.</summary>
internal sealed partial class Workspace
{
    private void InsertInteractiveVideo() => Choose("Choose the video", "mp4", path => Act(desk =>
    {
        var stored = desk.Import(path);
        return stored.Node is { } asset
            ? desk.InsertInteractiveVideo(asset, selected, Path.GetFileNameWithoutExtension(path)) : stored;
    }));

    // One choice a line, with * before each correct one.
    private static string ChoiceLines(VideoCue cue) =>
        string.Join("\n", cue.Choices.Select((c, i) => (cue.Correct.Contains(i) ? "* " : "") + c));

    private static VideoCue WithChoices(VideoCue cue, string lines)
    {
        var written = lines.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return cue with
        {
            Choices = [.. written.Select(l => l.TrimStart('*').Trim())],
            Correct = [.. written.Select((l, i) => (l, i)).Where(x => x.l.StartsWith('*')).Select(x => x.i)],
        };
    }

    private void VideoFields(List<Blob> column, List<Blob> properties, Desk desk, CourseNode node)
    {
        var cues = fields.Cues ?? [];
        void Restructure(IEnumerable<VideoCue> next)
        {
            Type(fields with { Cues = [.. next] });
            Submit();
            Rebuild();
        }
        void Set(int at, Func<VideoCue, VideoCue> change)
        {
            var next = (fields.Cues ?? []).ToArray();
            next[at] = change(next[at]);
            Type(fields with { Cues = next });
        }
        var file = Held(desk, node, "video/");
        var length = file is null ? null : MediaLength.Of(Where(desk, file));
        column.Add(Heading("Stops", 15));
        for (var i = 0; i < cues.Length; i++)
        {
            var at = i;
            var number = at + 1;
            var cue = cues[at];
            column.Add(Heading($"Stop {number}: {cue.Kind}", 13));
            TextField Field(string label, string value, Action<string> typed) => new(value, typed, label)
            {
                Key = $"stop-{node.Id}-{at}-{label}", Label = $"Stop {number} {label}",
                AccessibilityName = $"Stop {number} {label}", OnSubmit = _ => { Submit(); Rebuild(); },
            };
            TextArea Area(string label, string value, Action<string> typed) => new(value, typed, label)
                { Key = $"stop-{node.Id}-{at}-{label}", Label = $"Stop {number} {label}", AccessibilityName = $"Stop {number} {label}" };
            column.Add(Field("time", Captions.Stamp(cue.At), text =>
                { if (Captions.Seconds(text) is { } seconds) Set(at, c => c with { At = seconds }); }));
            column.Add(Field("heading", cue.Title, text => Set(at, c => c with { Title = text })));
            column.Add(Area("text", cue.Text, text => Set(at, c => c with { Text = text })));
            if (cue.Kind == "question")
                column.Add(Area("choices", ChoiceLines(cue), text => Set(at, c => WithChoices(c, text))));
            if (cue.Kind == "link")
                column.Add(new MenuButton(
                    desk.Pages.FirstOrDefault(p => p.Id.ToString("D") == cue.Page) is { } target ? $"Goes to {target.Title}" : "Choose the lesson",
                    [.. desk.Pages.Select(p => new Goo.Widgets.MenuItem($"to-{p.Id}", p.Title,
                        () => Restructure(fields.Cues!.Select((c, j) => j == at ? c with { Page = p.Id.ToString("D") } : c)), ""))],
                    null, ButtonVariant.Outline));
            if (length is { } most && cue.At > most)
                column.Add(new Banner($"Stop {number} is after the end of the video, {Captions.Stamp(most)}.", Tone.Warning));
            column.Add(Buttons($"stop-actions-{at}", new ActionButton("Remove", () => Restructure(fields.Cues!.Where((_, j) => j != at)),
                ButtonVariant.Ghost) { AccessibilityName = $"Remove stop {number}" }));
        }
        if (cues.Length < 30)
        {
            // At the position in the file when that is being used, and otherwise after the last stop.
            double Next() => timing is { } work && work.Node == node.Id && work.At > 0 ? work.At
                : Math.Min((fields.Cues ?? []).Select(c => c.At).DefaultIfEmpty(0).Max() + 1, length ?? double.MaxValue);
            ActionButton Add(string label, Func<VideoCue> made) =>
                new(label, () => Restructure([.. fields.Cues ?? [], made()]), ButtonVariant.Outline);
            column.Add(Buttons("add-stop",
                Add("Add a question", () => new(Next(), "question", "Question", "", ["Yes", "No"], [0], "")),
                Add("Add a note", () => new(Next(), "note", "Note", "", [], [], "")),
                Add("Add a link", () => new(Next(), "link", "Read more", "", [], [], desk.Pages[0].Id.ToString("D")))));
        }
        column.Add(new TextArea(fields.Transcript, text => Type(fields with { Transcript = text }), "Transcript")
            { Key = $"Transcript-{node.Id}", Label = "Transcript", AccessibilityName = "Transcript", Handle = transcriptBox });
        var captioned = Held(desk, node, "text/vtt") is not null;
        column.Add(new Text(captioned ? "Captions attached." : "No captions.") { FontSize = 13 });
        column.Add(new ActionButton("Choose a caption file", ChooseCaptions, ButtonVariant.Outline) { Handle = captionButton });
        if (TimingActive) TimingFields(column, desk, node);
        properties.Add(new TextField(fields.Caption, text => Type(fields with { Caption = text }), "Caption")
            { Key = $"Caption-{node.Id}", Label = "Caption", AccessibilityName = "Caption", OnSubmit = _ => Submit() });
    }
}
