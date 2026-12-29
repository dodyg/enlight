using System.Text;
using System.Text.Json.Serialization;

namespace Enlight.Scripting.Hosting;

/// <summary>The first line the host writes: which function of which code to run.</summary>
/// <param name="Kind">The kind of contribution, in lower case.</param>
/// <param name="Argument">JSON.</param>
public sealed record ModuleRequest(
    int Version, string Code, string FileName, string Kind, string Id, string Argument,
    int Statements, long Memory, int Recursion, int MessageCharacters);

/// <summary>
/// Every later line. The worker writes <c>call</c> to ask the host for something and <c>done</c> once;
/// the host answers each call with <c>result</c>.
/// </summary>
public sealed record WorkerMessage(
    int Version, string Type, int Id = 0, string? Method = null, string? Json = null, string? Error = null);

/// <summary>The versioned messages between the host and a module worker, one JSON object on each line.</summary>
public static class ModuleProtocol
{
    public const int Version = 1;

    /// <summary>The argument of the worker that selects this protocol.</summary>
    public const string Argument = "--module";

    /// <summary>A line, or null when the stream ended. Never reads far past the limit.</summary>
    /// <exception cref="InvalidDataException">The line is longer than allowed.</exception>
    public static string? ReadLine(TextReader reader, int limit)
    {
        var line = new StringBuilder();
        while (true)
        {
            var next = reader.Read();
            if (next < 0)
            {
                return null;
            }

            if (next == '\n')
            {
                return line.ToString();
            }

            if (line.Length == limit)
            {
                throw new InvalidDataException("A message is too large.");
            }

            line.Append((char)next);
        }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false,
    RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(ModuleRequest))]
[JsonSerializable(typeof(WorkerMessage))]
public partial class ProtocolJson : JsonSerializerContext;
