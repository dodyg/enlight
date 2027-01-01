using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.Json;

namespace Enlight.Scripting.Hosting;

public sealed record WorkerLimits
{
    public TimeSpan Time { get; init; } = TimeSpan.FromSeconds(5);
    public int MessageCharacters { get; init; } = 1 << 20;
    public int Calls { get; init; } = 100;
    public int Statements { get; init; } = 1_000_000;
    public long Memory { get; init; } = 32L << 20;
    public int Recursion { get; init; } = 64;
    public long ProcessMemory { get; init; } = 256L << 20;
}

/// <param name="Category"><c>containment</c>, <c>time-limit</c>, <c>message</c>, <c>script</c> or <c>stopped</c>.</param>
public sealed class ModuleWorkerException(string category, string message) : Exception(message)
{
    public string Category => category;
}

/// <summary>Why the host does not do what a script asked. The script is given the message.</summary>
public sealed class BrokerDeniedException(string message) : Exception(message);

/// <summary>
/// Runs one function in a new sandboxed worker and answers what it asks. There is no fallback: where
/// the sandbox cannot be set up, nothing runs.
/// </summary>
[SupportedOSPlatform("windows")]
public static class ModuleWorker
{
    /// <param name="broker">Takes a method and its arguments as JSON and returns a JSON value.</param>
    /// <returns>What the function returned, as JSON.</returns>
    /// <exception cref="ModuleWorkerException">The run did not end with a result.</exception>
    public static string Run(
        string worker, string code, string fileName, string kind, string id, string argument,
        Func<string, string, string> broker, WorkerLimits limits, CancellationToken cancellation = default)
    {
        var first = JsonSerializer.Serialize(
            new ModuleRequest(ModuleProtocol.Version, code, fileName, kind, id, argument,
                limits.Statements, limits.Memory, limits.Recursion, limits.MessageCharacters),
            ProtocolJson.Default.ModuleRequest);
        if (first.Length > limits.MessageCharacters)
        {
            throw new ModuleWorkerException("message", "The request is too large for a module.");
        }

        SandboxedProcess process;
        try
        {
            process = SandboxedProcess.Start(worker, [ModuleProtocol.Argument], limits.ProcessMemory);
        }
        catch (Exception error) when (error is Win32Exception or COMException or IOException
                                          or UnauthorizedAccessException or InvalidOperationException)
        {
            throw new ModuleWorkerException("containment", "The module sandbox could not be started.");
        }

        using (process)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            using var killed = deadline.Token.Register(process.Kill);
            deadline.CancelAfter(limits.Time);
            ModuleWorkerException Ended() =>
                cancellation.IsCancellationRequested ? new("stopped", "The module was stopped.")
                : deadline.IsCancellationRequested ? new("time-limit", "The module took too long.")
                : new("script", "The module worker ended unexpectedly.");
            try
            {
                process.Input.WriteLine(first);
                var calls = 0;
                while (ModuleProtocol.ReadLine(process.Output, limits.MessageCharacters) is { } line)
                {
                    var message = JsonSerializer.Deserialize(line, ProtocolJson.Default.WorkerMessage);
                    if (message is not { Version: ModuleProtocol.Version })
                    {
                        throw new ModuleWorkerException("message", "The worker speaks another protocol version.");
                    }

                    if (message.Type == "done")
                    {
                        return deadline.IsCancellationRequested ? throw Ended()
                            : message.Error is { } failed ? throw new ModuleWorkerException("script", failed)
                            : message.Json ?? "null";
                    }

                    if (message.Type != "call" || ++calls > limits.Calls)
                    {
                        throw new ModuleWorkerException("message", "The module sent too many or unknown messages.");
                    }

                    var answer = JsonSerializer.Serialize(
                        Answer(broker, message, limits.MessageCharacters), ProtocolJson.Default.WorkerMessage);
                    process.Input.WriteLine(answer);
                }

                throw Ended();
            }
            catch (InvalidDataException error)
            {
                throw new ModuleWorkerException("message", error.Message);
            }
            catch (JsonException)
            {
                throw new ModuleWorkerException("message", "The worker sent a message that was not understood.");
            }
            catch (Exception error) when (error is IOException or ObjectDisposedException)
            {
                throw Ended();
            }
        }
    }

    private static WorkerMessage Answer(Func<string, string, string> broker, WorkerMessage call, int limit)
    {
        try
        {
            var value = broker(call.Method ?? "", call.Json ?? "[]");
            // Escaping can make the line several times as long as the value.
            var reply = new WorkerMessage(ModuleProtocol.Version, "result", call.Id, Json: value);
            return JsonSerializer.Serialize(reply, ProtocolJson.Default.WorkerMessage).Length <= limit
                ? reply
                : new(ModuleProtocol.Version, "result", call.Id, Error: "The answer is too large for a module.");
        }
        catch (BrokerDeniedException error)
        {
            return new(ModuleProtocol.Version, "result", call.Id, Error: error.Message);
        }
    }
}
