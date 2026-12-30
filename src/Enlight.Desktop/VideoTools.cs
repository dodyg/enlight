using System.Diagnostics;
using Enlight.Assets;
using Enlight.Contracts;
using Goo;
using Goo.Widgets;

// Trim, poster and screen recording (MEDIA03).
internal sealed partial class Workspace
{
    private ScreenRecorder? recorder;

    private void VideoFields(List<Blob> column, Desk desk, CourseNode node, Timing work, Asset file)
    {
        if (desk.ReadOnly) return;
        column.Add(Heading("Trim and poster", 15));
        TextField Edge(string label, double value, Action<double> set) => new(Captions.Stamp(value), text =>
            { if (Captions.Seconds(text) is { } seconds) set(seconds); }, label)
            { Key = $"cut-{node.Id}-{label}", Label = label, AccessibilityName = label };
        column.Add(new Row(Edge("Keep from", work.From, v => work.From = v), Edge("Keep to", work.To, v => work.To = v))
            { Gap = 8, FlexShrink = 0 });
        if (work.Cut is not { } cut)
            column.Add(Buttons("cut", new ActionButton("Make a trimmed copy", () => MakeCut(desk, work, file), ButtonVariant.Outline)));
        else
        {
            var lost = work.Cues.Count(c => c.End <= cut.Start || c.Start >= cut.End);
            column.Add(new Banner($"The copy keeps {Captions.Stamp(cut.Start)} to {Captions.Stamp(cut.End)}, starting at a key frame. "
                + $"Captions and stops move with it{(lost > 0 ? $"; {lost} captions fall outside and are dropped" : "")}. "
                + "Stops outside are dropped too. The course is not changed yet.", Tone.Warning));
            column.Add(Buttons("cut-ready",
                new ActionButton("Watch the copy", () =>
                {
                    try { Process.Start(new ProcessStartInfo(cut.Path) { UseShellExecute = true })?.Dispose(); }
                    catch (System.ComponentModel.Win32Exception error) { launcher.Say(error.Message); Rebuild(); }
                }, ButtonVariant.Outline),
                new ActionButton("Use the copy", () => UseCut(node.Id), ButtonVariant.Primary),
                new ActionButton("Cancel", () => { work.Cut = null; Rebuild(); }, ButtonVariant.Ghost)));
        }
        var poster = Held(desk, node, "image/");
        column.Add(Buttons("poster",
            [new ActionButton("Use the picture at the position as poster", () => Act(d =>
                {
                    try { return Imported(d, "poster.png", Video.Frame(Where(d, file), work.At), a => d.SetPoster(node.Id, a)); }
                    catch (InvalidDataException error) { return global::Edited.Refused(error.Message); }
                }), ButtonVariant.Outline),
            .. poster is null ? [] : new Blob[] { new ActionButton("Remove the poster", () => Act(d => d.SetPoster(node.Id, null)), ButtonVariant.Ghost) }]));
        if (poster is not null) column.Add(Hint("This video has a poster."));
    }

    private void MakeCut(Desk desk, Timing work, Asset file)
    {
        try
        {
            var path = Path.Combine(Directory.CreateTempSubdirectory("enlight-cut-").FullName, "trimmed.mp4");
            var end = Math.Min(work.To, work.Length ?? work.To);
            var start = Video.Trim(Where(desk, file), path, work.From, end);
            work.Cut = (path, start, end);
            launcher.Say("");
        }
        catch (Exception error) when (error is InvalidDataException or IOException) { launcher.Say(error.Message); }
        Rebuild();
    }

    private void UseCut(Guid component) => Act(desk =>
    {
        if (timing is not { Cut: { } cut } work || work.Node != component) return global::Edited.Refused("Make the copy again.");
        var video = desk.Import(cut.Path);
        if (video.Node is not { } stored) return video;
        var moved = work.Cues.Select(c => c with { Start = Math.Max(0, c.Start - cut.Start), End = Math.Min(cut.End, c.End) - cut.Start })
            .Where(c => c.End > c.Start).ToArray();
        var result = moved.Length == 0 ? desk.UseTrimmed(component, stored, null, cut.Start, cut.End)
            : Imported(desk, "captions.vtt", System.Text.Encoding.UTF8.GetBytes(Captions.Write(moved)),
                captions => desk.UseTrimmed(component, stored, captions, cut.Start, cut.End));
        timing = null;
        return result;
    });

    private void ShowScreenRecording()
    {
        if (!Tools.Active(DesktopModules.Screen) || shown is not { ReadOnly: false } || !Apply()) return;
        var at = selected;
        OpenTool(new("Screen recording", desk =>
        {
            var column = new List<Blob>
            {
                Hint("Records everything on the main screen and the pointer, without sound, for at most ten minutes. "
                    + "Close or hide what should not be seen. Nothing leaves this device."),
            };
            if (recorder is { Recording: true })
                column.Add(Buttons("record", new ActionButton("Stop and add it", () =>
                {
                    var made = recorder;
                    if (made.Stop() is { } problem) launcher.Say(problem);
                    else
                    {
                        var stored = desk.Import(made.File);
                        var added = stored.Node is { } asset ? desk.InsertMedia(asset, at, "Screen recording") : stored;
                        launcher.Say(added.Problem ?? "The recording was added after the selection.");
                    }
                    made.Dispose();
                    recorder = null;
                    Reload();
                    Rebuild();
                }, ButtonVariant.Primary)));
            else
                column.Add(Buttons("record", new ActionButton("Start recording", () =>
                {
                    recorder = new();
                    recorder.Start();
                    Rebuild();
                }, ButtonVariant.Primary)));
            return column;
        }, () =>
        {
            // Leaving the page throws the recording away.
            recorder?.Dispose();
            recorder = null;
        }));
    }
}
