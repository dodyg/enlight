# Drafts for voltern-org/starling (not posted)

## Draft 1: bug report

**Title:** Module imports inside a cross-origin iframe are requested as the top page, so the graph stops loading

Starling.Engine 0.10.0, .NET SDK 11.0.101, Windows 11 ARM64.

In a cross-origin frame, a module imported by another module is requested with the **top page's** origin and referrer instead of the frame's. The server sees `Origin: https://a.invalid` for a file of the frame's own origin, `https://b.invalid`. Without `Access-Control-Allow-Origin` the response is refused, so the next import is never requested and nothing runs. No error reaches `GetConsoleAsync`.

**Expected:** the whole graph loads with the frame's origin, as the frame's own `<script type="module">` does.

**Actual output**

```
top document: requested /t.html /one.js /two.js /three.js | console: [Log] ran all three
same-origin frame: requested /t.html /f.html /one.js /two.js /three.js | console: [Log] ran all three
  /f.html Origin= Referer=https://a.invalid/
  /one.js Origin= Referer=https://b.invalid/f.html
  /two.js Origin=https://a.invalid Referer=https://a.invalid/
cross-origin frame: requested /t.html /f.html /one.js /two.js | console:
```

`one.js`, named by the frame's script tag, has the frame's referrer. `two.js`, imported by it, already has the top page's, and `three.js` is never requested.

Adding `Access-Control-Allow-Origin: *` to the responses makes `three.js` load and the script run, which fits the diagnosis. In a same-origin frame the imports also carry the top page's URL as referrer, though they load.

I have not built `main`, so I don't know whether this still happens there.

`repro.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net11.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup>
  <ItemGroup><PackageReference Include="Starling.Engine" Version="0.10.0" /></ItemGroup>
</Project>
```

Restoring needs the Six Labors feed (see #382). No network is used at run time: `HttpTransport` answers every request.

`Program.cs`:

```csharp
using System.Net;
using Starling.Engine;

// one.js imports two.js, which imports three.js
foreach (var (name, frame) in new[] { ("top document", ""), ("same-origin frame", "https://a.invalid/f.html"),
    ("cross-origin frame", "https://b.invalid/f.html") })
{
    var asked = new List<string>();
    await using var page = await Open(uri =>
    {
        asked.Add(uri.AbsolutePath);
        return uri.AbsolutePath switch
        {
            "/t.html" => (frame == "" ? "<script type=module src=one.js></script>" : $"<iframe src='{frame}'></iframe>", "text/html"),
            "/f.html" => ("<script type=module src=one.js></script>", "text/html"),
            "/one.js" => ("import {b} from './two.js'; console.log('ran', b)", "text/javascript"),
            "/two.js" => ("import {c} from './three.js'; export const b = c", "text/javascript"),
            "/three.js" => ("export const c = 'all three'", "text/javascript"),
            _ => ("", "text/plain"),
        };
    });
    var said = (await page.GetConsoleAsync()).Select(e => e.Message);
    Console.WriteLine($"{name}: requested {string.Join(" ", asked)} | console: {string.Join(" / ", said)}");
}

static async Task Settle(PageSession page)
{
    for (var i = 0; i < 60; i++) { await page.AdvanceAsync(); await Task.Delay(20); }
}

static async Task<PageSession> Open(Func<Uri, (string, string)> find)
{
    var page = new PageSession(new RenderOptions(new ViewportSize(400, 300), 16) { HttpTransport = new Serve(find) });
    await page.NavigateAsync("https://a.invalid/t.html");
    await Settle(page);
    return page;
}

sealed class Serve(Func<Uri, (string, string)> find) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var (body, type) = find(request.RequestUri!);
        var response = new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = request, Content = new StringContent(body) };
        response.Content.Headers.ContentType = new(type);
        if (request.RequestUri!.Host == "b.invalid")
            Console.WriteLine($"  {request.RequestUri.AbsolutePath} Origin={string.Join(",", request.Headers.TryGetValues("Origin", out var o) ? o : [])} Referer={request.Headers.Referrer}");
        return Task.FromResult(response);
    }
}
```

## Draft 2: release request

Mouse and key input into frames fails on 0.10.0, but `main` already has a change for it (26b8a2f5d, "Route pointer capture and keyboard input into focused frames"), so this asks for a release instead of reporting a bug.

**Title:** Please release the frame input routing (0.10.0 delivers no host input into iframes)

Starling.Engine 0.10.0, .NET SDK 11.0.101, Windows 11 ARM64.

On 0.10.0, `MouseDownAsync`, `MouseUpAsync`, `ClickAsync` and `PressKeyAsync` work on a page but do nothing for the same content inside an iframe, same-origin or cross-origin.

```
top document: [Log] mousedown / [Log] click / [Log] mousedown / [Log] click / [Log] keydown Tab / [Log] keydown Enter / [Log] click
same-origin frame: 
cross-origin frame:
```

26b8a2f5d on `main` appears to fix this. Could it go into the next release?

One thing to check before then: `docs/page-session.md` on `main` still says "Keys do not reach the document of a focused `iframe`, so they scroll the page", while `PageInput` says keys go to the focused frame document. One of the two looks out of date.

I have not built `main`; this is from reading the commit and docs.

`repro.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net11.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup>
  <ItemGroup><PackageReference Include="Starling.Engine" Version="0.10.0" /></ItemGroup>
</Project>
```

Restoring needs the Six Labors feed (see #382). No network is used at run time: `HttpTransport` answers every request.

`Program.cs`:

```csharp
using System.Net;
using Starling.Engine;

// The same button, as the page and inside a frame
foreach (var (name, frame) in new[] { ("top document", ""), ("same-origin frame", "https://a.invalid/f.html"),
    ("cross-origin frame", "https://b.invalid/f.html") })
{
    var button = "<style>html,body{margin:0}button{display:block;width:200px;height:60px}</style>"
        + "<button onclick=\"console.log('click')\">A</button>"
        + "<script>addEventListener('mousedown',()=>console.log('mousedown'));addEventListener('keydown',e=>console.log('keydown '+e.key))</script>";
    await using var page = await Open(uri => uri.AbsolutePath == "/f.html" || frame == "" ? (button, "text/html")
        : ($"<style>html,body{{margin:0}}iframe{{border:0;width:400px;height:300px}}</style><iframe src='{frame}'></iframe>", "text/html"));
    await page.MouseDownAsync(20, 20, MouseButton.Primary, false, false, false, false, default);
    await page.MouseUpAsync(20, 20, MouseButton.Primary, false, false, false, false, default);
    await page.ClickAsync(20.0, 20.0);
    await page.PressKeyAsync("Tab", false, false, false, false, default);
    await page.PressKeyAsync("Enter", false, false, false, false, default);
    await Settle(page);
    var said = (await page.GetConsoleAsync()).Select(e => e.Message);
    Console.WriteLine($"{name}: {string.Join(" / ", said)}");
}

static async Task Settle(PageSession page)
{
    for (var i = 0; i < 60; i++) { await page.AdvanceAsync(); await Task.Delay(20); }
}

static async Task<PageSession> Open(Func<Uri, (string, string)> find)
{
    var page = new PageSession(new RenderOptions(new ViewportSize(400, 300), 16) { HttpTransport = new Serve(find) });
    await page.NavigateAsync("https://a.invalid/t.html");
    await Settle(page);
    return page;
}

sealed class Serve(Func<Uri, (string, string)> find) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var (body, type) = find(request.RequestUri!);
        var response = new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = request, Content = new StringContent(body) };
        response.Content.Headers.ContentType = new(type);
        return Task.FromResult(response);
    }
}
```
