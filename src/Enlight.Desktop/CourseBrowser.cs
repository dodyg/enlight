using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Starling.Common.Image;
using Starling.Engine;

/// <summary>
/// The published player in a Starling page, served from local folders: nothing is read from a network. The editor
/// runs scripts in it by handing them to the page's own loader, and hears back through the console. Every call is
/// queued and runs on the one task that owns the page.
/// </summary>
internal sealed class CourseBrowser : IAsyncDisposable
{
    private const string Origin = "preview.enlight.invalid";
    private const string Said = "enlight-pick:";
    // Asks the editor for scripts, one batch at a time. Only the preview is served this.
    private const string Loader = """
        (function poll(){const s=document.createElement('script');s.src='host/run.js?'+Math.random();
        s.onload=s.onerror=()=>{s.remove();setTimeout(poll,100)};document.head.append(s)})();
        """;

    private readonly string player;
    private readonly ConcurrentQueue<Func<PageSession, Task>> work = new();
    private readonly CancellationTokenSource stop = new();
    private readonly Lock gate = new();
    private string? show, mark;
    private volatile string assets = "", modules = "";
    private readonly Task pump;
    private int status, heard;
    private ulong drawn;
    private bool dirty = true;
    private int width = 800, height = 600;

    /// <summary>A new frame as opaque RGBA, raised from the browser's task.</summary>
    public event Action<int, int, byte[]>? Frame;
    /// <summary>The ID of a part clicked in the player, raised from the browser's task.</summary>
    public event Action<Guid>? Picked;

    public CourseBrowser(string player)
    {
        this.player = player;
        pump = Task.Run(Pump);
    }

    /// <summary>0 while starting, 1 when ready, negative when it failed.</summary>
    public int Status => Volatile.Read(ref status);
    /// <summary>What went wrong, when <see cref="Status"/> is negative.</summary>
    public string Problem { get; private set; } = "";

    public void Show(string assetFolder, string moduleFolder, string code)
    {
        (assets, modules) = (assetFolder, moduleFolder);
        lock (gate) show = code;
    }

    /// <summary>Runs beside the player. Only the latest waits, so a slow page is not flooded.</summary>
    /// <param name="code">Ends with <see cref="PreviewScript.Pick"/>, whose answer is raised as <see cref="Picked"/>.</param>
    public void Mark(string code)
    {
        var before = code[..^PreviewScript.Pick.Length];
        lock (gate) mark = $"{before};{{const id={PreviewScript.Pick};if(id)console.log('{Said}'+id)}}";
    }

    public void Resize(int w, int h, double scale) => work.Enqueue(async page =>
    {
        (width, height) = (Math.Max(1, w), Math.Max(1, h));
        await page.SetDeviceScaleAsync(scale, stop.Token);
        await page.ResizeAsync(new ViewportSize(width, height), stop.Token);
        dirty = true;
    });

    public void Move(double x, double y) => Input(page => page.MoveAsync(x, y, stop.Token));
    public void Down(double x, double y, bool shift, bool ctrl) =>
        Input(page => page.MouseDownAsync(x, y, MouseButton.Primary, shift, ctrl, false, false, stop.Token));
    public void Up(double x, double y, bool shift, bool ctrl) =>
        Input(page => page.MouseUpAsync(x, y, MouseButton.Primary, shift, ctrl, false, false, stop.Token));
    public void Wheel(double x, double y, double dx, double dy) =>
        Input(page => page.ScrollAsync(x, y, dx, dy, stop.Token));
    /// <param name="key">A DOM key name, such as Tab, Enter, ArrowDown or a character.</param>
    public void Press(string key, bool shift, bool ctrl, bool alt) =>
        Input(page => page.PressKeyAsync(key, shift, ctrl, alt, false, stop.Token));
    public void Focus(bool on) =>
        Input(page => page.SetFocusAsync(on ? PageFocus.Focused : PageFocus.Unfocused, stop.Token));

    private void Input(Func<Task> action) => work.Enqueue(_ => action());
    private void Input(Func<PageSession, Task> action) => work.Enqueue(async page =>
    {
        await action(page);
        dirty = true;
    });

    private async Task Pump()
    {
        try
        {
            await using var page = new PageSession(new RenderOptions(new ViewportSize(width, height), 16)
            {
                HttpTransport = new Local(this),
            });
            await page.NavigateAsync($"https://{Origin}/preview.html?inline", stop.Token);
            Volatile.Write(ref status, 1);
            var quiet = 0;
            while (!stop.IsCancellationRequested)
            {
                while (work.TryDequeue(out var next)) await next(page);
                await page.AdvanceAsync(stop.Token);
                Hear(await page.GetConsoleAsync(stop.Token));
                await Paint(page);
                quiet = work.IsEmpty ? quiet + 1 : 0;
                await Task.Delay(quiet > 60 ? 50 : 16, stop.Token);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception error)
        {
            Problem = error.Message;
            Volatile.Write(ref status, -1);
        }
    }

    private void Hear(IReadOnlyList<PageConsoleEntry> entries)
    {
        // The engine keeps a bounded log, so a shorter one has started again.
        if (entries.Count < heard) heard = 0;
        for (; heard < entries.Count; heard++)
        {
            var text = entries[heard].ToString() ?? "";
            var at = text.IndexOf(Said, StringComparison.Ordinal);
            if (at >= 0 && text.Length >= at + Said.Length + 36
                && Guid.TryParse(text.AsSpan(at + Said.Length, 36), out var id))
                Picked?.Invoke(id);
        }
    }

    private async Task Paint(PageSession page)
    {
        using var lease = await page.BitmapOutput.AcquireAsync(stop.Token);
        var pixels = lease.View.Rgba.ToArray();
        var hash = System.IO.Hashing.XxHash3.HashToUInt64(pixels);
        if (hash == drawn && !dirty) return;
        (drawn, dirty) = (hash, false);
        Frame?.Invoke(lease.View.Width, lease.View.Height, pixels);
    }

    // The local file behind a path, or null.
    private string? FileFor(string path)
    {
        if (path.Length == 0 || path.Contains("..") || path[0] == '/'
            || !path.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '/' or '-' or '_')) return null;
        foreach (var (prefix, folder) in new[] { ("assets/", assets), ("modules/", modules) })
            if (path.StartsWith(prefix, StringComparison.Ordinal))
            {
                var name = path[prefix.Length..];
                return folder.Length == 0 || name.Contains('/') ? null : Path.Combine(folder, name);
            }
        return Path.Combine(player, path);
    }

    private static string TypeOf(string path) => Path.GetExtension(path) switch
    {
        ".html" => "text/html", ".js" => "text/javascript", ".css" => "text/css", ".json" => "application/json",
        ".png" => "image/png", ".jpg" => "image/jpeg", ".webp" => "image/webp", ".mp3" => "audio/mpeg",
        ".mp4" => "video/mp4", ".wav" => "audio/wav", ".vtt" => "text/vtt", ".txt" => "text/plain",
        ".pdf" => "application/pdf", ".docx" or ".xlsx" or ".pptx" => "application/octet-stream",
        _ => "application/octet-stream",
    };

    private byte[]? Answer(string host, string path, out string type)
    {
        type = "text/javascript";
        if (host != Origin) return null;
        if (path == "host/loader.js") return Encoding.UTF8.GetBytes(Loader);
        if (path == "host/run.js")
        {
            string? code;
            // The course first, so that what marks a part runs against it.
            lock (gate) (code, show, mark) = ((show is null ? "" : show + ";") + mark, null, null);
            return Encoding.UTF8.GetBytes(code);
        }
        if (FileFor(path) is not { } file || !File.Exists(file)) return null;
        type = TypeOf(file);
        var bytes = File.ReadAllBytes(file);
        if (path != "preview.html") return bytes;
        // A module, so that it runs after the page's own script has made what the editor calls.
        return Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(bytes).Replace("</body>",
            "<script type=\"module\" src=\"host/loader.js\"></script></body>", StringComparison.Ordinal));
    }

    // Every request, the frames' included, is answered here: a local file or a refusal.
    private sealed class Local(CourseBrowser browser) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            var address = request.RequestUri!;
            var body = browser.Answer(address.Host, address.AbsolutePath.TrimStart('/'), out var type);
            var response = new HttpResponseMessage(body is null ? HttpStatusCode.NotFound : HttpStatusCode.OK)
            {
                RequestMessage = request, Content = new ByteArrayContent(body ?? []),
            };
            response.Content.Headers.ContentType = new(type);
            response.Headers.CacheControl = new() { NoStore = true };
            response.Headers.Add("X-Content-Type-Options", "nosniff");
            return Task.FromResult(response);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await stop.CancelAsync();
        await pump;
        stop.Dispose();
    }
}
