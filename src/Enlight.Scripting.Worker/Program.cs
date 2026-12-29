using System.Net.Sockets;
using Jint;

// One request per isolated process. These diagnostic options are only used by the F05 probe.
if (args is ["--probe", var file, var port])
{
    var denied = 0;
    try { File.ReadAllText(file); } catch (UnauthorizedAccessException) { denied++; }
    try { File.WriteAllText(file + ".copy", "probe"); } catch (UnauthorizedAccessException) { denied++; }
    using var client = new TcpClient();
    try { await client.ConnectAsync("127.0.0.1", int.Parse(port)).WaitAsync(TimeSpan.FromSeconds(2)); }
    catch (TimeoutException) { denied++; } // Host independently checks the live listener for a connection.
    catch (SocketException e) when (e.SocketErrorCode == SocketError.AccessDenied) { denied++; }
    Console.WriteLine(denied == 3 ? "denied" : "unexpected access");
    return;
}
if (args is ["--hang"]) { Thread.Sleep(Timeout.Infinite); return; }
if (args is ["--exit"]) return;
if (args.Length != 0) throw new ArgumentException();

var input = new char[4097];
var count = Console.In.ReadBlock(input, 0, input.Length);
if (count is 0 or > 4096) return;
using var engine = new Engine(o => o.MaxStatements(10000).LimitRecursion(32)
    .LimitMemory(4_000_000).TimeoutInterval(TimeSpan.FromSeconds(1)));
try
{
    var value = engine.Evaluate(new string(input, 0, count));
    if (value.IsString() && value.AsString().Length <= 4096)
        Console.Write(value.AsString());
}
catch (Jint.JintException)
{
    Environment.ExitCode = 1;
}
