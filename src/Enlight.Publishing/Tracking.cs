using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Enlight.Contracts;

namespace Enlight.Publishing;

/// <summary>What a learner's progress depends on in one part of a course. Wording is kept as digests only.</summary>
public sealed record TrackedPart(
    Guid Id, Guid? Page, string Kind, string Title, Guid[] Prerequisites, string? Module, int SchemaVersion,
    bool Required, string? Trigger, string[] Choices, int[] Correct, int Sections, string Content);

/// <summary>The tracking side of one release (S08).</summary>
public sealed record Tracking(
    TrackedPart[] Parts, Guid[] Questions, int? PassPercent, int? MaxSubmissions, ModulePin[] Modules)
{
    /// <summary>Each bank as how many it draws and from what. Absent without banks.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string[]? Draws { get; init; }

    public static Tracking Of(LearnerCourse course, ModulePin[] modules)
    {
        var nodes = course.Nodes.ToDictionary(n => n.Id);
        Guid? Page(LearnerNode node)
        {
            for (LearnerNode? at = node; at is not null; at = nodes.GetValueOrDefault(at.ParentId))
                if (at.Kind == "page") return at.Id;
            return null;
        }
        return new(
            [.. course.Nodes.Select(n =>
            {
                var data = n.Activity?.Data;
                JsonElement[] List(string name) => data is { ValueKind: JsonValueKind.Object } held
                    && held.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array
                    ? [.. list.EnumerateArray()] : [];
                return new TrackedPart(
                    n.Id, Page(n), n.Kind, n.Title, n.Prerequisites, n.Activity?.ModuleId,
                    n.Activity?.SchemaVersion ?? 0, n.Activity?.Required ?? false, n.Activity?.Trigger,
                    [.. List("choices").Select(c => Digest(c.GetRawText()))],
                    [.. List("correct").Select(c => c.GetInt32())], List("sections").Length,
                    Digest(n.Title + "\n" + data?.GetRawText() + "\n" + string.Join(',', n.AssetIds)));
            })],
            course.Assessment?.Questions ?? [], course.Assessment?.PassPercent, course.Assessment?.MaxSubmissions,
            modules)
        {
            Draws = course.Assessment?.Draws?.Select(d => $"{d.Count}:{string.Join(',', d.Questions.Order())}")
                .Order(StringComparer.Ordinal).ToArray(),
        };
    }

    private static string Digest(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
}

/// <param name="Tracking">True when a learner's progress, completion or score can be affected.</param>
public sealed record Change(bool Tracking, Guid? Node, string Message);

public static class Changes
{
    /// <summary>What differs from the release the author says is deployed.</summary>
    public static Change[] Between(Tracking deployed, Tracking next)
    {
        var changes = new List<Change>();
        void Risk(string message, Guid? node = null) => changes.Add(new(true, node, message));
        void Copy(string message, Guid? node = null) => changes.Add(new(false, node, message));

        var before = deployed.Parts.ToDictionary(p => p.Id);
        var after = next.Parts.ToDictionary(p => p.Id);
        foreach (var part in deployed.Parts.Where(p => !after.ContainsKey(p.Id)))
            if (part.Module is not null || part.Kind == "page")
                Risk($"“{part.Title}” was removed. Progress in it is lost, and a bookmark there no longer resolves.");
            else Copy($"The {part.Kind} “{part.Title}” was removed.");

        foreach (var part in next.Parts)
        {
            if (!before.TryGetValue(part.Id, out var was))
            {
                if (part.Required) Risk($"“{part.Title}” is new and has to be completed.", part.Id);
                else Copy($"“{part.Title}” is new.", part.Id);
                continue;
            }
            var found = changes.Count;
            if (part.Module != was.Module || part.SchemaVersion != was.SchemaVersion)
                Risk($"“{part.Title}” keeps its progress in another form. Saved answers in it are dropped.", part.Id);
            if (part.Required != was.Required || part.Required && part.Trigger != was.Trigger)
                Risk($"What completes “{part.Title}” changed.", part.Id);
            if (!part.Prerequisites.ToHashSet().SetEquals(was.Prerequisites))
                Risk($"What “{part.Title}” waits for changed.", part.Id);
            if (part.Page != was.Page) Risk($"“{part.Title}” moved to another lesson.", part.Id);
            if (part.Choices.Length != was.Choices.Length)
                Risk($"“{part.Title}” has a different number of choices. Saved answers no longer match.", part.Id);
            else if (!part.Choices.SequenceEqual(was.Choices)
                && part.Choices.Order().SequenceEqual(was.Choices.Order()))
                Risk($"The choices of “{part.Title}” were reordered. Saved answers point elsewhere.", part.Id);
            if (!part.Correct.SequenceEqual(was.Correct)) Risk($"The answer key of “{part.Title}” changed.", part.Id);
            if (part.Sections != was.Sections) Risk($"“{part.Title}” has a different number of sections.", part.Id);
            if (changes.Count == found && part.Content != was.Content)
                Copy($"The wording or files of “{part.Title}” changed.", part.Id);
        }

        if (!next.Questions.ToHashSet().SetEquals(deployed.Questions)) Risk("The graded questions changed.");
        if (next.PassPercent != deployed.PassPercent)
            Risk($"The pass mark changed from {Said(deployed.PassPercent)} to {Said(next.PassPercent)}.");
        if (next.MaxSubmissions != deployed.MaxSubmissions) Risk("The number of submissions allowed changed.");
        if (!(next.Draws ?? []).SequenceEqual(deployed.Draws ?? []))
            Risk("The question banks changed. An attempt under way may be asked other questions.");
        foreach (var pin in next.Modules.Except(deployed.Modules))
            Risk($"The module {pin.ModuleId} changed. Whether it reads earlier progress is unknown.");
        return [.. changes];

        static string Said(int? percent) => percent is { } value ? $"{value}%" : "none";
    }
}
