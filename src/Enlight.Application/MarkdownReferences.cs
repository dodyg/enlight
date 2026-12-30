using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Enlight.Contracts;

namespace Enlight.Application;

/// <summary>
/// What a text component names by identity: pictures of the course (<c>asset://</c>), activities (a
/// <c>:::component</c> directive) and lessons. Copies of a course part must name the copies.
/// </summary>
public static partial class MarkdownReferences
{
    public const string AssetScheme = "asset://";

    [GeneratedRegex(@"asset://([0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12})", RegexOptions.IgnoreCase)]
    private static partial Regex AssetAddress();

    public static string Directive(Guid component) => $":::component id=\"{component:D}\"\n:::";

    /// <summary>The assets the Markdown of a text component names; empty for any other activity.</summary>
    public static Guid[] Assets(Activity? activity) =>
        [.. Sources(activity).SelectMany(t => AssetAddress().Matches(t)).Select(m => Guid.Parse(m.Groups[1].Value)).Distinct()];

    /// <summary>The activity with each old identity its text names replaced by the new one.</summary>
    public static Activity? Remap(Activity? activity, IReadOnlyDictionary<Guid, Guid> ids)
    {
        if (!Formatted(activity) || Parse(activity!) is not { } payload) return activity;
        var changed = false;
        foreach (var name in new[] { "text", "detail" })
        {
            if (payload[name] is not JsonValue value || !value.TryGetValue<string>(out var text)) continue;
            var next = text;
            foreach (var (old, made) in ids)
                if (old != made) next = next.Replace(old.ToString("D"), made.ToString("D"), StringComparison.OrdinalIgnoreCase);
            if (next == text) continue;
            payload[name] = next;
            changed = true;
        }
        return changed ? activity! with { Payload = System.Text.Encoding.UTF8.GetBytes(payload.ToJsonString()) } : activity;
    }

    private static bool Formatted(Activity? activity) =>
        activity is { ModuleId: LearnerContract.TextModule, SchemaVersion: MarkdownTextData.Schema };

    private static JsonObject? Parse(Activity activity)
    {
        try { return JsonNode.Parse(activity.Payload) as JsonObject; }
        catch (JsonException) { return null; }
    }

    private static IEnumerable<string> Sources(Activity? activity)
    {
        if (!Formatted(activity) || Parse(activity!) is not { } payload) yield break;
        foreach (var name in new[] { "text", "detail" })
            if (payload[name] is JsonValue value && value.TryGetValue<string>(out var text)) yield return text;
    }
}
