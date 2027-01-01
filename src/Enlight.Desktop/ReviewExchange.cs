using System.Text.Json;
using System.Text.Json.Serialization;

/// <param name="Title">What the part was called, so that a comment on a removed part still says where it was.</param>
internal sealed record ReviewComment(Guid Id, Guid Node, string Title, string Author, string Text, long Revision,
    DateTimeOffset At, bool Resolved = false);
internal sealed record Approval(Guid Id, string Author, long Revision, DateTimeOffset At);
internal sealed record ReviewFile(Guid Course, ReviewComment[] Comments, Approval[] Approvals);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(ReviewFile))]
internal partial class ReviewJson : JsonSerializerContext;

/// <summary>
/// Comments and approvals against a revision, exchanged as a file (Y04). They stand beside the course and are
/// never part of a package.
/// </summary>
internal sealed partial class Desk
{
    private string ReviewPath => Path.Combine(Folder, "review.json");

    public ReviewFile Reviews()
    {
        var empty = new ReviewFile(course.Header.Id, [], []);
        if (!File.Exists(ReviewPath)) return empty;
        try { return JsonSerializer.Deserialize(File.ReadAllBytes(ReviewPath), ReviewJson.Default.ReviewFile) ?? empty; }
        catch (Exception error) when (error is JsonException or IOException) { return empty; }
    }

    private void Keep(ReviewFile file) =>
        File.WriteAllBytes(ReviewPath, JsonSerializer.SerializeToUtf8Bytes(file, ReviewJson.Default.ReviewFile));

    public void Comment(Guid node, string author, string text)
    {
        var file = Reviews();
        Keep(file with
        {
            Comments = [.. file.Comments, new(Guid.NewGuid(), node, Find(node)?.Title ?? "", author.Trim(), text.Trim(),
                course.Header.Revision, DateTimeOffset.UtcNow)],
        });
    }

    public void Approve(string author)
    {
        var file = Reviews();
        Keep(file with
        {
            Approvals = [.. file.Approvals, new(Guid.NewGuid(), author.Trim(), course.Header.Revision, DateTimeOffset.UtcNow)],
        });
    }

    public void ResolveComment(Guid comment, bool resolved)
    {
        var file = Reviews();
        Keep(file with { Comments = [.. file.Comments.Select(c => c.Id == comment ? c with { Resolved = resolved } : c)] });
    }

    /// <summary>Puts a comment whose part was removed on another part.</summary>
    public void MoveComment(Guid comment, Guid node)
    {
        var file = Reviews();
        Keep(file with
        {
            Comments = [.. file.Comments.Select(c => c.Id == comment ? c with { Node = node, Title = Find(node)?.Title ?? c.Title } : c)],
        });
    }

    public void ExportReview(string path) =>
        File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(Reviews(), ReviewJson.Default.ReviewFile));

    /// <summary>Adds what the file has and this course does not. Reading a file twice adds nothing.</summary>
    public (int Added, string? Problem) ImportReview(string path)
    {
        ReviewFile? other;
        try { other = JsonSerializer.Deserialize(File.ReadAllBytes(path), ReviewJson.Default.ReviewFile); }
        catch (Exception error) when (error is JsonException or IOException) { return (0, $"Not a review file: {error.Message}"); }
        if (other is not { Comments: not null, Approvals: not null }) return (0, "Not a review file.");
        if (other.Course != course.Header.Id) return (0, "That review is of another course.");
        var file = Reviews();
        var comments = file.Comments.ToDictionary(c => c.Id);
        var added = 0;
        foreach (var comment in other.Comments)
            if (!comments.TryGetValue(comment.Id, out var held)) { comments[comment.Id] = comment; added++; }
            else if (comment.Resolved) comments[comment.Id] = held with { Resolved = true };
        var approvals = file.Approvals.Concat(other.Approvals).DistinctBy(a => a.Id).ToArray();
        added += approvals.Length - file.Approvals.Length;
        Keep(file with { Comments = [.. comments.Values.OrderBy(c => c.At)], Approvals = approvals });
        return (added, null);
    }

    /// <summary>Writes the translations of an XLIFF file as one change that one undo takes back.</summary>
    public (int Applied, string[] Problems) ImportTranslation(string xml)
    {
        if (!Ready(out var problem)) return (0, [problem]);
        var result = Enlight.Application.Xliff.Import(course, xml);
        if (result.Changed.Length == 0) return (0, result.Problems);
        var written = Apply(result.Changed[0].Id, [.. result.Changed.Select(n => new Enlight.Contracts.EditNode(n))]);
        return written.Problem is null ? (result.Applied, result.Problems) : (0, [written.Problem]);
    }
}
