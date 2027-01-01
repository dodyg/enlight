using System.Runtime.InteropServices;

/// <summary>The device's microphone and speaker, as far as the editor needs them.</summary>
internal interface ISoundDeck
{
    /// <summary>Plays a file from a moment. Returns what went wrong, or null.</summary>
    string? Play(string path, double from);
    /// <summary>Where playback has reached, or null when nothing plays.</summary>
    double? Playing { get; }
    void Stop();
    string? Record();
    bool Recording { get; }
    /// <summary>Ends the recording and writes it as WAV. Returns what went wrong, or null.</summary>
    string? FinishRecording(string path);
}

/// <summary>Windows' own media control interface, which records WAV and plays WAV, MP3 and the sound of MP4.</summary>
internal sealed partial class SoundDeck : ISoundDeck, IDisposable
{
    private const string Player = "enlightplay", Recorder = "enlightrecord";
    private bool open;
    public bool Recording { get; private set; }

    [LibraryImport("winmm.dll", EntryPoint = "mciSendStringW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int Send(string command, [Out] char[]? answer, int size, nint callback);

    private static string? Do(params string[] commands)
    {
        foreach (var command in commands)
            if (Send(command, null, 0, 0) is var error and not 0)
                return $"Windows could not do that with sound (error {error}).";
        return null;
    }

    private static string Ask(string command)
    {
        var answer = new char[64];
        return Send(command, answer, answer.Length, 0) == 0 ? new string(answer).TrimEnd('\0') : "";
    }

    public string? Play(string path, double from)
    {
        Stop();
        var kind = path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ? "waveaudio" : "mpegvideo";
        var problem = Do($"open \"{path}\" type {kind} alias {Player}", $"set {Player} time format milliseconds",
            $"play {Player} from {(long)(from * 1000)}");
        open = true;
        if (problem is not null) Stop();
        return problem;
    }

    public double? Playing => open && Ask($"status {Player} mode") == "playing"
        && long.TryParse(Ask($"status {Player} position"), out var at) ? at / 1000.0 : null;

    public void Stop()
    {
        if (!open) return;
        Do($"close {Player}");
        open = false;
    }

    public string? Record()
    {
        if (Recording) return null;
        Stop();
        var problem = Do($"open new type waveaudio alias {Recorder}",
            $"set {Recorder} bitspersample 16 channels 1 samplespersec 44100 bytespersec 88200 alignment 2",
            $"record {Recorder}");
        if (problem is not null) Do($"close {Recorder}");
        else Recording = true;
        return problem;
    }

    public string? FinishRecording(string path)
    {
        if (!Recording) return "Nothing is being recorded.";
        Recording = false;
        var problem = Do($"stop {Recorder}", $"save {Recorder} \"{path}\"");
        Do($"close {Recorder}");
        return problem;
    }

    public void Dispose()
    {
        Stop();
        if (Recording) Do($"close {Recorder}");
        Recording = false;
    }
}
