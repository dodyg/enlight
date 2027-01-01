using System.Globalization;
using System.Text;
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
    /// <param name="modules">The most each other module saves for an activity, see <see cref="PlayerDelivery.ModuleStates"/>.</param>
    public static int Bound(LearnerCourse course, IReadOnlyDictionary<string, int>? modules = null) =>
        // Both IDs, the revision, the event number, the bookmark, the submissions and the best score.
        170 + course.Nodes.Where(n => n.Activity is not null).Sum(n => EntryBound(n.Activity!, modules))
        - Undrawn(course, modules);

    // An attempt writes entries only for what it drew, so the smallest ones left of each bank never appear.
    // Each draw adds eight characters for its name.
    private static int Undrawn(LearnerCourse course, IReadOnlyDictionary<string, int>? modules)
    {
        if (course.Assessment?.Draws is not { } draws) return 0;
        var nodes = course.Nodes.Where(n => n.Activity is not null).ToDictionary(n => n.Id);
        var left = 0;
        foreach (var draw in draws)
            left += draw.Questions.Select(q => EntryBound(nodes[q].Activity!, modules)).Order()
                .Take(Math.Max(0, draw.Questions.Length - draw.Count)).Sum()
                - 8 * Math.Min(draw.Count, draw.Questions.Length);
        return left - 3;
    }

    /// <summary>Errors for what stops a course from being delivered by a target that keeps this many characters.</summary>
    public static List<Finding> Check(PublicationSnapshot snapshot, int limit, string target)
    {
        var (course, modules) = (snapshot.Course(), PlayerDelivery.ModuleStates(snapshot));
        var findings = new List<Finding>();
        void Error(string code, Guid? node, string message, string repair) =>
            findings.Add(new(FindingSeverity.Error, code, node, message, repair));

        foreach (var node in course.Nodes)
        {
            if (node.Activity is not { } activity) continue;
            if (!LearnerContract.IsBuiltIn(activity.ModuleId) && !modules.ContainsKey(activity.ModuleId))
                Error("no-component", node.Id, $"“{node.Title}” is drawn by a module, which this package does not carry.",
                    "Turn the module on and trust it, or replace the activity with a built-in one.");
            else if (Count(activity.Data, "choices") > MostPositions || Count(activity.Data, "sections") > MostPositions)
                Error("too-many", node.Id, $"“{node.Title}” has more than {MostPositions} choices or sections.",
                    "Split it.");
        }
        // Saved progress names a part by the first eight digits of its ID.
        foreach (var twice in course.Nodes.GroupBy(n => n.Id.ToString("N")[..8]).Where(g => g.Count() > 1))
            Error("short-id", twice.First().Id,
                $"“{twice.First().Title}” cannot be told from another part in saved progress.",
                "Delete it and add it again.");

        if (Bound(course, modules) is var bound && bound > limit)
        {
            var largest = course.Nodes.Where(n => n.Activity is not null)
                .OrderByDescending(n => EntryBound(n.Activity!, modules)).ThenBy(n => n.ReadingOrder).Take(3);
            Error("suspend-too-large", largest.FirstOrDefault()?.Id,
                $"Saved progress could need {bound} characters, and {target} holds {limit}. "
                + $"Largest: {string.Join(", ", largest.Select(n => $"“{n.Title}”"))}.",
                "Publish fewer activities as one course, or choose a target with more room.");
        }
        return findings;
    }

    // ["12345678",done,selected,submitted,open,seen,component], with trailing zeros left out.
    private static int EntryBound(LearnerActivity activity, IReadOnlyDictionary<string, int>? modules)
    {
        const int Done = 15; // ["12345678",1],
        // The four zeros before another module's state, and its comma.
        if (modules?.TryGetValue(activity.ModuleId, out var state) == true) return Done + 9 + state;
        static int Digits(int positions) =>
            ((1L << Math.Clamp(positions, 0, MostPositions)) - 1).ToString(CultureInfo.InvariantCulture).Length;
        // Where the video was left and the stops passed, at most {"at":86400,"done":[0, … 29]}.
        if (activity.ModuleId == LearnerContract.InteractiveVideoModule) return Done + 9 + 100;
        // The step a scenario is at.
        if (activity.ModuleId == LearnerContract.ScenarioModule) return Done + 24;
        // Position (0–100), visited items and up to 30 placement indices, with JSON framing.
        if (LearnerContract.IsInteraction(activity.ModuleId)) return Done + 60 + Count(activity.Data, "sections") * 6;
        // The card shown, and which were turned and which known: two lists of positions.
        if (activity.ModuleId == LearnerContract.FlashcardsModule)
            return Done + 40 + 2 * (1 + Digits(Count(activity.Data, "sections")));
        // Typed answers are kept as text: 60 characters, or ten gaps of 30, each at most two units.
        if (activity.ModuleId is LearnerContract.ShortAnswerModule or LearnerContract.NumericModule) return Done + 126;
        if (activity.ModuleId == LearnerContract.BlanksModule)
            return Done + 6 + Math.Min(Count(activity.Data, "accepted"), 10) * 62;
        // One small number for each thing placed, ordered or rated.
        if (LearnerContract.IsExercise(activity.ModuleId) || activity.ModuleId == LearnerContract.SurveyModule)
            return Done + 8 + Count(activity.Data, "choices") * 3;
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
    /// <summary>Which modules have code beside the player, and the state each may save. See components.ts.</summary>
    public const string ModuleIndex = "modules/index.json";

    /// <summary>The files that stand beside the player for these modules, with a notice of whose they are.</summary>
    public static List<(string Path, byte[] Content)> ModuleFiles(IEnumerable<LearnerModule> modules)
    {
        var sorted = modules.OrderBy(m => m.ModuleId, StringComparer.Ordinal).ToArray();
        if (sorted.Length == 0) return [];
        using var index = new MemoryStream();
        using (var writer = new Utf8JsonWriter(index))
        {
            writer.WriteStartArray();
            foreach (var module in sorted)
            {
                writer.WriteStartObject();
                writer.WriteString("id", module.ModuleId);
                writer.WriteNumber("maxState", module.MaxStateCharacters);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
        }
        var notices = string.Concat(sorted.Select(m =>
            $"{m.Name} {m.Version} ({m.ModuleId}) by {m.Publisher}. License: {m.License}.\n"));
        return
        [
            .. sorted.Select(m => ($"modules/{m.ModuleId}.js", m.Code)),
            (ModuleIndex, index.ToArray()),
            ("modules/NOTICES.txt", Encoding.UTF8.GetBytes(notices)),
        ];
    }

    /// <summary>The most each module of the snapshot saves for one activity, by module ID.</summary>
    public static Dictionary<string, int> ModuleStates(PublicationSnapshot snapshot)
    {
        if (snapshot.Files.FirstOrDefault(f => f.Path == ModuleIndex) is not { } file) return [];
        using var stream = file.Open();
        using var index = JsonDocument.Parse(stream);
        return index.RootElement.EnumerateArray().ToDictionary(
            m => m.GetProperty("id").GetString()!, m => m.GetProperty("maxState").GetInt32(), StringComparer.Ordinal);
    }

    /// <summary>
    /// The snapshot files an LMS package needs: everything but the preview's pages and the adapters of other
    /// targets. The frame for module components goes only with a course that has some.
    /// </summary>
    /// <param name="page">The launched page.</param>
    /// <param name="adapter">The folder of this target's adapter under dist.</param>
    public static List<SnapshotFile> Files(PublicationSnapshot snapshot, string page, string adapter)
    {
        var components = snapshot.Files.Any(f => f.Path == ModuleIndex);
        return [.. snapshot.Files.Where(f => f.Path != "dist/frame.js"
            && (components || f.Path != "dist/component.js")
            && (f.Path == page || components && f.Path == "component.html"
                || !f.Path.EndsWith(".html", StringComparison.Ordinal))
            && (!f.Path.StartsWith("dist/scorm", StringComparison.Ordinal)
                && !f.Path.StartsWith("dist/html5/", StringComparison.Ordinal)
                && !f.Path.StartsWith("dist/xapi/", StringComparison.Ordinal)
                && !f.Path.StartsWith("dist/cmi5/", StringComparison.Ordinal)
                || f.Path.StartsWith($"dist/{adapter}/", StringComparison.Ordinal)
                || adapter == "scorm2004-3" && f.Path == "dist/scorm2004/edition.js"))];
    }
}
