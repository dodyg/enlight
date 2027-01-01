using System.IO.Compression;
using Enlight.Plugin.Abstractions;
using Enlight.Publishing;

namespace Enlight.Tests.QA04;

public sealed class InspectionTests
{
    private static string Zip(params (string Name, string Content)[] files)
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("enlight-qa04-").FullName, "package.zip");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, content) in files)
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open());
            writer.Write(content);
        }
        return path;
    }

    [Test]
    public async Task Missing_files_network_addresses_and_oversize_are_named()
    {
        var path = Zip(
            ("imsmanifest.xml", """<manifest><metadata><schemaversion>1.2</schemaversion></metadata><resources><resource href="start.html"><file href="start.html"/><file href="gone.js"/></resource></resources></manifest>"""),
            ("start.html", """<script src="https://example.com/x.js"></script><script type="module" src="app.js"></script>"""));
        var said = string.Join('\n', PackageInspection.Inspect(path, 10).Select(i => i.Message));
        await Assert.That(said).Contains("lists “gone.js”");
        await Assert.That(said).Contains("loads “app.js”");
        await Assert.That(said).Contains("from the network");
        await Assert.That(said).Contains("larger than");
        await Assert.That(said).Contains("No runtime calls");
    }

    [Test]
    public async Task A_file_that_is_no_ZIP_is_reported_not_thrown()
    {
        var path = Zip();
        File.WriteAllText(path, "not a zip");
        var items = PackageInspection.Inspect(path);
        await Assert.That(items.Single().Severity).IsEqualTo(FindingSeverity.Error);
    }
}
