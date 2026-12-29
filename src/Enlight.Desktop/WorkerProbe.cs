using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using Enlight.Scripting.Hosting;

[SupportedOSPlatform("windows")]
internal static class WorkerProbe
{
    const long MemoryLimit = 256L * 1024 * 1024;
    static readonly string Worker = Path.Combine(AppContext.BaseDirectory, "scripts", "Enlight.Scripting.Worker.exe");

    private static string Exchange(string[] arguments, string source, int timeout = 10000)
    {
        using var process = SandboxedProcess.Start(Worker, arguments, MemoryLimit);
        var work = Task.Run(() =>
        {
            process.Input.Write(source);
            process.Input.Close();
            var reply = new char[4097];
            int count = process.Output.ReadBlock(reply, 0, reply.Length);
            if (count > 4096) throw new InvalidDataException();
            return new string(reply, 0, count).TrimEnd('\r', '\n');
        });
        try { return work.WaitAsync(TimeSpan.FromMilliseconds(timeout)).GetAwaiter().GetResult(); }
        catch (TimeoutException)
        {
            process.Kill();
            try { work.GetAwaiter().GetResult(); } catch (IOException) { }
            throw;
        }
    }

    public static bool CheckRecovery(bool missing)
    {
        if (missing)
        {
            if (File.Exists(Worker)) return false;
            try { Exchange([], "'unexpected'"); }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException ||
                e is System.ComponentModel.Win32Exception { NativeErrorCode: 2 or 3 })
            {
                return true;
            }
            return false;
        }
        if (Exchange([], "'ready'") != "ready") return false;
        try { Exchange(["--hang"], "", 500); return false; }
        catch (TimeoutException) { }
        return Exchange([], "'recovered'") == "recovered";
    }

    public static int Run()
    {
        if (Exchange([], "'lesson-' + (3 + 2)") != "lesson-5") return 10;
        Console.WriteLine("Jint exchange passed");
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var file = Path.GetTempFileName();
        try
        {
            string port = ((IPEndPoint)listener.LocalEndpoint).Port.ToString();
            var result = Exchange(["--probe", file, port], "");
            if (result != "denied" || listener.Pending() || File.Exists(file + ".copy")) return 11;
        }
        finally
        {
            File.Delete(file);
            File.Delete(file + ".copy");
        }
        Console.WriteLine("File read, write and loopback denied");
        if (Exchange(["--exit"], "") != "") return 12;
        try { Exchange(["--hang"], "", 500); return 13; }
        catch (TimeoutException) { }
        try
        {
            using var failed = SandboxedProcess.Start(Worker + ".missing", [], MemoryLimit);
            return 14;
        }
        catch (System.ComponentModel.Win32Exception) { }
        SandboxedProcess.ProbeJobFailure(Worker);
        if (Exchange([], "'recovered'") != "recovered") return 15;
        Console.WriteLine("Exit, timeout, failed launch, failed containment and recovery passed");
        return 0;
    }
}
