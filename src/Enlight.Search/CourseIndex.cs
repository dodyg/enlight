using Enlight.Contracts;
using Rowles.LeanCorpus.Document;
using Rowles.LeanCorpus.Document.Fields;
using Rowles.LeanCorpus.Index.Indexer;
using Rowles.LeanCorpus.Search.Queries;
using Rowles.LeanCorpus.Search.Searcher;
using Rowles.LeanCorpus.Store;

namespace Enlight.Search;

// Disposable derivative. Index only fields that the editor has explicitly made searchable.
public sealed class CourseIndex : IDisposable
{
    private string? directory;
    public long Revision { get; private set; } = -1;

    public void Rebuild(CourseContent course, Func<CourseNode, IEnumerable<string>>? fields = null,
        Func<Asset, string>? assetText = null)
    {
        var next = Directory.CreateTempSubdirectory("enlight-index-").FullName;
        try
        {
            using var writer = new IndexWriter(new MMapDirectory(next), new IndexWriterConfig());
            void Add(Guid id, IEnumerable<string> values)
            {
                foreach (var word in values.SelectMany(Matching.Words).Select(w => w.Folded).Distinct())
                {
                    var document = new LeanDocument();
                    document.Add(new StringField("owner", id.ToString("N")));
                    document.Add(new StringField("word", word));
                    writer.AddDocument(document);
                }
            }
            Add(course.Header.Id, [course.Header.Title]);
            foreach (var node in course.Nodes) Add(node.Id, [node.Title, .. fields?.Invoke(node) ?? []]);
            foreach (var asset in course.Assets) Add(asset.Id, [asset.MediaType, assetText?.Invoke(asset) ?? ""]);
            writer.Commit();
        }
        catch { Directory.Delete(next, true); throw; }
        var old = directory;
        directory = next;
        Revision = course.Header.Revision;
        if (old != null) Directory.Delete(old, true);
    }

    public IReadOnlySet<Guid> Find(string query)
    {
        if (directory == null) throw new InvalidOperationException("Build the index first.");
        using var searcher = new IndexSearcher(new MMapDirectory(directory));
        HashSet<Guid>? found = null;
        foreach (var word in Matching.Words(query).Select(w => w.Folded).Distinct())
        {
            var hits = searcher.Search(new TermQuery("word", word), 100_000).ScoreDocs
                .Select(hit => Guid.ParseExact(searcher.GetStoredFields(hit.DocId)["owner"][0], "N")).ToHashSet();
            if (found == null) found = hits;
            else found.IntersectWith(hits);
        }
        return found ?? [];
    }

    public void Dispose()
    {
        if (directory != null) Directory.Delete(directory, true);
        directory = null;
    }
}
