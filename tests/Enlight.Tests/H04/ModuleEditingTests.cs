using System.Text;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Storage;
using Microsoft.Extensions.Time.Testing;

namespace Enlight.Tests.H04;

// Putting an installed activity into a course and editing it, as the palette and inspector do.
public sealed class ModuleEditingTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("enlight-h04-edit-").FullName;
    private readonly FakeTimeProvider clock = new();
    public void Dispose() => Directory.Delete(root, true);

    private sealed class Immediate : IUiDispatcher
    {
        public void Post(Action action) => action();
    }

    private static string Payload(CourseNode node) => Encoding.UTF8.GetString(node.Activity!.Payload);

    [Test]
    public async Task An_installed_activity_is_inserted_edited_and_keeps_what_it_does_not_declare()
    {
        var sample = global::Enlight.Tests.Checklist.Install(root);
        var module = sample.Modules().Single();
        using var desk = Desk.Open(sample.Folder, new Reactive.Timers(clock, new Immediate()));
        var authored = desk.Find(sample.Node)!;

        // Looking at an activity writes nothing: the payload stays byte for byte.
        var fields = Desk.FieldsOf(authored, module);
        await Assert.That(fields.Values!.Single().Items!).IsEquivalentTo(new[] { "Wear a helmet", "Check the forklift" });
        await Assert.That(Desk.Compose(authored, fields).Node!.Activity!.Payload)
            .IsSameReferenceAs(authored.Activity!.Payload);

        // An edit changes the declared property and leaves the module's own.
        var edited = Desk.Compose(authored, fields with
        {
            Values = [fields.Values!.Single() with { Items = ["Wear a helmet", "Sound the horn"] }],
        }).Node!;
        await Assert.That(Payload(edited)).Contains("Sound the horn").And.Contains(global::Enlight.Tests.Checklist.Private)
            .And.DoesNotContain("forklift");
        desk.Type(edited);
        await Assert.That(desk.Flush()).IsTrue();

        var made = desk.InsertModule(module, sample.Node);
        await Assert.That(made.Problem).IsNull();
        var added = desk.Find(made.Node!.Value)!;
        await Assert.That((added.Title, added.Activity!.ModuleId, added.Activity.Trigger, added.Activity.Required))
            .IsEqualTo(("Checklist", module.ModuleId, "completed", true));
        await Assert.That(LearnerProjection.Problem(added, [module])).IsNull();
        await Assert.That(CourseRules.Check(desk.Course)).IsEmpty();
        await Assert.That(desk.Undo().Problem).IsNull();
        await Assert.That(desk.Find(made.Node.Value)).IsNull();

        // Without the module there is nothing to edit, and nothing is changed.
        var closed = Desk.FieldsOf(edited);
        await Assert.That(closed.Values).IsNull();
        await Assert.That(Desk.Compose(edited, closed with { Title = edited.Title }).Node!.Activity).IsEqualTo(edited.Activity);
    }

    [Test]
    public async Task Each_declared_type_is_written_as_itself_and_a_wrong_number_is_refused()
    {
        var module = new LearnerModule("org.example.gauge", "Gauge", "1.0.0", "Sample", "MIT", 1, ["view"], 0,
            new Dictionary<string, string> { ["label"] = "text", ["limit"] = "number", ["strict"] = "flag" }, []);
        var node = new CourseNode(Guid.NewGuid(), Guid.NewGuid(), NodeKind.Component, "Gauge", 0, [], [], [],
            new(module.ModuleId, 1, false, "view", """{"label":"Load","limit":5,"strict":false}"""u8.ToArray()));
        var fields = Desk.FieldsOf(node, module);
        Fields With(string name, Func<ModuleValue, ModuleValue> change) =>
            fields with { Values = [.. fields.Values!.Select(v => v.Name == name ? change(v) : v)] };

        await Assert.That(Payload(Desk.Compose(node, With("limit", v => v with { Text = "7.5" })).Node!))
            .IsEqualTo("""{"label":"Load","limit":7.5,"strict":false}""");
        await Assert.That(Payload(Desk.Compose(node, With("strict", v => v with { Flag = true })).Node!))
            .Contains("\"strict\":true");
        foreach (var wrong in new[] { "", "many", "1,5", "NaN", "1e999" })
        {
            var (composed, problem) = Desk.Compose(node, With("limit", v => v with { Text = wrong }));
            await Assert.That(composed).IsNull();
            await Assert.That(problem!).Contains("limit");
        }
        await Assert.That(Desk.Compose(node, With("label", v => v with { Text = new('x', 10_001) })).Node).IsNull();
    }
}
