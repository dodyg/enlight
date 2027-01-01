using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Enlight.Application;
using Enlight.Contracts;

namespace Enlight.Tests.L01;

// The same files are read by src/Enlight.Player/test/contract.mjs.
public class PlayerContractTests
{
    private static JsonNode Fixture(string name) => JsonNode.Parse(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "fixtures", "player", $"{name}.json")))!;

    private static JsonNode RoundTrip<T>(JsonNode source, JsonTypeInfo<T> type) where T : class =>
        JsonNode.Parse(JsonSerializer.SerializeToUtf8Bytes(
            LearnerJson.Read(Encoding.UTF8.GetBytes(source.ToJsonString()), type), type))!;

    private static JsonNode RoundTrip(string document, JsonNode source) => document switch
    {
        "course" => RoundTrip(source, LearnerJson.Default.LearnerCourse),
        "event" => RoundTrip(source, LearnerJson.Default.LearnerEvent),
        "state" => RoundTrip(source, LearnerJson.Default.SessionState),
        "message" => RoundTrip(source, LearnerJson.Default.PlayerMessage),
        _ => throw new ArgumentOutOfRangeException(nameof(document), document, null),
    };

    [Test]
    public async Task Shared_fixtures_round_trip()
    {
        (string Document, JsonNode Json)[] all =
        [
            ("course", Fixture("course")),
            .. Fixture("events").AsArray().Select(e => ("event", e!)),
            .. Fixture("state").AsArray().Select(s => ("state", s!)),
            .. Fixture("messages").AsArray().Select(m => ("message", m!)),
        ];
        foreach (var (document, json) in all)
            await Assert.That(JsonNode.DeepEquals(RoundTrip(document, json), json)).IsTrue()
                .Because($"{document}: {json.ToJsonString()}");
    }

    [Test]
    public async Task Invalid_fixtures_are_rejected()
    {
        foreach (var item in Fixture("invalid").AsArray())
            await Assert.That(() => RoundTrip((string)item!["document"]!, item["json"]!))
                .Throws<InvalidDataException>().Because((string)item!["why"]!);
    }

    // TypeScript refuses what it cannot hold exactly, so C# refuses it too.
    [Test]
    public async Task Integers_beyond_the_exact_range_are_rejected()
    {
        const long most = 9007199254740991;
        var (course, state, @event, message) = (Fixture("course"), Fixture("state").AsArray()[0]!,
            Fixture("events").AsArray()[0]!, Fixture("messages").AsArray()[0]!);
        foreach (var (document, source, name) in new[]
        {
            ("course", course, "revision"), ("state", state, "revision"), ("state", state, "sequence"),
            ("event", @event, "revision"), ("event", @event, "sequence"),
        })
        {
            var changed = source.DeepClone();
            changed[name] = most;
            await Assert.That(() => RoundTrip(document, changed)).ThrowsNothing();
            changed[name] = most + 1;
            await Assert.That(() => RoundTrip(document, changed)).Throws<InvalidDataException>();
        }
        var suspend = JsonNode.Parse($$"""{"type":"suspend","schemaVersion":1,"courseId":"{{message["courseId"]}}","revision":{{most + 1}}}""")!;
        await Assert.That(() => RoundTrip("message", suspend)).Throws<InvalidDataException>();
    }

    [Test]
    public async Task Projection_drops_private_data_and_matches_fixture()
    {
        var expected = Fixture("course");
        var learner = LearnerJson.Read(Encoding.UTF8.GetBytes(expected.ToJsonString()), LearnerJson.Default.LearnerCourse);
        var digest = new string('a', 64);
        // Author payloads carry what a projection must not pass on.
        var nodes = learner.Nodes.Select(n =>
        {
            Activity? activity = null;
            if (n.Activity is { } a)
            {
                var payload = JsonNode.Parse(a.Data.GetRawText())!.AsObject();
                foreach (var name in new[] { "sourceHistory", "reviewThreads", "localPath", "credential", "preset" })
                    payload[name] = "PRIVATE";
                activity = new(a.ModuleId, a.SchemaVersion, a.Required, a.Trigger,
                    Encoding.UTF8.GetBytes(payload.ToJsonString()));
            }
            return new CourseNode(n.Id, n.ParentId, Enum.Parse<NodeKind>(n.Kind, true), n.Title, n.ReadingOrder,
                n.Prerequisites, n.Links, n.AssetIds, activity);
        }).ToArray();
        var kept = learner.Assets.Single();
        var source = new CourseContent(new(learner.CourseId, learner.Revision, learner.Title), nodes,
            [new(kept.Id, $"assets/originals/{digest}.png", digest, kept.MediaType),
             new(Guid.NewGuid(), "assets/originals/PRIVATE.txt", "PRIVATE", "text/plain")],
            new(learner.Assessment!.Questions, learner.Assessment.PassPercent, learner.Assessment.MaxSubmissions));

        var json = JsonSerializer.Serialize(LearnerProjection.Create(source), LearnerJson.Default.LearnerCourse);
        await Assert.That(json).DoesNotContain("PRIVATE");
        await Assert.That(json).DoesNotContain("originals");
        await Assert.That(JsonNode.DeepEquals(JsonNode.Parse(json), expected)).IsTrue();

        var unknown = nodes.Select(n => n.Activity is { } a
            ? n with { Activity = a with { ModuleId = "org.example.unknown" } } : n).ToArray();
        await Assert.That(() => LearnerProjection.Create(source with { Nodes = unknown })).Throws<InvalidDataException>();
    }
}
