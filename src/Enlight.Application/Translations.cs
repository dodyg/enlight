using Enlight.Contracts;

namespace Enlight.Application;

public enum TranslationState { Missing, Outdated, Translated, Absent }

/// <summary>What a text of the original said when its translation was last looked at.</summary>
/// <param name="Same">The author says the text is the same in both languages, such as a name.</param>
/// <param name="Before">The outdated translation this one replaced, so that an undo makes it outdated again.</param>
/// <param name="BeforeSource">What the original said for that one.</param>
public sealed record TranslationBasis(string Source, bool Same = false, string? Before = null, string? BeforeSource = null);

/// <summary>A text of the original beside its translation.</summary>
/// <param name="Translation">Null where the translated course has no such text.</param>
/// <param name="Was">What the original said before, when the translation is out of date and it is known.</param>
/// <param name="Lost">Code and addresses of the original that the translation no longer has.</param>
public sealed record TranslationRow(Guid Lesson, Guid Node, string Field, string Label, string Original, string? Translation,
    TranslationState State, string? Was, string[] Lost)
{
    public string Key => Translations.Key(Node, Field);
}

/// <summary>
/// Compares a course with its translation (Y06). The translation is a copy, and a copy keeps the IDs of its
/// parts, so a text is found again in both however either was reordered.
/// </summary>
public static class Translations
{
    public static string Key(Guid node, string field) => $"{node:D}/{field}";

    /// <summary>Every text as it stands, to tell later what changed.</summary>
    public static Dictionary<string, TranslationBasis> Basis(CourseContent original, IReadOnlyList<LearnerModule>? modules = null) =>
        original.Nodes.SelectMany(n => Xliff.Segments(n, modules).Select(s => (Key: Key(n.Id, s.Field), s.Value)))
            .ToDictionary(s => s.Key, s => new TranslationBasis(s.Value));

    public static bool Related(CourseContent one, CourseContent other) =>
        one.Header.Id != other.Header.Id && one.Nodes.Select(n => n.Id).Intersect(other.Nodes.Select(n => n.Id)).Any();

    /// <summary>The texts in the order a learner meets them in the original.</summary>
    public static TranslationRow[] Rows(CourseContent original, CourseContent translation,
        IReadOnlyDictionary<string, TranslationBasis> basis, IReadOnlyList<LearnerModule>? modules = null)
    {
        var held = translation.Nodes.ToDictionary(n => n.Id);
        var children = original.Nodes.ToLookup(n => n.ParentId);
        var rows = new List<TranslationRow>();
        void Visit(CourseNode node, Guid lesson)
        {
            if (node.Kind == NodeKind.Page) lesson = node.Id;
            var there = held.TryGetValue(node.Id, out var twin)
                ? Xliff.Segments(twin, modules).ToDictionary(s => s.Field, s => s.Value) : [];
            foreach (var (field, label, value, markdown) in Xliff.Segments(node, modules))
            {
                var now = there.GetValueOrDefault(field);
                var known = basis.GetValueOrDefault(Key(node.Id, field));
                if (known?.Before is { } before && now == before)
                    known = known.BeforeSource is { } source ? new(source) : null;
                var state = now is null ? TranslationState.Absent
                    : known is not { Same: true } && (now == value || now == known?.Source) ? TranslationState.Missing
                    : known?.Source != value ? TranslationState.Outdated : TranslationState.Translated;
                string[] lost = now is null || state == TranslationState.Missing || !markdown ? []
                    : [.. EnlightMarkdown.Protected(value).Select(s => value[s.Start..s.End]).Distinct()
                        .Where(s => !now.Contains(s, StringComparison.Ordinal))];
                rows.Add(new(lesson, node.Id, field, field == "title" ? $"{(node.Kind == NodeKind.Page ? "Lesson" : node.Kind)} title" : label, value, now, state,
                    state == TranslationState.Outdated ? known?.Source : null, lost));
            }
            foreach (var child in children[node.Id]) Visit(child, lesson);
        }
        foreach (var top in children[original.Header.Id]) Visit(top, top.Id);
        return [.. rows];
    }

    /// <summary>The course's part with one text replaced, or why it may not be.</summary>
    public static (CourseNode? Changed, string? Problem) Write(CourseNode node, string field, string text,
        IReadOnlyList<LearnerModule>? modules = null) =>
        string.IsNullOrWhiteSpace(text) ? (null, "a translation cannot be empty.")
        : Xliff.Segments(node, modules).All(s => s.Field != field) ? (null, "this text is not in the translation.")
        : Xliff.Write(node, field, text);
}
