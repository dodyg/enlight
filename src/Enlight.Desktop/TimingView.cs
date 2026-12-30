using System.Globalization;
using Enlight.Assets;
using Enlight.Contracts;
using Goo;
using Goo.Widgets;

/// <summary>
/// Audio and captions: narration, trimming and loudness for WAV sound, a position moved by keyboard, and timed
/// captions edited as a list. Every change makes a new file; the one before stays in the library.
/// </summary>
internal sealed partial class Workspace
{
    internal ISoundDeck Deck { get; set; } = new SoundDeck();

    // What is being worked on for one component, until it is saved or another is selected.
    private sealed class Timing
    {
        public required Guid Node, File;
        public required Guid? Track;
        public required List<Caption> Cues;
        public required double? Length;
        public double At, From, To;
        public bool Changed;
        // A cut copy made and not yet used, and where it starts and ends in the whole video.
        public (string Path, double Start, double End)? Cut;
    }

    private Timing? timing;

    private bool TimingActive => Tools.Active(DesktopModules.Timing);

    private static Asset? Held(Desk desk, CourseNode node, string type) => node.AssetIds.Select(desk.FindAsset)
        .FirstOrDefault(a => a?.MediaType.StartsWith(type, StringComparison.Ordinal) == true);

    private static string Where(Desk desk, Asset asset) => Path.Combine(desk.Folder, asset.RelativePath);

    private Timing? TimingOf(Desk desk, CourseNode node)
    {
        var file = Held(desk, node, node.Activity!.ModuleId == LearnerContract.AudioModule ? "audio/" : "video/");
        if (file is null) return null;
        var track = Held(desk, node, "text/vtt");
        if (timing is { } held && held.Node == node.Id && held.File == file.Id && held.Track == track?.Id) return held;
        Deck.Stop();
        var cues = new List<Caption>();
        if (track is not null)
            try { cues = [.. Captions.Read(File.ReadAllText(Where(desk, track)))]; }
            catch (Exception error) when (error is IOException or InvalidDataException) { launcher.Say(error.Message); }
        var length = MediaLength.Of(Where(desk, file));
        return timing = new() { Node = node.Id, File = file.Id, Track = track?.Id, Cues = cues, Length = length, To = length ?? 0 };
    }

    private void TimingFields(List<Blob> column, Desk desk, CourseNode node)
    {
        if (TimingOf(desk, node) is not { } work) return;
        var file = desk.FindAsset(work.File)!;
        column.Add(Heading("Position", 15));
        string Told() => $"{Captions.Stamp(work.At)}" + (work.Length is { } all ? $" of {Captions.Stamp(all)}" : "");
        void Move(double to)
        {
            work.At = Math.Round(Math.Clamp(to, 0, work.Length ?? double.MaxValue), 3);
            Rebuild();
        }
        column.Add(new Column(new Text(Told()) { FontSize = 16, Color = Ink })
        {
            Focusable = true, AccessibilityName = "Position in the file", AccessibilityRole = AccessibilityRole.Group,
            Padding = 8, BorderWidth = 1, BorderColor = LineColor, BorderRadius = 7, FlexShrink = 0,
            OnKeyDown = key =>
            {
                var step = key.Modifiers.HasShift ? 0.1 : 1;
                switch (key.Key)
                {
                    case Goo.Key.Left: Move(work.At - step); return true;
                    case Goo.Key.Right: Move(work.At + step); return true;
                    case Goo.Key.Home: Move(0); return true;
                    case Goo.Key.End: Move(work.Length ?? work.At); return true;
                    case Goo.Key.Space: PlayOrStop(); return true;
                    default: return false;
                }
            },
        });
        column.Add(Hint("Left and Right move by a second, with Shift by a tenth. Space plays and stops."));
        void PlayOrStop()
        {
            if (Deck.Playing is { } at) { Deck.Stop(); Move(at); }
            else if (Deck.Play(Where(desk, file), work.At) is { } problem) launcher.Say(problem);
        }
        column.Add(Buttons("position",
            new ActionButton("Play or stop", PlayOrStop, ButtonVariant.Outline),
            new ActionButton("Back 1 s", () => Move(work.At - 1), ButtonVariant.Ghost),
            new ActionButton("On 1 s", () => Move(work.At + 1), ButtonVariant.Ghost),
            new ActionButton("Add a caption here", () =>
            {
                var end = Math.Min(work.At + 2, work.Length ?? work.At + 2);
                var at = work.Cues.FindIndex(c => c.Start > work.At);
                work.Cues.Insert(at < 0 ? work.Cues.Count : at, new(work.At, end, ""));
                work.Changed = true;
                Rebuild();
            }, ButtonVariant.Outline)));

        column.Add(Heading("Captions", 15));
        for (var i = 0; i < work.Cues.Count; i++)
        {
            var at = i;
            var number = at + 1;
            TextField Time(string label, double value, Func<Caption, double, Caption> with) => new(Captions.Stamp(value), text =>
                {
                    if (Captions.Seconds(text) is not { } seconds) return;
                    work.Cues[at] = with(work.Cues[at], seconds);
                    work.Changed = true;
                }, label)
                {
                    Key = $"cue-{node.Id}-{at}-{label}", Label = $"Caption {number} {label}",
                    AccessibilityName = $"Caption {number} {label}", OnSubmit = _ => Rebuild(),
                };
            column.Add(new Row(Time("start", work.Cues[at].Start, (c, s) => c with { Start = s }),
                Time("end", work.Cues[at].End, (c, s) => c with { End = s })) { Gap = 8, FlexShrink = 0 });
            column.Add(new TextArea(work.Cues[at].Text, text => { work.Cues[at] = work.Cues[at] with { Text = text }; work.Changed = true; }, "Words")
                { Key = $"cue-{node.Id}-{at}-words", Label = $"Caption {number} words", AccessibilityName = $"Caption {number} words" });
            column.Add(Buttons($"cue-actions-{at}",
                new ActionButton("Start here", () => { work.Cues[at] = work.Cues[at] with { Start = work.At }; work.Changed = true; Rebuild(); }, ButtonVariant.Ghost)
                    { AccessibilityName = $"Start caption {number} at the position" },
                new ActionButton("End here", () => { work.Cues[at] = work.Cues[at] with { End = work.At }; work.Changed = true; Rebuild(); }, ButtonVariant.Ghost)
                    { AccessibilityName = $"End caption {number} at the position" },
                new ActionButton("Remove", () => { work.Cues.RemoveAt(at); work.Changed = true; Rebuild(); }, ButtonVariant.Ghost)
                    { AccessibilityName = $"Remove caption {number}" }));
        }
        var problems = Captions.Problems(work.Cues, work.Length);
        if (problems.Length > 0) column.Add(new Banner(string.Join("\n", problems.Take(5)), Tone.Warning));
        if (work.Length is null) column.Add(Hint("The length of this file cannot be read, so times are not checked against it."));
        var actions = new List<Blob>
        {
            new ActionButton("Save captions", () => SaveCaptions(node.Id), ButtonVariant.Primary),
        };
        if (work.Track is { } track && desk.FindAsset(track) is { } vtt)
            actions.Add(new ActionButton("Export captions", () => Run(async () =>
            {
                if (await launcher.ChooseSaveAsync("Export captions", node.Title + ".vtt") is { } target)
                    File.Copy(Where(desk, vtt), target, overwrite: true);
            }), ButtonVariant.Outline));
        if (work.Cues.Count > 0)
            actions.Add(new ActionButton("Use as transcript", () =>
            {
                Type(fields with { Transcript = string.Join("\n", work.Cues.Select(c => c.Text.ReplaceLineEndings(" "))) });
                Submit();
                Rebuild();
            }, ButtonVariant.Outline));
        column.Add(Buttons("captions", [.. actions]));

        if (file.MediaType == "video/mp4") VideoFields(column, desk, node, work, file);
        if (WaveSound.Read(ReadOrEmpty(Where(desk, file))) is null) return;
        column.Add(Heading("Trim and loudness", 15));
        TextField Edge(string label, double value, Action<double> set) => new(Captions.Stamp(value), text =>
            { if (Captions.Seconds(text) is { } seconds) set(seconds); }, label)
            { Key = $"trim-{node.Id}-{label}", Label = label, AccessibilityName = label };
        column.Add(new Row(Edge("Keep from", work.From, v => work.From = v), Edge("Keep to", work.To, v => work.To = v))
            { Gap = 8, FlexShrink = 0 });
        column.Add(Buttons("sound",
            new ActionButton("Trim", () => ChangeSound(node.Id, s => s.Trim(work.From, work.To), work.From), ButtonVariant.Outline),
            new ActionButton("Make louder or quieter to full level", () => ChangeSound(node.Id, s => s.Normalize(), 0),
                ButtonVariant.Outline) { AccessibilityName = "Normalize loudness" }));
    }

    private static byte[] ReadOrEmpty(string path)
    {
        try { return path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ? File.ReadAllBytes(path) : []; }
        catch (IOException) { return []; }
    }

    // Writes to a file of its own, hands it to the course and removes it.
    private Edited Imported(Desk desk, string name, byte[] content, Func<Guid, Edited> use)
    {
        var folder = Directory.CreateTempSubdirectory("enlight-media-").FullName;
        try
        {
            var path = Path.Combine(folder, name);
            File.WriteAllBytes(path, content);
            var stored = desk.Import(path);
            return stored.Node is { } asset ? use(asset) : stored;
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    internal void SaveCaptions(Guid component) => Act(desk =>
    {
        if (timing is not { } work || work.Node != component) return global::Edited.Refused("Select the media again.");
        if (work.Cues.Count == 0) return desk.SetCaptions(component, null);
        if (Captions.Problems(work.Cues, work.Length) is [var first, ..]) return global::Edited.Refused(first);
        return Imported(desk, "captions.vtt", System.Text.Encoding.UTF8.GetBytes(Captions.Write(work.Cues)),
            asset => desk.SetCaptions(component, asset));
    });

    // Captions move with the sound: what was cut off the front comes off every time.
    private void ChangeSound(Guid component, Func<WaveSound, WaveSound> change, double cut) => Act(desk =>
    {
        if (timing is not { } work || work.Node != component || desk.FindAsset(work.File) is not { } file
            || WaveSound.Read(ReadOrEmpty(Where(desk, file))) is not { } sound)
            return global::Edited.Refused("Select the sound again.");
        WaveSound made;
        try { made = change(sound); }
        catch (InvalidDataException error) { return global::Edited.Refused(error.Message); }
        var result = Imported(desk, "narration.wav", made.ToBytes(), asset => desk.SetMediaFile(component, asset));
        if (result.Problem is null && cut > 0 && work.Cues.Count > 0)
        {
            var moved = work.Cues.Select(c => c with { Start = Math.Max(0, c.Start - cut), End = Math.Min(made.Seconds, c.End - cut) })
                .Where(c => c.End > c.Start).ToArray();
            result = moved.Length == 0 ? desk.SetCaptions(component, null)
                : Imported(desk, "captions.vtt", System.Text.Encoding.UTF8.GetBytes(Captions.Write(moved)),
                    asset => desk.SetCaptions(component, asset));
        }
        timing = null;
        return result;
    });

    /// <summary>Starts a narration, or ends it and adds it: as new audio, or in place of the selected audio's file.</summary>
    internal void Narrate()
    {
        if (shown is not { ReadOnly: false }) return;
        if (!Deck.Recording)
        {
            launcher.Say(Deck.Record() ?? "Recording. Choose Stop recording when you have finished.");
            Rebuild();
            return;
        }
        var folder = Directory.CreateTempSubdirectory("enlight-record-").FullName;
        try
        {
            var path = Path.Combine(folder, "Narration.wav");
            if (Deck.FinishRecording(path) is { } problem)
            {
                launcher.Say(problem);
                Rebuild();
                return;
            }
            Act(desk =>
            {
                var stored = desk.Import(path);
                if (stored.Node is not { } asset) return stored;
                return desk.Find(selected)?.Activity?.ModuleId == LearnerContract.AudioModule
                    ? desk.SetMediaFile(selected, asset) : desk.InsertMedia(asset, selected, "Narration");
            });
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
