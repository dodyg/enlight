using Enlight.Assets;
using Enlight.Contracts;
using Goo;

namespace Enlight.Tests.E02;

// Narration, sound and timed captions. No microphone or speaker is used: the deck is stood in for.
[NotInParallel]
public sealed class TimingTests : HeadlessEditor
{
    // Three seconds, a quiet tone in the second one only.
    private static byte[] Sound()
    {
        const int rate = 8000;
        var made = new MemoryStream();
        using var file = new BinaryWriter(made);
        file.Write("RIFF"u8); file.Write(36 + rate * 6); file.Write("WAVEfmt "u8);
        file.Write(16); file.Write((short)1); file.Write((short)1); file.Write(rate); file.Write(rate * 2);
        file.Write((short)2); file.Write((short)16); file.Write("data"u8); file.Write(rate * 6);
        for (var i = 0; i < rate * 3; i++) file.Write((short)(i / rate == 1 ? i % 2 * 2000 - 1000 : 0));
        file.Flush();
        return made.ToArray();
    }

    private sealed class Deck : ISoundDeck
    {
        public double? Playing => null;
        public bool Recording { get; private set; }
        public string? Play(string path, double from) => null;
        public void Stop() { }
        public string? Record() { Recording = true; return null; }
        public string? FinishRecording(string path)
        {
            Recording = false;
            File.WriteAllBytes(path, Sound());
            return null;
        }
    }

    [Test]
    public async Task Captions_and_sound_are_read_checked_and_changed()
    {
        var cues = new[] { new Caption(0.5, 2, "Stop at the line."), new Caption(61.25, 62, "Wait.\nThen go.") };
        var vtt = Captions.Write(cues);
        await Assert.That(vtt).Contains("00:01:01.250 --> 00:01:02.000");
        await Assert.That(Captions.Read(vtt)).IsEquivalentTo(cues);
        await Assert.That(Captions.Problems(cues, 62)).IsEmpty();
        await Assert.That(Captions.Problems([new(2, 1, ""), new(0, 90, "x")], 62).Length).IsEqualTo(4);
        await Assert.That(() => Captions.Read("1\n00:00 --> 00:01")).Throws<InvalidDataException>();

        var sound = WaveSound.Read(Sound())!;
        await Assert.That(sound.Seconds).IsEqualTo(3);
        var cut = WaveSound.Read(sound.Trim(1, 2).ToBytes())!;
        await Assert.That(cut.Seconds).IsEqualTo(1);
        await Assert.That(cut.Normalize().Peak).IsBetween(29000, 29300);
        await Assert.That(MediaLength.Of(Warehouse.Media("stop.mp4"))).IsNotNull();
        await Assert.That(WaveSound.Read([1, 2, 3])).IsNull();
    }

    [Test]
    public void An_author_narrates_captions_and_trims()
    {
        // Tall, so that the whole inspector is on screen.
        Open(height: 2000);
        workspace!.Deck = new Deck();
        SelectText();
        workspace.Narrate();
        Must(workspace.Deck.Recording, "Recording.");
        workspace.Narrate();
        Frame();
        CourseNode Audio() => Desk.Course.Nodes.Single(n => n.Activity?.ModuleId == LearnerContract.AudioModule);
        string? Held(string type) => Audio().AssetIds.Select(Desk.FindAsset).FirstOrDefault(a => a!.MediaType.StartsWith(type))?.RelativePath;
        Must(Held("audio/") is not null, "The narration is in the course.");

        Click(AccessibilityRole.Group, "Position in the file");
        Press(Key.Right);
        Click(AccessibilityRole.Button, "Add a caption here");
        Click(AccessibilityRole.TextEditor, "Caption 1 words");
        host!.TypeText("Stop here.");
        Frame();
        Click(AccessibilityRole.Button, "Save captions");
        Wait(() => Held("text/vtt") is not null);
        var saved = Captions.Read(File.ReadAllText(Path.Combine(Desk.Folder, Held("text/vtt")!)));
        Must(saved is [{ Start: 1, End: 3, Text: "Stop here." }], "Saved from the position.");

        var before = Held("audio/");
        Replace(AccessibilityRole.TextInput, "Keep from", "0.5");
        Click(AccessibilityRole.Button, "Trim");
        Wait(() => Held("audio/") != before);
        var trimmed = Captions.Read(File.ReadAllText(Path.Combine(Desk.Folder, Held("text/vtt")!)));
        Must(trimmed is [{ Start: 0.5, End: 2.5 }], "Captions move with the cut.");
        Must(File.Exists(Path.Combine(Desk.Folder, before!)), "The recording before is kept.");
    }
}
