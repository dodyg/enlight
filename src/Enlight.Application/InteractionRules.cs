using Enlight.Contracts;
using System.Globalization;
using static Enlight.Contracts.LearnerContract;

namespace Enlight.Application;

internal static class InteractionRules
{
    public static string? Problem(Activity activity, CourseContent course, CourseNode node)
    {
        var module = activity.ModuleId;
        AccordionSection[]? items;
        try { items = System.Text.Json.JsonSerializer.Deserialize(activity.Payload, LessonData.Default.AccordionData)?.Sections; }
        catch (System.Text.Json.JsonException) { return "has unreadable interaction data."; }
        if (items is not { Length: >= 1 and <= 30 } || items.Any(i => i == null ||
            string.IsNullOrWhiteSpace(i.Title) || i.Body == null)) return "needs 1 to 30 labeled items.";
        foreach (var item in items)
        {
            var read = EnlightMarkdown.Parse(item.Body);
            if (read.Diagnostics.FirstOrDefault(d => d.Blocks) is { } problem)
                return $"has a problem in {item.Title}, line {problem.Line}. {problem.Message}";
            if (EnlightMarkdown.OfType(read.Nodes, "image").Any() || EnlightMarkdown.OfType(read.Nodes, "componentRef").Any()
                || EnlightMarkdown.CourseLinks(read.Nodes).Any())
                return "uses embedded course references. Put those in a text component instead.";
        }
        Asset? Owned(Guid? id) => id is { } key && node.AssetIds.Contains(key)
            ? course.Assets.FirstOrDefault(a => a.Id == key) : null;
        if (module is ComparisonModule or SequenceModule)
        {
            if (module == ComparisonModule && items.Length != 2) return "needs exactly two images.";
            if (items.Length < 2 || items.Any(i => Owned(i.Picture)?.MediaType.StartsWith("image/", StringComparison.Ordinal) != true))
                return "needs at least two steps and a picture for every step.";
            if (items.Any(i => string.IsNullOrWhiteSpace(i.Alt))) return "needs a description for every image.";
        }
        if (module == ResourcesModule && items.Any(i => Owned(i.Attachment) is not { } file ||
            ResourceFiles.Extension(file.MediaType) == null)) return "needs a supported document for every download.";
        if (module == RevealModule && items.Any(i => string.IsNullOrWhiteSpace(i.Body))) return "needs an answer on every card.";
        if (module == ZonesModule && (items.Any(i => string.IsNullOrWhiteSpace(i.Zone))
            || items.Select(i => i.Zone!.Trim()).Distinct().Count() < 2)) return "needs at least two zones and a destination for every item.";
        if (module == ChartModule && items.Any(i => !double.TryParse(i.Value, NumberStyles.Float, CultureInfo.InvariantCulture,
            out var number) || !double.IsFinite(number))) return "needs a finite number for each bar. Use a decimal point.";
        if (module == DiagramModule)
        {
            var names = items.Select(i => i.Title.Trim()).ToHashSet(StringComparer.Ordinal);
            if (names.Count != items.Length) return "needs unique node labels.";
            var links = items.SelectMany(i => (i.Connections ?? "").Split('\n', StringSplitOptions.TrimEntries |
                StringSplitOptions.RemoveEmptyEntries).Select(label => (i.Title, label))).ToArray();
            if (links.Length == 0 || links.Any(l => !names.Contains(l.label) || l.label == l.Title.Trim()))
                return "needs connections to other nodes. Match the labels exactly.";
        }
        return null;
    }
}
