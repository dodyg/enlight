using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Enlight.Contracts;

/// <summary>One declared property of another module's activity, as the inspector holds it.</summary>
/// <param name="Kind">text, texts, number or flag, as the module's manifest declares it.</param>
/// <param name="Text">The text, or the number as typed.</param>
internal sealed record ModuleValue(string Name, string Kind, string Text = "", bool Flag = false, string[]? Items = null)
{
    /// <summary>The most texts of one list that a learner can be given.</summary>
    public const int MostItems = 100;
    public const int MostText = 10_000;

    public bool Same(ModuleValue other) => Kind == other.Kind && Text == other.Text && Flag == other.Flag
        && (Items ?? []).SequenceEqual(other.Items ?? []);
}

/// <summary>
/// Activities of installed modules, edited through the properties each module declares. Whatever else a payload
/// holds is the module's and stays.
/// </summary>
internal sealed partial class Desk
{
    /// <summary>The trigger a new activity of the module starts with, or null when the player has none for it.</summary>
    public static string? FirstTrigger(LearnerModule module) =>
        module.Triggers.FirstOrDefault(t => t is "view" or "acknowledge" or "completed");

    /// <summary>Adds an activity of a module that this device may run, with a value for each declared property.</summary>
    public Edited InsertModule(LearnerModule module, Guid selected)
    {
        if (FirstTrigger(module) is not { } trigger)
            return Edited.Refused("The player cannot complete this kind of activity.");
        var payload = new JsonObject();
        foreach (var (name, kind) in module.Fields.OrderBy(f => f.Key, StringComparer.Ordinal))
            payload[name] = kind switch
            {
                "texts" => new JsonArray(JsonValue.Create("New item")),
                "number" => JsonValue.Create(0),
                "flag" => JsonValue.Create(false),
                _ => JsonValue.Create("New text"),
            };
        return InsertComponent(selected, module.Name, new(module.ModuleId, module.SchemaVersion,
            trigger == "completed", trigger, System.Text.Encoding.UTF8.GetBytes(payload.ToJsonString())), []);
    }

    // Null when the payload is no object, so that nothing of it can be edited safely.
    private static JsonObject? ModulePayload(Activity activity)
    {
        try
        {
            var payload = JsonNode.Parse(activity.Payload) as JsonObject;
            // A repeated property is only found when the object is first read.
            _ = payload?.Count;
            return payload;
        }
        catch (Exception error) when (error is JsonException or ArgumentException) { return null; }
    }

    // A property that is missing or of another type shows as empty.
    private static ModuleValue ReadValue(JsonObject payload, string name, string kind)
    {
        var value = payload[name];
        var found = value?.GetValueKind() ?? JsonValueKind.Undefined;
        return kind switch
        {
            "texts" => new(name, kind, Items: value is JsonArray list
                ? [.. list.Select(item => item?.GetValueKind() == JsonValueKind.String ? item.GetValue<string>() : "")]
                : []),
            "number" => new(name, kind, Text: found == JsonValueKind.Number ? value!.ToJsonString() : ""),
            "flag" => new(name, kind, Flag: found == JsonValueKind.True),
            _ => new(name, kind, Text: found == JsonValueKind.String ? value!.GetValue<string>() : ""),
        };
    }

    private static ModuleValue[]? ModuleValues(Activity activity, LearnerModule module) =>
        ModulePayload(activity) is { } payload
            ? [.. module.Fields.OrderBy(f => f.Key, StringComparer.Ordinal)
                .Select(f => ReadValue(payload, f.Key, f.Value))]
            : null;

    private static (CourseNode? Node, string? Problem) ComposeModule(CourseNode node, ModuleValue[] values)
    {
        if (ModulePayload(node.Activity!) is not { } payload) return (node, null);
        var changed = false;
        foreach (var value in values)
        {
            // Only what the author changed is written, so looking at an activity never rewrites it.
            if (value.Same(ReadValue(payload, value.Name, value.Kind))) continue;
            if (value.Text.Length > ModuleValue.MostText
                || (value.Items ?? []).Any(item => item.Length > ModuleValue.MostText))
                return (null, $"“{value.Name}” is longer than {ModuleValue.MostText} characters.");
            switch (value.Kind)
            {
                case "texts":
                    if (value.Items is not { Length: <= ModuleValue.MostItems } items)
                        return (null, $"“{value.Name}” holds at most {ModuleValue.MostItems} items.");
                    payload[value.Name] = new JsonArray([.. items.Select(item => (JsonNode?)JsonValue.Create(item))]);
                    break;
                case "number":
                    if (!double.TryParse(value.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
                        || !double.IsFinite(number))
                        return (null, $"Enter a number for “{value.Name}”, with a point for decimals.");
                    payload[value.Name] = JsonValue.Create(number);
                    break;
                case "flag":
                    payload[value.Name] = JsonValue.Create(value.Flag);
                    break;
                default:
                    payload[value.Name] = JsonValue.Create(value.Text);
                    break;
            }
            changed = true;
        }
        return (changed ? node with { Activity = node.Activity! with
            { Payload = System.Text.Encoding.UTF8.GetBytes(payload.ToJsonString()) } } : node, null);
    }
}
