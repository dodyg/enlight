using System.Security.Cryptography;
using System.Text.Json;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Storage;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Playwright;

namespace Enlight.Tests;

// Each run creates a new course. Reopen this same course for both editions and every attempt.
internal sealed class Warehouse : IDisposable
{
    private sealed class Immediate : IUiDispatcher
    {
        public void Post(Action action) => action();
    }

    public string Root { get; } = Directory.CreateTempSubdirectory("enlight-induction-").FullName;
    public ModuleDesk Modules { get; }
    private string Folder => Path.Combine(Root, "warehouse.enlight");
    public Desk Open() => Desk.Open(Folder, new Reactive.Timers(new FakeTimeProvider(), new Immediate()));
    public static string Media(string name) => Path.Combine(AppContext.BaseDirectory, "fixtures", "warehouse", name);

    public Warehouse() => Modules = new(Root, releaseBuild: true);

    private static readonly (string Question, string Right, string Wrong)[] Quiz =
    [
        ("Where should you walk?", "Marked route", "Loading lane"),
        ("Where do you stop?", "Before the line", "Beyond the line"),
        ("What if the route is blocked?", "Report it", "Climb over"),
        ("Which vest is designated?", "High visibility", "Plain grey"),
        ("What protects your feet?", "Safety boots", "Sandals"),
    ];

    public static string Hash(Desk desk) => Convert.ToHexString(SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(desk.Course, ProjectJson.Default.CourseContent)));

    private static Guid Done(Edited result) => result.Node ?? throw new InvalidOperationException(result.Problem);

    private static void Change(Desk desk, Guid node, Fields fields)
    {
        var (changed, problem) = Desk.Compose(desk.Find(node)!, fields);
        desk.Type(changed ?? throw new InvalidOperationException(problem));
        if (!desk.Flush()) throw new IOException("Could not commit the fixture edit.");
    }

    public async Task Author()
    {
        using (Project.Create(Folder, Templates.Blank("Warehouse induction"))) { }
        string saved;
        using (var desk = Open())
        {
            foreach (var edition in Desk.Editions())
                await Assert.That(Modules.Apply(desk, Modules.Disable(desk, edition.Publisher.Id))).IsTrue();
            await Assert.That(Modules.Tools.Editions).IsEmpty();
            var page = desk.Pages.Single().Id;
            Change(desk, page, new("Safe crossings"));
            var text = desk.Course.Nodes.Single(n => n.Activity is not null);
            Change(desk, text.Id, new("Site rules", Text: "Wear safety boots and a high visibility vest. Walk on the marked route. Report blockages."));
            var store = new TemplateStore(Path.Combine(Root, "templates"));
            var copy = Done(store.Insert(desk, store.Save(desk, text.ParentId, "Reminder"), text.ParentId));
            var reminder = desk.Children(copy).Single().Id;
            Change(desk, reminder, new("Crossing", Text: "Stop before the yellow line."));
            Done(desk.SetCompletion(reminder, true, "acknowledge"));
            Guid Import(string name) => Done(desk.Import(Media(name)));
            var image = Done(desk.InsertMedia(Import("crossing.png"), text.Id, "Crossing"));
            Change(desk, image, new("Crossing", Alt: "A teal vehicle stopped behind the yellow line."));
            var video = Done(desk.InsertMedia(Import("stop.mp4"), image, "Demonstration"));
            Change(desk, video, new("Demonstration", Transcript: "Approach the marked crossing. Stop behind the yellow line."));
            Done(desk.SetCaptions(video, Import("stop.vtt")));
            var assessment = Done(desk.Insert(Insertable.Page, page));
            Change(desk, assessment, new("Knowledge check"));
            var last = desk.Course.Nodes.First(n => n.Activity is not null && desk.PageOf(n.Id) == assessment).Id;
            Change(desk, last, new("Instructions", Text: "Choose one answer to each question."));
            foreach (var (question, right, wrong) in Quiz)
            {
                last = Done(desk.Insert(Insertable.Question, last));
                Change(desk, last, new(question, Question: question, Answers: [new(right, true), new(wrong)]));
                Done(desk.SetGraded(last, true));
            }
            Done(desk.SetPassing(80, 2));
            await Assert.That(desk.Save()).IsTrue();
            saved = Hash(desk);
        }
        using var reopened = Open();
        Modules.Refresh(reopened);
        await Assert.That(Modules.Tools.Editions).IsEmpty();
        await Assert.That(Hash(reopened)).IsEqualTo(saved);
        var intro = reopened.Course.Nodes.Single(n => n.Title == "Site rules");
        Change(reopened, intro.Id, Desk.FieldsOf(intro) with { Title = "Warehouse rules" });
        await Assert.That(reopened.Save()).IsTrue();
        await Assert.That(reopened.Findings).IsEmpty();
        await Assert.That(Desk.Accessibility(reopened.Course)).IsEmpty();
        await Assert.That(reopened.Course.Assets.Length).IsEqualTo(3);
        await Assert.That(reopened.Course.Assessment!.Questions.Length).IsEqualTo(5);
    }

    public static async Task Answer(Func<string, ILocator> choice, int start, int end, int correct)
    {
        for (var i = start; i < end; i++)
            await choice(i < correct ? Quiz[i].Right : Quiz[i].Wrong).CheckAsync();
    }

    public void Dispose()
    {
        Modules.Tools.Dispose();
        Directory.Delete(Root, recursive: true);
    }
}
