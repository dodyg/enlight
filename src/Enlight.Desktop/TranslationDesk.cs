using System.Text.Json;
using System.Text.Json.Serialization;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Storage;

/// <summary>Which course this one translates, and what each text said when it was translated (Y06).</summary>
internal sealed record TranslationFile(Guid Course, Guid Original, string Folder, string From, string To,
    Dictionary<string, TranslationBasis> Basis);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(TranslationFile))]
internal partial class TranslationJson : JsonSerializerContext;

/// <summary>The link stands beside the course, as reviews do, and is never part of a package.</summary>
internal sealed partial class Desk
{
    private static string TranslationPath(string folder) => Path.Combine(folder, "translation.json");

    public TranslationFile? Translation()
    {
        try
        {
            return File.Exists(TranslationPath(Folder))
                && JsonSerializer.Deserialize(File.ReadAllBytes(TranslationPath(Folder)), TranslationJson.Default.TranslationFile)
                    is { Folder: not null, From: not null, To: not null, Basis: not null } file
                && file.Course == course.Header.Id ? file : null;
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException) { return null; }
    }

    // Written beside and moved over, so a failed write leaves the earlier link.
    private static void Keep(string folder, TranslationFile file)
    {
        var fresh = TranslationPath(folder) + ".new";
        File.WriteAllBytes(fresh, JsonSerializer.SerializeToUtf8Bytes(file, TranslationJson.Default.TranslationFile));
        File.Move(fresh, TranslationPath(folder), overwrite: true);
    }

    /// <summary>Saves a copy to translate, in the other language, and links it to this course.</summary>
    public void StartTranslation(string destination, string from, string to, LearnerModule[] modules)
    {
        if (!Flush()) throw new IOException("The last edit could not be saved.");
        SaveAs(destination);
        if (CourseLanguage.IsCode(to))
            using (var copy = Project.Open(destination)) copy.SetTheme(copy.Theme with { Language = to });
        Keep(destination, new(Project.ReadOnly(destination).Committed.Header.Id, course.Header.Id, Folder, from, to,
            Translations.Basis(course, modules)));
    }

    /// <summary>
    /// Says which course this one was copied from. Texts that already differ count as translated from what the
    /// original says now. The same original in another place keeps what is known. Null, or why not.
    /// </summary>
    public string? LinkTranslation(ReadOnlyCourse original, string from, string to, LearnerModule[] modules)
    {
        if (ReadOnly) return "Save a copy to edit.";
        if (!Translations.Related(original.Committed, course))
            return original.Committed.Header.Id == course.Header.Id ? "That is this course. Choose the one it was copied from."
                : "That course shares no parts with this one, so the two cannot be matched.";
        var known = Translation();
        Keep(Folder, known?.Original == original.Committed.Header.Id ? known with { Folder = original.Folder }
            : new(course.Header.Id, original.Committed.Header.Id, original.Folder, from, to,
                Translations.Basis(original.Committed, modules)));
        if (Theme.Language.Length == 0 && CourseLanguage.IsCode(to)) SetTheme(Theme with { Language = to });
        return null;
    }

    /// <summary>
    /// Writes translations as one change that one undo takes back. What cannot be written is named by its key and
    /// left alone.
    /// </summary>
    public Dictionary<string, string> Translate(IReadOnlyCollection<(TranslationRow Row, string Text)> texts,
        LearnerModule[] modules)
    {
        if (!Ready(out var problem)) return texts.ToDictionary(t => t.Row.Key, _ => problem);
        var problems = new Dictionary<string, string>();
        var changed = new Dictionary<Guid, CourseNode>();
        var done = new List<TranslationRow>();
        foreach (var (row, text) in texts)
        {
            if ((changed.GetValueOrDefault(row.Node) ?? Find(row.Node)) is not { } node)
            {
                problems[row.Key] = "this text is not in the translation.";
                continue;
            }
            var (made, why) = Translations.Write(node, row.Field, text, modules);
            if (made is null) problems[row.Key] = why!;
            else { changed[row.Node] = made; done.Add(row); }
        }
        if (changed.Count == 0) return problems;
        if (Apply(changed.Keys.First(), [.. changed.Values.Select(n => new EditNode(n))]).Problem is { } refused)
            foreach (var row in done) problems[row.Key] = refused;
        else if (Translation() is { } file)
        {
            foreach (var row in done)
                file.Basis[row.Key] = row.State == TranslationState.Outdated ? new(row.Original, false, row.Translation, row.Was)
                    : (file.Basis.GetValueOrDefault(row.Key) ?? new(row.Original)) with { Source = row.Original, Same = false };
            Keep(Folder, file);
        }
        return problems;
    }

    /// <summary>The translations stand as they are for what the original says now.</summary>
    public void Reviewed(IEnumerable<TranslationRow> rows, bool same)
    {
        if (Translation() is not { } file) return;
        foreach (var row in rows) file.Basis[row.Key] = new(row.Original, same);
        Keep(Folder, file);
    }
}
