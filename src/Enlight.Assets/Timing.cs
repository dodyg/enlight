using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Enlight.Assets;

/// <summary>One timed line of captions, in seconds from the start.</summary>
public sealed record Caption(double Start, double End, string Text);

/// <summary>Reading, writing and checking WebVTT. Styles, regions and cue settings are not kept.</summary>
public static class Captions
{
    public static Caption[] Read(string vtt)
    {
        var blocks = vtt.ReplaceLineEndings("\n").TrimStart('\uFEFF').Split("\n\n", StringSplitOptions.RemoveEmptyEntries);
        if (blocks.Length == 0 || !blocks[0].StartsWith("WEBVTT", StringComparison.Ordinal))
            throw new InvalidDataException("A caption file starts with WEBVTT.");
        var found = new List<Caption>();
        foreach (var block in blocks.Skip(1))
        {
            var lines = block.Trim('\n').Split('\n');
            var timing = Array.FindIndex(lines, l => l.Contains("-->"));
            if (timing < 0) continue;
            var ends = lines[timing].Split("-->", 2);
            var after = ends[1].Trim().Split(' ', 2)[0];
            if (Seconds(ends[0].Trim()) is not { } start || Seconds(after) is not { } end)
                throw new InvalidDataException($"“{lines[timing]}” is not a time.");
            found.Add(new(start, end, string.Join('\n', lines.Skip(timing + 1))));
        }
        return [.. found];
    }

    public static string Write(IEnumerable<Caption> captions)
    {
        var text = new StringBuilder("WEBVTT\n");
        foreach (var caption in captions)
            text.Append($"\n{Stamp(caption.Start)} --> {Stamp(caption.End)}\n"
                // A blank line would end the cue, and an arrow would be read as a time.
                + string.Join('\n', caption.Text.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries))
                    .Replace("-->", "->") + "\n");
        return text.ToString();
    }

    public static string Stamp(double seconds)
    {
        var time = TimeSpan.FromMilliseconds(Math.Round(Math.Max(0, seconds) * 1000));
        return string.Create(CultureInfo.InvariantCulture,
            $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}.{time.Milliseconds:000}");
    }

    /// <summary>Seconds of "ss", "mm:ss" or "hh:mm:ss", with or without a fraction, or null.</summary>
    public static double? Seconds(string stamp)
    {
        var parts = stamp.Trim().Split(':');
        if (parts.Length > 3) return null;
        var total = 0.0;
        foreach (var part in parts)
        {
            if (!double.TryParse(part, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)) return null;
            total = total * 60 + value;
        }
        return total;
    }

    /// <summary>What a learner would meet wrongly. The length is null when it cannot be read from the file.</summary>
    public static string[] Problems(IReadOnlyList<Caption> captions, double? length)
    {
        var found = new List<string>();
        for (var i = 0; i < captions.Count; i++)
        {
            var (caption, number) = (captions[i], i + 1);
            if (string.IsNullOrWhiteSpace(caption.Text)) found.Add($"Caption {number} has no words.");
            if (caption.End <= caption.Start) found.Add($"Caption {number} ends before it starts.");
            if (length is { } most && caption.End > most + 0.05)
                found.Add($"Caption {number} ends after the {Stamp(most)} of the file.");
            if (i > 0 && caption.Start < captions[i - 1].End)
                found.Add($"Caption {number} starts before caption {number - 1} ends.");
        }
        return [.. found];
    }
}

/// <summary>Uncompressed 8 or 16 bit WAV sound. Each change makes new bytes and leaves the file it read.</summary>
public sealed class WaveSound
{
    private readonly short[] samples; // Interleaved.
    public int Rate { get; }
    public int Channels { get; }
    public double Seconds => (double)samples.Length / Channels / Rate;

    private WaveSound(short[] samples, int rate, int channels) => (this.samples, Rate, Channels) = (samples, rate, channels);

    /// <summary>Null when the bytes are not sound that can be edited here.</summary>
    public static WaveSound? Read(ReadOnlySpan<byte> file)
    {
        if (file.Length < 12 || !file[..4].SequenceEqual("RIFF"u8) || !file[8..12].SequenceEqual("WAVE"u8)) return null;
        int rate = 0, channels = 0, bits = 0;
        for (var at = 12; at + 8 <= file.Length;)
        {
            var id = file.Slice(at, 4);
            var size = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(file[(at + 4)..]), (uint)(file.Length - at - 8));
            var body = file.Slice(at + 8, size);
            if (id.SequenceEqual("fmt "u8) && size >= 16)
            {
                if (BinaryPrimitives.ReadInt16LittleEndian(body) != 1) return null;
                channels = BinaryPrimitives.ReadInt16LittleEndian(body[2..]);
                rate = BinaryPrimitives.ReadInt32LittleEndian(body[4..]);
                bits = BinaryPrimitives.ReadInt16LittleEndian(body[14..]);
            }
            else if (id.SequenceEqual("data"u8))
            {
                if (channels is < 1 or > 2 || rate is < 1000 or > 192_000 || bits is not (8 or 16)) return null;
                var samples = new short[size / (bits / 8) / channels * channels];
                for (var i = 0; i < samples.Length; i++)
                    samples[i] = bits == 16 ? BinaryPrimitives.ReadInt16LittleEndian(body[(i * 2)..]) : (short)((body[i] - 128) << 8);
                return new(samples, rate, channels);
            }
            at += 8 + size + size % 2;
        }
        return null;
    }

    public WaveSound Trim(double from, double to)
    {
        int At(double seconds) => (int)Math.Clamp(Math.Round(seconds * Rate), 0, samples.Length / Channels) * Channels;
        var (start, end) = (At(from), At(to));
        if (end <= start) throw new InvalidDataException("Nothing would be left.");
        return new(samples[start..end], Rate, Channels);
    }

    /// <summary>As loud as it can be without clipping, less one decibel.</summary>
    public WaveSound Normalize()
    {
        var peak = samples.Length == 0 ? 0 : samples.Max(s => Math.Abs((int)s));
        if (peak == 0) return this;
        var gain = short.MaxValue * Math.Pow(10, -1 / 20.0) / peak;
        return new([.. samples.Select(s => (short)Math.Clamp(Math.Round(s * gain), short.MinValue, short.MaxValue))], Rate, Channels);
    }

    public int Peak => samples.Length == 0 ? 0 : samples.Max(s => Math.Abs((int)s));

    public byte[] ToBytes()
    {
        var made = new MemoryStream(44 + samples.Length * 2);
        using var file = new BinaryWriter(made);
        file.Write("RIFF"u8); file.Write(36 + samples.Length * 2); file.Write("WAVEfmt "u8);
        file.Write(16); file.Write((short)1); file.Write((short)Channels); file.Write(Rate);
        file.Write(Rate * Channels * 2); file.Write((short)(Channels * 2)); file.Write((short)16);
        file.Write("data"u8); file.Write(samples.Length * 2);
        foreach (var sample in samples) file.Write(sample);
        file.Flush();
        return made.ToArray();
    }
}

public static class MediaLength
{
    /// <summary>Seconds of a WAV or MP4 file, or null. MP3 gives no length without decoding it.</summary>
    public static double? Of(string path)
    {
        try
        {
            if (path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                return WaveSound.Read(File.ReadAllBytes(path))?.Seconds;
            return path.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase) ? Movie(File.ReadAllBytes(path)) : null;
        }
        catch (IOException) { return null; }
    }

    // The movie header: moov/mvhd holds the time scale and the duration in it.
    private static double? Movie(ReadOnlySpan<byte> file)
    {
        for (var at = 0; at + 8 <= file.Length;)
        {
            long size = BinaryPrimitives.ReadUInt32BigEndian(file[at..]);
            var header = 8;
            if (size == 1 && at + 16 <= file.Length)
            {
                size = (long)BinaryPrimitives.ReadUInt64BigEndian(file[(at + 8)..]);
                header = 16;
            }
            else if (size == 0) size = file.Length - at;
            if (size < header || size > file.Length - at) return null;
            var type = file.Slice(at + 4, 4);
            var body = file.Slice(at + header, (int)size - header);
            if (type.SequenceEqual("moov"u8)) return Movie(body);
            if (type.SequenceEqual("mvhd"u8) && body.Length >= 32)
            {
                var wide = body[0] == 1;
                var scale = BinaryPrimitives.ReadUInt32BigEndian(body[(wide ? 20 : 12)..]);
                double length = wide ? BinaryPrimitives.ReadUInt64BigEndian(body[24..])
                    : BinaryPrimitives.ReadUInt32BigEndian(body[16..]);
                return scale == 0 ? null : length / scale;
            }
            at += (int)size;
        }
        return null;
    }
}
