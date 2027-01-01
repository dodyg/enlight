using System.Runtime.InteropServices;
using SkiaSharp;

namespace Enlight.Assets;

/// <summary>
/// MP4 work with Windows Media Foundation: cutting without encoding again, taking a frame as a picture, and
/// writing frames to a new file. Its COM calls go through the table of each object, which needs no marshalling.
/// </summary>
public static unsafe class Video
{
    private const uint FirstVideo = 0xFFFFFFFC, AnyStream = 0xFFFFFFFE, AllStreams = 0xFFFFFFFE, EndOfStream = 2;
    private const double Second = 10_000_000;

    private static Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    private static Guid Subtype = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    private static Guid VideoType = new("73646976-0000-0010-8000-00aa00389b71");
    private static Guid H264 = new("34363248-0000-0010-8000-00aa00389b71");
    private static Guid Rgb32 = new("00000016-0000-0010-8000-00aa00389b71");
    private static Guid Bitrate = new("20332624-fb0d-4d9e-bd0d-cbf6786c102e");
    private static Guid Interlace = new("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
    private static Guid FrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d");
    private static Guid FrameRate = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
    private static Guid Aspect = new("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");
    private static Guid Stride = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
    private static Guid Processing = new("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d");
    private static Guid DecodeTime = new("73a954d4-09e2-4861-befc-94bd97c08e6e");

    [DllImport("mfplat.dll")] private static extern int MFStartup(uint version, uint flags);
    [DllImport("mfplat.dll")] private static extern int MFCreateAttributes(nint* made, uint size);
    [DllImport("mfplat.dll")] private static extern int MFCreateMediaType(nint* made);
    [DllImport("mfplat.dll")] private static extern int MFCreateSample(nint* made);
    [DllImport("mfplat.dll")] private static extern int MFCreateMemoryBuffer(uint length, nint* made);
    [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)]
    private static extern int MFCreateSourceReaderFromURL(string url, nint attributes, nint* made);
    [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)]
    private static extern int MFCreateSinkWriterFromURL(string url, nint stream, nint attributes, nint* made);

    private static readonly Lazy<bool> Started = new(() =>
    {
        Check(MFStartup(0x00020070, 0));
        return true;
    });

    private static void Check(int result)
    {
        if (result < 0) throw new InvalidDataException($"Windows could not work with this video (0x{result:X8}).");
    }

    private static void* At(nint obj, int slot) => (*(void***)obj)[slot];
    private static void Release(nint obj) { if (obj != 0) Marshal.Release(obj); }

    // IMFAttributes, which media types and samples are too.
    private static void Set(nint of, Guid key, uint value)
    {
        Check(((delegate* unmanaged[Stdcall]<nint, Guid*, uint, int>)At(of, 21))(of, &key, value));
    }

    private static void Set(nint of, Guid key, ulong value)
    {
        Check(((delegate* unmanaged[Stdcall]<nint, Guid*, ulong, int>)At(of, 22))(of, &key, value));
    }

    private static void Set(nint of, Guid key, Guid value)
    {
        Check(((delegate* unmanaged[Stdcall]<nint, Guid*, Guid*, int>)At(of, 24))(of, &key, &value));
    }

    private static ulong? Number(nint of, Guid key)
    {
        ulong value;
        return ((delegate* unmanaged[Stdcall]<nint, Guid*, ulong*, int>)At(of, 8))(of, &key, &value) < 0 ? null : value;
    }

    private static nint Reader(string path, bool decode)
    {
        _ = Started.Value;
        nint attributes = 0, reader = 0;
        try
        {
            if (decode)
            {
                Check(MFCreateAttributes(&attributes, 1));
                Set(attributes, Processing, 1u);
            }
            Check(MFCreateSourceReaderFromURL(Path.GetFullPath(path), attributes, &reader));
            return reader;
        }
        finally { Release(attributes); }
    }

    private static void Seek(nint reader, double seconds)
    {
        // A PROPVARIANT holding VT_I8.
        var position = stackalloc long[3];
        position[0] = 20;
        position[1] = (long)(seconds * Second);
        position[2] = 0;
        var format = Guid.Empty;
        Check(((delegate* unmanaged[Stdcall]<nint, Guid*, long*, int>)At(reader, 8))(reader, &format, position));
    }

    private static nint Next(nint reader, uint stream, out uint from, out uint flags, out long time)
    {
        uint actual, said;
        long stamp;
        nint sample;
        Check(((delegate* unmanaged[Stdcall]<nint, uint, uint, uint*, uint*, long*, nint*, int>)At(reader, 9))(
            reader, stream, 0, &actual, &said, &stamp, &sample));
        (from, flags, time) = (actual, said, stamp);
        return sample;
    }

    /// <summary>
    /// Writes the part of an MP4 between two times to another file, without encoding it again. It can only start at
    /// a key frame, so it starts at the last one not after the time asked. Returns where it did start.
    /// </summary>
    public static double Trim(string source, string target, double from, double to)
    {
        if (!(to > from) || from < 0) throw new InvalidDataException("Nothing would be left.");
        var reader = Reader(source, decode: false);
        nint writer = 0;
        try
        {
            _ = Started.Value;
            Check(MFCreateSinkWriterFromURL(Path.GetFullPath(target), 0, 0, &writer));
            var streams = new List<uint>();
            var video = -1;
            for (uint stream = 0; stream < 16; stream++)
            {
                nint type;
                if (((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, int>)At(reader, 5))(reader, stream, 0, &type) < 0) break;
                try
                {
                    var key = MajorType;
                    Guid major;
                    Check(((delegate* unmanaged[Stdcall]<nint, Guid*, Guid*, int>)At(type, 10))(type, &key, &major));
                    if (major == VideoType && video < 0) video = (int)stream;
                    Check(((delegate* unmanaged[Stdcall]<nint, uint, uint*, nint, int>)At(reader, 7))(reader, stream, null, type));
                    uint index;
                    Check(((delegate* unmanaged[Stdcall]<nint, nint, uint*, int>)At(writer, 3))(writer, type, &index));
                    Check(((delegate* unmanaged[Stdcall]<nint, uint, nint, nint, int>)At(writer, 4))(writer, index, type, 0));
                    streams.Add(stream);
                }
                finally { Release(type); }
            }
            if (video < 0) throw new InvalidDataException("The file has no video.");
            Check(((delegate* unmanaged[Stdcall]<nint, int>)At(writer, 5))(writer));
            Seek(reader, from);

            long? begins = null;
            var done = new HashSet<uint>();
            var written = 0;
            while (done.Count < streams.Count)
            {
                var sample = Next(reader, AnyStream, out var stream, out var flags, out var time);
                if ((flags & EndOfStream) != 0) done.Add(stream);
                if (sample == 0) continue;
                try
                {
                    if (stream == video) begins ??= time;
                    if (time >= (long)(to * Second)) { done.Add(stream); continue; }
                    // Sound from before the first picture kept is left out.
                    if (done.Contains(stream) || begins is not { } start || time < start) continue;
                    Check(((delegate* unmanaged[Stdcall]<nint, long, int>)At(sample, 36))(sample, time - start));
                    if (Number(sample, DecodeTime) is { } decode) Set(sample, DecodeTime, (ulong)((long)decode - start));
                    Check(((delegate* unmanaged[Stdcall]<nint, uint, nint, int>)At(writer, 6))(
                        writer, (uint)streams.IndexOf(stream), sample));
                    written++;
                }
                finally { Release(sample); }
            }
            if (written == 0) throw new InvalidDataException("Nothing would be left.");
            Check(((delegate* unmanaged[Stdcall]<nint, int>)At(writer, 11))(writer));
            return begins!.Value / Second;
        }
        finally
        {
            Release(writer);
            Release(reader);
        }
    }

    /// <summary>The picture at a time, as a PNG.</summary>
    public static byte[] Frame(string source, double seconds)
    {
        var reader = Reader(source, decode: true);
        nint wanted = 0, current = 0, kept = 0;
        try
        {
            Check(MFCreateMediaType(&wanted));
            Set(wanted, MajorType, VideoType);
            Set(wanted, Subtype, Rgb32);
            Check(((delegate* unmanaged[Stdcall]<nint, uint, uint*, nint, int>)At(reader, 7))(reader, FirstVideo, null, wanted));
            Seek(reader, Math.Max(0, seconds));
            for (var i = 0; i < 600; i++)
            {
                var sample = Next(reader, FirstVideo, out _, out var flags, out var time);
                if (sample != 0)
                {
                    Release(kept);
                    kept = sample;
                    if (time >= (long)(seconds * Second)) break;
                }
                if ((flags & EndOfStream) != 0) break;
            }
            if (kept == 0) throw new InvalidDataException("No picture at that time.");
            Check(((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)At(reader, 6))(reader, FirstVideo, &current));
            var size = Number(current, FrameSize) ?? throw new InvalidDataException("The picture has no size.");
            var (width, height) = ((int)(size >> 32), (int)(size & 0xFFFFFFFF));
            uint declared;
            var key = Stride;
            var stride = ((delegate* unmanaged[Stdcall]<nint, Guid*, uint*, int>)At(current, 7))(current, &key, &declared) < 0
                ? width * 4 : unchecked((int)declared);

            nint buffer;
            Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)At(kept, 41))(kept, &buffer));
            try
            {
                byte* data;
                uint most, length;
                Check(((delegate* unmanaged[Stdcall]<nint, byte**, uint*, uint*, int>)At(buffer, 3))(buffer, &data, &most, &length));
                using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque));
                // A decoder may pad the rows below the picture, so the row length is what is declared.
                var row = Math.Max(Math.Abs(stride), width * 4);
                for (var y = 0; y < height; y++)
                {
                    var at = (long)(stride < 0 ? height - 1 - y : y) * row;
                    if (at + width * 4 > length) continue;
                    Buffer.MemoryCopy(data + at, (byte*)bitmap.GetPixels() + y * bitmap.RowBytes, width * 4, width * 4);
                }
                Check(((delegate* unmanaged[Stdcall]<nint, int>)At(buffer, 4))(buffer));
                using var picture = SKImage.FromBitmap(bitmap);
                using var png = picture.Encode(SKEncodedImageFormat.Png, 100);
                return png.ToArray();
            }
            finally { Release(buffer); }
        }
        finally
        {
            Release(kept);
            Release(current);
            Release(wanted);
            Release(reader);
        }
    }

    /// <summary>Writes pictures, one after another, to an H.264 MP4 with no sound.</summary>
    public sealed class Writer : IDisposable
    {
        private readonly nint writer;
        private readonly uint stream;
        private readonly int length;
        private readonly long duration;
        private long frames;
        private bool finished;

        /// <param name="width">Even, as the encoder requires.</param>
        public Writer(string path, int width, int height, int perSecond)
        {
            if (width < 16 || height < 16 || width % 2 != 0 || height % 2 != 0 || perSecond is < 1 or > 60)
                throw new ArgumentOutOfRangeException(nameof(width), "A video has an even width and height.");
            _ = Started.Value;
            (length, duration) = (width * height * 4, (long)(Second / perSecond));
            nint made = 0, output = 0, input = 0;
            try
            {
                Check(MFCreateSinkWriterFromURL(Path.GetFullPath(path), 0, 0, &made));
                Check(MFCreateMediaType(&output));
                Check(MFCreateMediaType(&input));
                foreach (var (type, kind) in new[] { (output, H264), (input, Rgb32) })
                {
                    Set(type, MajorType, VideoType);
                    Set(type, Subtype, kind);
                    Set(type, Interlace, 2u);
                    Set(type, FrameSize, (ulong)width << 32 | (uint)height);
                    Set(type, FrameRate, (ulong)perSecond << 32 | 1);
                    Set(type, Aspect, 1UL << 32 | 1);
                }
                Set(output, Bitrate, (uint)Math.Clamp((long)width * height * perSecond / 8, 500_000, 8_000_000));
                // Rows from the top down.
                Set(input, Stride, (uint)(width * 4));
                uint index;
                Check(((delegate* unmanaged[Stdcall]<nint, nint, uint*, int>)At(made, 3))(made, output, &index));
                Check(((delegate* unmanaged[Stdcall]<nint, uint, nint, nint, int>)At(made, 4))(made, index, input, 0));
                Check(((delegate* unmanaged[Stdcall]<nint, int>)At(made, 5))(made));
                (writer, stream) = (made, index);
                made = 0;
            }
            finally
            {
                Release(input);
                Release(output);
                Release(made);
            }
        }

        /// <param name="bgra">The whole picture, four bytes a pixel.</param>
        public void Add(ReadOnlySpan<byte> bgra)
        {
            if (bgra.Length != length) throw new ArgumentException("The picture has another size.", nameof(bgra));
            nint buffer = 0, sample = 0;
            try
            {
                Check(MFCreateMemoryBuffer((uint)length, &buffer));
                byte* data;
                Check(((delegate* unmanaged[Stdcall]<nint, byte**, uint*, uint*, int>)At(buffer, 3))(buffer, &data, null, null));
                bgra.CopyTo(new Span<byte>(data, length));
                Check(((delegate* unmanaged[Stdcall]<nint, int>)At(buffer, 4))(buffer));
                Check(((delegate* unmanaged[Stdcall]<nint, uint, int>)At(buffer, 6))(buffer, (uint)length));
                Check(MFCreateSample(&sample));
                Check(((delegate* unmanaged[Stdcall]<nint, nint, int>)At(sample, 42))(sample, buffer));
                Check(((delegate* unmanaged[Stdcall]<nint, long, int>)At(sample, 36))(sample, frames * duration));
                Check(((delegate* unmanaged[Stdcall]<nint, long, int>)At(sample, 38))(sample, duration));
                Check(((delegate* unmanaged[Stdcall]<nint, uint, nint, int>)At(writer, 6))(writer, stream, sample));
                frames++;
            }
            finally
            {
                Release(sample);
                Release(buffer);
            }
        }

        public void Finish()
        {
            if (finished) return;
            finished = true;
            Check(((delegate* unmanaged[Stdcall]<nint, int>)At(writer, 11))(writer));
        }

        public void Dispose() => Release(writer);
    }
}
