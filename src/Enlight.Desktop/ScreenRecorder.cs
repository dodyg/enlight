using System.Diagnostics;
using System.Runtime.InteropServices;
using Enlight.Assets;

/// <summary>
/// Records the main screen and the pointer to an MP4 with no sound, on a thread of its own, until it is stopped.
/// Narration is added with the audio tools.
/// </summary>
internal sealed unsafe class ScreenRecorder : IDisposable
{
    private const int PerSecond = 10, MostSeconds = 600, WidestPicture = 1920;

    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public uint Size; public int Width, Height; public ushort Planes, Bits; public uint Compression, ImageSize;
        public int XPerMetre, YPerMetre; public uint Used, Important;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Pointer { public uint Size, Flags; public nint Cursor; public int X, Y; }

    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern int GetCursorInfo(Pointer* pointer);
    [DllImport("user32.dll")]
    private static extern int DrawIconEx(nint dc, int x, int y, nint icon, int width, int height, uint step, nint brush, uint flags);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")]
    private static extern nint CreateDIBSection(nint dc, Header* header, uint usage, byte** bits, nint section, uint offset);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint item);
    [DllImport("gdi32.dll")] private static extern int DeleteObject(nint item);
    [DllImport("gdi32.dll")] private static extern int DeleteDC(nint dc);
    [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(nint dc, int mode);
    [DllImport("gdi32.dll")]
    private static extern int StretchBlt(nint to, int x, int y, int width, int height, nint from, int fromX, int fromY,
        int fromWidth, int fromHeight, uint operation);

    private readonly string folder = Directory.CreateTempSubdirectory("enlight-screen-").FullName;
    private readonly ManualResetEventSlim stop = new();
    private Thread? thread;
    private Exception? failed;

    public bool Recording => thread is not null;
    public string File => Path.Combine(folder, "screen.mp4");

    public void Start()
    {
        if (thread is not null) return;
        stop.Reset();
        failed = null;
        thread = new Thread(Run) { IsBackground = true, Name = "screen recording" };
        thread.Start();
    }

    /// <summary>Ends the file. Returns why there is none, or null.</summary>
    public string? Stop()
    {
        if (thread is null) return "Nothing is being recorded.";
        stop.Set();
        thread.Join();
        thread = null;
        return failed?.Message;
    }

    private void Run()
    {
        nint screen = 0, memory = 0, bitmap = 0;
        try
        {
            var (width, height) = (GetSystemMetrics(0), GetSystemMetrics(1));
            var scale = Math.Min(1.0, (double)WidestPicture / width);
            var (w, h) = ((int)(width * scale) & ~1, (int)(height * scale) & ~1);
            screen = GetDC(0);
            memory = CreateCompatibleDC(screen);
            var header = new Header { Size = (uint)sizeof(Header), Width = w, Height = -h, Planes = 1, Bits = 32 };
            byte* bits;
            bitmap = CreateDIBSection(screen, &header, 0, &bits, 0, 0);
            if (bitmap == 0) throw new InvalidOperationException("The screen could not be read.");
            SelectObject(memory, bitmap);
            SetStretchBltMode(memory, 4);
            using var writer = new Video.Writer(File, w, h, PerSecond);
            var clock = Stopwatch.StartNew();
            for (var frame = 0; frame < MostSeconds * PerSecond && !stop.IsSet; frame++)
            {
                StretchBlt(memory, 0, 0, w, h, screen, 0, 0, width, height, 0x40CC0020);
                var pointer = new Pointer { Size = (uint)sizeof(Pointer) };
                if (GetCursorInfo(&pointer) != 0 && pointer.Flags == 1)
                    DrawIconEx(memory, (int)(pointer.X * scale), (int)(pointer.Y * scale), pointer.Cursor, 0, 0, 0, 0, 3);
                writer.Add(new ReadOnlySpan<byte>(bits, w * h * 4));
                var wait = TimeSpan.FromSeconds((frame + 1.0) / PerSecond) - clock.Elapsed;
                if (wait > TimeSpan.Zero) stop.Wait(wait);
            }
            writer.Finish();
        }
        catch (Exception error) when (error is InvalidDataException or InvalidOperationException or ArgumentException
            or IOException or DllNotFoundException)
        {
            failed = error;
        }
        finally
        {
            if (bitmap != 0) DeleteObject(bitmap);
            if (memory != 0) DeleteDC(memory);
            if (screen != 0) ReleaseDC(0, screen);
        }
    }

    public void Dispose()
    {
        if (thread is not null) Stop();
        stop.Dispose();
        try { Directory.Delete(folder, true); }
        catch (IOException) { }
    }
}
