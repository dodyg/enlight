using System.Globalization;
using System.Text.Json;
using Enlight.Contracts;

namespace Enlight.Plugin.Abstractions;

// What publishers that deliver the player to an LMS share. Each still writes its own manifest.

/// <summary>
/// The saved attempt of src/Enlight.Player/src/delivery/codec.ts: how long it can get for a course, and what a
/// course may not hold for it to work.
/// </summary>
public static class SavedProgress
{
    // Mask positions the codec can hold.
    private const int MostPositions = 30;

    /// <summary>
    /// The longest text the codec can write for this course, in characters. It counts every activity done and
    /// answered with its longest answer. Keep in step with codec.ts.
    /// </summary>
    public static int Bound(LearnerCourse course) =>
        // Both IDs, the revision, the event number, the bookmark, the submissions and the best score.
        170 + course.Nodes.Where(n => n.Activity is not null).Sum(n => EntryBound(n.Activity!));

    /// <summary>Errors for what stops a course from being delivered by a target that keeps this many characters.</summary>
    public static List<Finding> Check(LearnerCourse course, int limit, string target)
    {
        var findings = new List<Finding>();
        void Error(string code, Guid? node, string message, string repair) =>
            findings.Add(new(FindingSeverity.Error, code, node, message, repair));

        foreach (var node in course.Nodes)
        {
            if (node.Activity is not { } activity) continue;
            if (!LearnerContract.IsBuiltIn(activity.ModuleId))
                Error("no-component", node.Id, $"“{node.Title}” is drawn by a module, which this package cannot carry.",
                    "Replace it with a built-in activity.");
            else if (Count(activity.Data, "choices") > MostPositions || Count(activity.Data, "sections") > MostPositions)
                Error("too-many", node.Id, $"“{node.Title}” has more than {MostPositions} choices or sections.",
                    "Split it.");
        }
        // Saved progress names a part by the first eight digits of its ID.
        foreach (var twice in course.Nodes.GroupBy(n => n.Id.ToString("N")[..8]).Where(g => g.Count() > 1))
            Error("short-id", twice.First().Id,
                $"“{twice.First().Title}” cannot be told from another part in saved progress.",
                "Delete it and add it again.");

        if (Bound(course) is var bound && bound > limit)
        {
            var largest = course.Nodes.Where(n => n.Activity is not null)
                .OrderByDescending(n => EntryBound(n.Activity!)).ThenBy(n => n.ReadingOrder).Take(3);
            Error("suspend-too-large", largest.FirstOrDefault()?.Id,
                $"Saved progress could need {bound} characters, and {target} holds {limit}. "
                + $"Largest: {string.Join(", ", largest.Select(n => $"“{n.Title}”"))}.",
                "Publish fewer activities as one course, or choose a target with more room.");
        }
        return findings;
    }

    // ["12345678",done,selected,submitted,open,seen], with trailing zeros left out.
    private static int EntryBound(LearnerActivity activity)
    {
        const int Done = 15; // ["12345678",1],
        static int Digits(int positions) =>
            ((1L << Math.Clamp(positions, 0, MostPositions)) - 1).ToString(CultureInfo.InvariantCulture).Length;
        if (Count(activity.Data, "choices") is > 0 and var choices) return Done + 1 + Digits(choices) + 2;
        if (Count(activity.Data, "sections") is > 0 and var sections) return Done + 4 + 2 * (1 + Digits(sections));
        var discloses = activity.ModuleId == LearnerContract.TextModule
            && activity.Data.TryGetProperty("summary", out var summary) && summary.GetString() is { Length: > 0 };
        return discloses ? Done + 6 : Done;
    }

    private static int Count(JsonElement data, string name) =>
        data.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array ? list.GetArrayLength() : 0;
}

public static class PlayerDelivery
{
    /// <summary>
    /// The snapshot files an LMS package needs: everything but the preview's pages, the frame for module
    /// components and the adapters of other targets.
    /// </summary>
    /// <param name="page">The launched page.</param>
    /// <param name="adapter">The folder of this target's adapter under dist.</param>
    public static List<SnapshotFile> Files(PublicationSnapshot snapshot, string page, string adapter) =>
        [.. snapshot.Files.Where(f => f.Path is not ("dist/frame.js" or "dist/component.js")
            && (f.Path == page || !f.Path.EndsWith(".html", StringComparison.Ordinal))
            && (!f.Path.StartsWith("dist/scorm", StringComparison.Ordinal)
                || f.Path.StartsWith($"dist/{adapter}/", StringComparison.Ordinal)))];
}
