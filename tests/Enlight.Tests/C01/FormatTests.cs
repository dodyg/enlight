using System.Text;
using System.Text.Json;
using Enlight.Contracts;

namespace Enlight.Tests.C01;

public class FormatTests
{
    [Test]
    public async Task Missing_plugin_data_survives_round_trip()
    {
        var bytes = Encoding.UTF8.GetBytes("{ \"未来\" : [1.00, true] }\r\n");
        var module = "org.example.future";
        var header = new Course(Guid.NewGuid(), 7, "Induction");
        var activity = new Activity(module, 12, true, "acknowledge", bytes);
        var page = Guid.NewGuid();
        var article = Guid.NewGuid();
        var block = Guid.NewGuid();
        var component = Guid.NewGuid();
        var course = new CourseContent(header, [
            new(page, header.Id, NodeKind.Page, "Welcome", 0, [], [], [], null),
            new(article, page, NodeKind.Article, "", 0, [], [], [], null),
            new(block, article, NodeKind.Block, "", 0, [], [], [], null),
            new(component, block, NodeKind.Component, "Activity", 0, [], [], [], activity)
        ], [], null);
        var type = ProjectJson.Default.CourseContent;
        var content = JsonSerializer.SerializeToUtf8Bytes(course, type);
        var reopened = JsonSerializer.Deserialize(content, type)!;
        await Assert.That(reopened.Nodes[3].Activity!.Payload.SequenceEqual(bytes)).IsTrue();
        var extensions = ProjectJson.Default.ExtensionValueArray;
        ExtensionValue[] data = [new(module, component, "extra", 12, bytes)];
        var saved = JsonSerializer.SerializeToUtf8Bytes(data, extensions);
        await Assert.That(JsonSerializer.Deserialize(saved, extensions)![0].Data.SequenceEqual(bytes)).IsTrue();
        var presets = ProjectJson.Default.PublishPresetArray;
        PublishPreset[] options = [new(module, Guid.NewGuid(), 3, bytes)];
        var profile = JsonSerializer.SerializeToUtf8Bytes(options, presets);
        await Assert.That(JsonSerializer.Deserialize(profile, presets)![0].Options.SequenceEqual(bytes)).IsTrue();
        await Assert.That(JsonSerializer.SerializeToUtf8Bytes(reopened, type).SequenceEqual(content)).IsTrue();
    }

    [Test]
    public async Task Unsupported_required_feature_prevents_write()
    {
        var id = Guid.NewGuid();
        var manifest = new ProjectManifest("enlight", 1, 1, id, []);
        manifest.RequireWritable(id);
        var future = manifest with { RequiredFeatures = ["future-layout"] };
        await Assert.That(() => future.RequireWritable(id)).Throws<InvalidDataException>();
        await Assert.That(() => manifest.RequireWritable(Guid.NewGuid())).Throws<InvalidDataException>();
    }
}
