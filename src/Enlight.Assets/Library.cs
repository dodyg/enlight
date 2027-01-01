using System.Text;
using Enlight.Contracts;
using Enlight.Storage;

namespace Enlight.Assets;

public static class Library
{
    public static CourseNode[] Uses(CourseContent course, Guid asset) =>
        course.Nodes.Where(n => n.AssetIds.Contains(asset)).ToArray();

    public static Rejection Remove(Project project, Guid asset)
    {
        var course = project.Session.Snapshot();
        if (Uses(course, asset).Length != 0) return Rejection.InvalidEdit;
        return project.Session.Execute(new(course.Header.Id, course.Header.Revision, [new RemoveAsset(asset)]));
    }

    /// <summary>The type of a file the library takes, judged by its contents.</summary>
    /// <exception cref="InvalidDataException">The library does not take it.</exception>
    public static string TypeOf(string path)
    {
        using var input = File.OpenRead(path);
        if (input.Length == 0) throw new InvalidDataException("Empty asset.");
        Span<byte> head = stackalloc byte[12];
        head = head[..input.ReadAtLeast(head, 12, throwOnEndOfStream: false)];
        string? format = null;
        if (head.StartsWith((ReadOnlySpan<byte>)[137,80,78,71,13,10,26,10])) format = "png";
        if (head.StartsWith((ReadOnlySpan<byte>)[255,216,255])) format = "jpeg";
        if (head.Length == 12 && head.StartsWith("RIFF"u8) && head[8..].StartsWith("WEBP"u8)) format = "webp";
        string media;
        if (format != null)
        {
            if (input.Length > 20 << 20) throw new InvalidDataException("Image exceeds 20 MiB.");
            var bytes = new byte[input.Length];
            input.Position = 0;
            input.ReadExactly(bytes);
            if (Raster.InspectRaster(bytes, format).Problem is { } problem) throw new InvalidDataException(problem);
            media = "image/" + format;
        }
        else if (head.Length == 12 && head[4..].StartsWith("ftyp"u8)) media = "video/mp4";
        else if (head.Length == 12 && head.StartsWith("RIFF"u8) && head[8..].StartsWith("WAVE"u8)) media = "audio/wav";
        else if (head.StartsWith("ID3"u8) || head.Length >= 2 && head[0] == 255 && (head[1] & 0xe6) == 0xe2)
            media = "audio/mpeg";
        else
        {
            var extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension != ".txt" && ResourceFiles.MediaType(extension) is { } document)
            {
                if (input.Length > 50 << 20) throw new InvalidDataException("Document exceeds 50 MiB.");
                if (extension == ".pdf")
                {
                    if (!head.StartsWith("%PDF-"u8)) throw new InvalidDataException("Invalid PDF.");
                }
                else
                {
                    input.Position = 0;
                    using var archive = new System.IO.Compression.ZipArchive(input);
                    var part = extension switch
                    {
                        ".docx" => "word/document.xml", ".xlsx" => "xl/workbook.xml", _ => "ppt/presentation.xml"
                    };
                    if (archive.GetEntry("[Content_Types].xml") == null || archive.GetEntry(part) == null ||
                        archive.Entries.Any(e => e.Name.Equals("vbaProject.bin", StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidDataException("Choose a matching Office document without macros.");
                }
                return document;
            }
            if (extension is not (".vtt" or ".txt") || input.Length > 4 << 20)
                throw new InvalidDataException("Unsupported asset.");
            input.Position = 0;
            using var reader = new StreamReader(input, new UTF8Encoding(false, true), false, leaveOpen: true);
            var text = reader.ReadToEnd().TrimStart('\uFEFF');
            if (text.Contains('\0') || (extension == ".vtt" && !text.StartsWith("WEBVTT", StringComparison.Ordinal)))
                throw new InvalidDataException("Invalid transcript or caption file.");
            media = extension == ".vtt" ? "text/vtt" : "text/plain";
        }
        return media;
    }

    public static Asset Import(Project project, string path, Guid? replace = null)
    {
        var media = TypeOf(path);
        using var input = File.OpenRead(path);
        if (replace is Guid target)
        {
            var old = project.Session.Snapshot().Assets.SingleOrDefault(asset => asset.Id == target)
                ?? throw new ArgumentException("Unknown asset.", nameof(replace));
            if (old.MediaType.Split('/')[0] != media.Split('/')[0] ||
                (media.StartsWith("text/", StringComparison.Ordinal) && old.MediaType != media))
                throw new InvalidDataException("Replacement must retain the media category.");
        }
        return project.ImportOriginal(input, media, replace);
    }
}
