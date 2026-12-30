using Enlight.Plugin.Abstractions;

namespace Enlight.Publishers.Html5;

/// <summary>
/// A static site with no LMS (X02): the player in the launched page and its media beside it. Nothing is
/// reported anywhere, so completion and scores are the learner's own.
/// </summary>
public static class Html5Publisher
{
    public const string Id = "org.enlight.publisher.html5", Launch = "index.html";

    public static PublisherContribution Create() =>
        new(Id, "HTML5", 1, new(Completion: false, Success: false, Score: false, Resume: true, QuestionReports: false),
            new(), (_, _) => [],
            (job, cancellation) =>
            {
                cancellation.ThrowIfCancellationRequested();
                // The page is named as a web server expects the first one to be.
                List<SnapshotFile> files = [.. PlayerDelivery.Files(job.Snapshot, "html5.html", "html5")
                    .Select(f => f.Path == "html5.html" ? Named(f, Launch) : f)];
                return Task.FromResult(new Package(files, Launch));
            });

    private static SnapshotFile Named(SnapshotFile file, string path)
    {
        using var from = file.Open();
        using var to = new MemoryStream();
        from.CopyTo(to);
        return new(path, to.ToArray());
    }
}
