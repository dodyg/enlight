using System.Text.Json;
using Enlight.Application;
using Enlight.Contracts;

internal enum Insertable { Group, Page, Article, Block, Text, Question, Accordion }

internal enum Place { Before, After, Into }

/// <summary>One choice of a question as the inspector holds it.</summary>
internal sealed record Answer(string Text, bool Correct = false);

/// <summary>What the inspector's fields hold for one node.</summary>
internal sealed record Fields(string Title, string Text = "", string Summary = "", string Detail = "",
    string Question = "", Answer[]? Answers = null,
    string Alt = "", bool Decorative = false, string Caption = "", string Transcript = "",
    string FeedbackCorrect = "", string FeedbackIncorrect = "", AccordionSection[]? Sections = null,
    ModuleValue[]? Values = null, bool Unreadable = false, Hotspot[]? Spots = null,
    VideoCue[]? Cues = null, string Hint = "");

/// <summary>What a structural edit did: the node to select, or why nothing changed.</summary>
internal readonly record struct Edited(Guid? Node, string? Problem)
{
    public static Edited Refused(string why) => new(null, why);
}

/// <summary>
/// Structural editing. A pending field edit is written first, so that undo takes back one thing at a time.
/// </summary>
internal sealed partial class Desk
{
    private readonly Stack<CourseContent> redo = new();

    public bool CanRedo => redo.Count > 0;

    public CourseNode? Find(Guid id) => course.Nodes.FirstOrDefault(n => n.Id == id);

    /// <summary>The children in the order the learner meets them.</summary>
    public CourseNode[] Children(Guid parent) => [.. course.Nodes.Where(n => n.ParentId == parent)];

    /// <summary>The node and its ancestors, nearest first.</summary>
    public IEnumerable<CourseNode> Line(Guid id)
    {
        for (var node = Find(id); node is not null; node = Find(node.ParentId)) yield return node;
    }

    public Guid? PageOf(Guid id) => Line(id).FirstOrDefault(n => n.Kind == NodeKind.Page)?.Id;

    private IEnumerable<CourseNode> InOrder(Guid parent) =>
        Children(parent).SelectMany(n => InOrder(n.Id).Prepend(n));

    /// <summary>A discard warning applies only to the draft the author saw.</summary>
    internal long DraftVersion { get; private set; }

    /// <summary>Holds a changed node as the pending edit. The committed node discards it.</summary>
    public void Type(CourseNode changed)
    {
        if (ReadOnly) return;
        var node = Find(changed.Id);
        if (node is null) return;
        changed = Holding(node, changed);
        DraftVersion++;
        var same = node.Title == changed.Title && (node.Activity is null
            || node.Activity.Payload.AsSpan().SequenceEqual(changed.Activity!.Payload));
        if (same) saves!.Discard();
        else
        {
            saves!.Edited(new(course.Header.Id, course.Header.Revision, [new EditNode(changed)]));
            redo.Clear();
        }
    }

    // A text component holds the files its Markdown names, so that they are counted as used and travel with it.
    private CourseNode Holding(CourseNode before, CourseNode after)
    {
        var (old, now) = (MarkdownReferences.Assets(before.Activity), MarkdownReferences.Assets(after.Activity));
        if (old.Length == 0 && now.Length == 0) return after;
        return after with
        {
            AssetIds = [.. before.AssetIds.Where(a => !old.Contains(a)), .. now.Where(a => FindAsset(a) is not null)],
        };
    }

    /// <param name="module">The installed module of the node's activity, when this device may run it.</param>
    public static Fields FieldsOf(CourseNode node, LearnerModule? module = null)
    {
        var fields = new Fields(node.Title);
        if (module is not null && node.Activity is { } held && held.ModuleId == module.ModuleId
            && held.SchemaVersion == module.SchemaVersion)
            return fields with { Values = ModuleValues(held, module) };
        try
        {
            switch (node.Activity?.ModuleId)
            {
                case Templates.TextModule
                    when JsonSerializer.Deserialize(node.Activity.Payload, LessonJson.Default.LessonText) is { } text
                        && Readable(node.Activity, text):
                    return fields with { Text = text.Text, Summary = text.Summary, Detail = text.Detail };
                case Templates.QuizModule or LearnerContract.MultipleResponseModule
                    when JsonSerializer.Deserialize(node.Activity.Payload, LessonJson.Default.QuizQuestion) is { } quiz:
                    return fields with
                    {
                        Question = quiz.Question,
                        Answers = [.. quiz.Choices.Select((choice, at) => new Answer(choice, quiz.Correct.Contains(at)))],
                        Hint = quiz.Hint ?? "", FeedbackCorrect = quiz.FeedbackCorrect ?? "", FeedbackIncorrect = quiz.FeedbackIncorrect ?? "",
                    };
                case var parts when parts is not null && LearnerContract.IsParts(parts)
                    && JsonSerializer.Deserialize(node.Activity!.Payload, LessonJson.Default.AccordionData) is { } accordion:
                    return fields with { Sections = accordion.Sections };
                case var exercise when (ExerciseTypes.Is(exercise) || exercise == LearnerContract.ScenarioModule)
                    && JsonSerializer.Deserialize(node.Activity!.Payload, LessonJson.Default.ExerciseSource) is { } written:
                    return fields with
                    {
                        Question = written.Question, Text = written.Source, Hint = written.Hint ?? "",
                        FeedbackCorrect = written.FeedbackCorrect ?? "", FeedbackIncorrect = written.FeedbackIncorrect ?? "",
                    };
                case LearnerContract.InteractiveVideoModule
                    when JsonSerializer.Deserialize(node.Activity.Payload, LessonJson.Default.InteractiveVideoData) is { } video:
                    return fields with { Caption = video.Caption, Transcript = video.Transcript, Cues = video.Cues };
                case LearnerContract.HotspotsModule
                    when JsonSerializer.Deserialize(node.Activity.Payload, LessonJson.Default.HotspotData) is { } marked:
                    return fields with { Alt = marked.Alt, Caption = marked.Caption, Spots = marked.Sections };
                case LearnerContract.ImageModule
                    when JsonSerializer.Deserialize(node.Activity.Payload, LessonJson.Default.ImageData) is { } image:
                    return fields with { Alt = image.Alt, Decorative = image.Decorative, Caption = image.Caption };
                case LearnerContract.AudioModule or LearnerContract.VideoModule
                    when JsonSerializer.Deserialize(node.Activity.Payload, LessonJson.Default.MediaData) is { } media:
                    return fields with { Caption = media.Caption, Transcript = media.Transcript };
            }
        }
        catch (JsonException) { }
        return node.Activity?.ModuleId == Templates.TextModule ? fields with { Unreadable = true } : fields;
    }

    private static bool Readable(Activity activity, LessonText text) => activity.SchemaVersion == 1
        || activity.SchemaVersion == MarkdownTextData.Schema && text.Dialect == MarkdownTextData.Current;

    /// <summary>The node with the fields written into it, or what has to be corrected first.</summary>
    public static (CourseNode? Node, string? Problem) Compose(CourseNode node, Fields fields)
    {
        var title = fields.Title.Trim();
        if (!UsableTitle(title)) return (null, "Enter a title.");
        node = node with { Title = title };
        switch (node.Activity?.ModuleId)
        {
            case Templates.TextModule:
                // Text in a form this version cannot read is kept as it is. Only its title changes.
                if (JsonSerializer.Deserialize(node.Activity.Payload, LessonJson.Default.LessonText) is not { } held
                    || !Readable(node.Activity, held)) return (node, null);
                var text = held with { Text = fields.Text, Summary = fields.Summary.Trim(), Detail = fields.Detail };
                return (node with { Activity = node.Activity with
                    { Payload = JsonSerializer.SerializeToUtf8Bytes(text, LessonJson.Default.LessonText) } }, null);
            case Templates.QuizModule or LearnerContract.MultipleResponseModule:
                // A choice left empty is not kept, unless it is the one marked correct.
                var answers = (fields.Answers ?? []).Where(x => x.Correct || !string.IsNullOrWhiteSpace(x.Text)).ToArray();
                if (answers.Any(x => string.IsNullOrWhiteSpace(x.Text)))
                    return (null, "Give every correct choice some text.");
                if (answers.Length < 2) return (null, "Enter at least two choices.");
                var choices = answers.Select(x => x.Text.Trim()).ToArray();
                var correct = Enumerable.Range(0, answers.Length).Where(i => answers[i].Correct).ToArray();
                if (correct.Length == 0 || node.Activity.ModuleId == Templates.QuizModule && correct.Length != 1)
                    return (null, node.Activity.ModuleId == Templates.QuizModule
                        ? "Mark the one correct choice." : "Mark at least one correct choice.");
                static string? Said(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
                var quiz = new QuizQuestion(fields.Question, choices, correct)
                    { Hint = Said(fields.Hint), FeedbackCorrect = Said(fields.FeedbackCorrect), FeedbackIncorrect = Said(fields.FeedbackIncorrect) };
                return (node with { Activity = node.Activity with
                    { Payload = JsonSerializer.SerializeToUtf8Bytes(quiz, LessonJson.Default.QuizQuestion) } }, null);
            case var parts when parts is not null && LearnerContract.IsParts(parts):
                if (node.Activity!.ModuleId == LearnerContract.GlossaryModule && fields.Sections?.Length > 30)
                    return (null, "A glossary component has up to 30 terms. Add another for more.");
                if (LearnerContract.IsInteraction(parts) && fields.Sections?.Length > 30)
                    return (null, "Use up to 30 items per interaction.");
                if (node.Activity.ModuleId == LearnerContract.CarouselModule && fields.Sections?.Length > 30)
                    return (null, "A carousel has up to 30 items.");
                if (node.Activity.ModuleId == LearnerContract.FlashcardsModule && fields.Sections?.Length > 100)
                    return (null, "A set has up to 100 cards.");
                if (fields.Sections is not { Length: > 0 } sections || sections.Any(s => string.IsNullOrWhiteSpace(s.Title)))
                    return (null, "Give every part a heading.");
                return (node with { Activity = node.Activity with { Payload = JsonSerializer.SerializeToUtf8Bytes(
                    new AccordionData(sections), LessonJson.Default.AccordionData) } }, null);
            case var exercise when ExerciseTypes.Is(exercise):
                static string? Kept(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
                var source = new ExerciseSource(fields.Question, fields.Text.ReplaceLineEndings("\n"))
                    { Hint = Kept(fields.Hint), FeedbackCorrect = Kept(fields.FeedbackCorrect), FeedbackIncorrect = Kept(fields.FeedbackIncorrect) };
                if (ExerciseSources.Read(exercise!, source).Problem is { } wrong) return (null, wrong);
                return (node with { Activity = node.Activity! with
                    { Payload = JsonSerializer.SerializeToUtf8Bytes(source, LessonJson.Default.ExerciseSource) } }, null);
            case LearnerContract.ScenarioModule:
                var scenario = new ExerciseSource(fields.Question, fields.Text.ReplaceLineEndings("\n"));
                if (ScenarioSources.Read(scenario).Problem is { } flaw) return (null, flaw);
                return (node with { Activity = node.Activity! with
                    { Payload = JsonSerializer.SerializeToUtf8Bytes(scenario, LessonJson.Default.ExerciseSource) } }, null);
            case LearnerContract.InteractiveVideoModule:
                var cues = fields.Cues ?? [];
                if (cues.Length > 30) return (null, "A video has up to 30 stops.");
                if (cues.Any(c => string.IsNullOrWhiteSpace(c.Title))) return (null, "Give every stop a heading.");
                if (cues.Any(c => c.Kind == "question" && (c.Choices.Length < 2 || c.Correct.Length == 0)))
                    return (null, "A question needs two choices or more, with a * before each correct one.");
                return (node with { Activity = node.Activity with { Payload = JsonSerializer.SerializeToUtf8Bytes(
                    new InteractiveVideoData(fields.Caption, fields.Transcript, [.. cues.OrderBy(c => c.At)]),
                    LessonJson.Default.InteractiveVideoData) } }, null);
            case LearnerContract.HotspotsModule:
                if (string.IsNullOrWhiteSpace(fields.Alt)) return (null, "Describe the image.");
                if (fields.Spots is not { Length: > 0 and <= 30 } spots || spots.Any(s => string.IsNullOrWhiteSpace(s.Title)))
                    return (null, "Give every place a name. There can be up to 30.");
                if (spots.Any(s => s.X is not (>= 0 and <= 100) || s.Y is not (>= 0 and <= 100)))
                    return (null, "A place is from 0 to 100 across and down the image.");
                return (node with { Activity = node.Activity with { Payload = JsonSerializer.SerializeToUtf8Bytes(
                    new HotspotData(fields.Alt.Trim(), fields.Caption, spots), LessonJson.Default.HotspotData) } }, null);
            case LearnerContract.ImageModule:
                if (!fields.Decorative && string.IsNullOrWhiteSpace(fields.Alt))
                    return (null, "Describe the image, or mark it decorative.");
                var image = new ImageData(fields.Decorative ? "" : fields.Alt.Trim(), fields.Decorative, fields.Caption);
                return (node with { Activity = node.Activity with
                    { Payload = JsonSerializer.SerializeToUtf8Bytes(image, LessonJson.Default.ImageData) } }, null);
            case LearnerContract.AudioModule or LearnerContract.VideoModule:
                var media = new MediaData(fields.Caption, fields.Transcript);
                return (node with { Activity = node.Activity with
                    { Payload = JsonSerializer.SerializeToUtf8Bytes(media, LessonJson.Default.MediaData) } }, null);
            default:
                return fields.Values is { } values && node.Activity is not null
                    ? ComposeModule(node, values)
                    : (node, null);
        }
    }

    /// <summary>Adds beside or inside the selected node, with the article, block and text a new container needs.</summary>
    /// <summary>An activity of named parts, after the selection: tabs or flashcards.</summary>
    public Edited InsertParts(Guid selected, string module, string title, params AccordionSection[] parts) =>
        InsertComponent(selected, title, new(module, 1, false, LearnerContract.IsInteraction(module) ? "completed" : "view",
            JsonSerializer.SerializeToUtf8Bytes(new AccordionData(parts), LessonJson.Default.AccordionData)), []);

    public Edited Insert(Insertable what, Guid selected)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        var line = Line(selected).ToArray();
        CourseNode? At(NodeKind kind) => line.FirstOrDefault(n => n.Kind == kind);
        int After(Guid parent, CourseNode? sibling)
        {
            var siblings = Children(parent);
            return sibling is null ? siblings.Length : Array.FindIndex(siblings, n => n.Id == sibling.Id) + 1;
        }
        var changes = new List<NodeEdit>();
        CourseNode Add(Guid parent, NodeKind kind, string title, int position, Activity? activity = null)
        {
            var node = new CourseNode(Guid.NewGuid(), parent, kind, title,
                kind == NodeKind.Component ? position : 0, [], [], [], activity);
            changes.Add(new InsertNode(node, position));
            return node;
        }
        CourseNode Text(Guid block, int position) => Add(block, NodeKind.Component, "Text", position,
            Templates.Text("New text"));
        CourseNode Block(Guid article, int position)
        {
            var block = Add(article, NodeKind.Block, "New block", position);
            Text(block.Id, 0);
            return block;
        }
        CourseNode Article(Guid page, int position)
        {
            var article = Add(page, NodeKind.Article, "New article", position);
            Block(article.Id, 0);
            return article;
        }

        var page = At(NodeKind.Page);
        var article = At(NodeKind.Article) ?? (page is null ? null : Children(page.Id).LastOrDefault());
        var block = At(NodeKind.Block) ?? (article is null ? null : Children(article.Id).LastOrDefault());
        CourseNode made;
        switch (what)
        {
            case Insertable.Page:
                // A selected group takes the lesson. Otherwise it goes beside the selected one.
                var parent = page?.ParentId ?? At(NodeKind.Group)?.Id ?? course.Header.Id;
                made = Add(parent, NodeKind.Page, "New lesson", After(parent, page));
                Article(made.Id, 0);
                break;
            case Insertable.Group:
                var beside = page ?? At(NodeKind.Group);
                var level = beside?.ParentId ?? course.Header.Id;
                made = Add(level, NodeKind.Group, "New group", After(level, beside));
                Article(Add(made.Id, NodeKind.Page, "New lesson", 0).Id, 0);
                break;
            case Insertable.Accordion:
                return InsertComponent(selected, "Accordion", new(LearnerContract.AccordionModule, 1, false, "view",
                    JsonSerializer.SerializeToUtf8Bytes(new AccordionData([new("First section", "")]),
                        LessonJson.Default.AccordionData)), []);
            case Insertable.Article when page is not null:
                made = Article(page.Id, After(page.Id, At(NodeKind.Article)));
                break;
            case Insertable.Block when article is not null:
                made = Block(article.Id, After(article.Id, At(NodeKind.Block)));
                break;
            case Insertable.Text when block is not null:
                made = Text(block.Id, After(block.Id, At(NodeKind.Component)));
                break;
            case Insertable.Question when block is not null:
                made = Add(block.Id, NodeKind.Component, "Question", After(block.Id, At(NodeKind.Component)),
                    new(Templates.QuizModule, 1, true, "submit", JsonSerializer.SerializeToUtf8Bytes(
                        new QuizQuestion("New question", ["First choice", "Second choice"], [0]),
                        LessonJson.Default.QuizQuestion)));
                break;
            default:
                return Edited.Refused("Select where it should go first.");
        }
        return Apply(made.Id, [.. changes]);
    }

    // At the end of the block the selection is in, or after the selected component.
    private Edited InsertComponent(Guid selected, string title, Activity activity, Guid[] assets)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        var line = Line(selected).ToArray();
        var page = line.FirstOrDefault(n => n.Kind == NodeKind.Page);
        var article = line.FirstOrDefault(n => n.Kind == NodeKind.Article)
            ?? (page is null ? null : Children(page.Id).LastOrDefault());
        var block = line.FirstOrDefault(n => n.Kind == NodeKind.Block)
            ?? (article is null ? null : Children(article.Id).LastOrDefault());
        if (block is null) return Edited.Refused("Select where it should go first.");
        var siblings = Children(block.Id);
        var after = line.FirstOrDefault(n => n.Kind == NodeKind.Component);
        var at = after is null ? siblings.Length : Array.FindIndex(siblings, n => n.Id == after.Id) + 1;
        var node = new CourseNode(Guid.NewGuid(), block.Id, NodeKind.Component, title, at, [], [], assets, activity);
        return Apply(node.Id, new InsertNode(node, at));
    }

    /// <summary>
    /// Rewrites schema 1 text as Markdown that reads the same. It is an edit like any other, so undo takes it
    /// back. Properties this version does not know are kept by no conversion, so such text is refused.
    /// </summary>
    public Edited ConvertToMarkdown(Guid id)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        if (Find(id) is not { Activity: { ModuleId: Templates.TextModule, SchemaVersion: 1 } activity } node
            || JsonSerializer.Deserialize(activity.Payload, LessonJson.Default.LessonText) is not { } old)
            return Edited.Refused("Select text in the old formatting.");
        var text = Templates.Text(MarkdownConversion.FromPlain(old.Text), old.Summary,
            MarkdownConversion.FromPlain(old.Detail));
        var converted = node with
        {
            Activity = activity with { SchemaVersion = text.SchemaVersion, Payload = text.Payload },
        };
        return Apply(id, new EditNode(converted));
    }

    /// <summary>Replaces the chosen occurrences in one change, so one undo returns all of them.</summary>
    /// <param name="revision">Of the course that was searched.</param>
    public Edited ReplaceText(long revision, IReadOnlyList<TextHit> chosen, string replacement)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        if (revision != course.Header.Revision)
            return Edited.Refused("The course changed since the search. Search again.");
        var (changed, why) = CourseSearch.Replace(course, chosen, replacement);
        if (why is not null) return Edited.Refused(why);
        return changed.Length == 0 ? Edited.Refused("Choose what to replace.")
            : Apply(changed[0].Id, [.. changed.Select(n => new EditNode(n))]);
    }

    /// <summary>
    /// Returns the outline, contents, files and assessment to a saved version, as one change that undo takes
    /// back. The course keeps its identity. The theme is a project setting and is set beside it.
    /// </summary>
    public Edited Restore(CourseVersion version)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        var then = version.Course;
        if (then.Header.Id != course.Header.Id) return Edited.Refused("That version is of another course.");
        foreach (var asset in then.Assets)
            if (!File.Exists(Path.Combine(Folder, asset.RelativePath)))
                return Edited.Refused("A file of that version is missing. Nothing was restored.");
        // The assessment is taken off first and put back last, so that it never names a node that is not there.
        var result = Apply(course.Header.Id,
            new SetAssessment(null), new RevertContent(then.Nodes, then.Assets), new SetAssessment(then.Assessment));
        if (result.Problem is not null) return result;
        var theme = SetTheme(version.Theme);
        return theme.Problem is null ? result : theme;
    }

    public Edited Duplicate(Guid id)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        if (Find(id) is null) return Edited.Refused("Select something to duplicate.");
        var ids = InOrder(id).Select(n => n.Id).Prepend(id).ToDictionary(n => n, _ => Guid.NewGuid());
        // Text in the copy that names something copied with it has to name the copy.
        var renamed = new List<NodeEdit>();
        foreach (var node in course.Nodes.Where(n => ids.ContainsKey(n.Id)))
        {
            var activity = MarkdownReferences.Remap(node.Activity, ids);
            if (ReferenceEquals(activity, node.Activity)) continue;
            renamed.Add(new EditNode(node with
            {
                Id = ids[node.Id], ParentId = ids.GetValueOrDefault(node.ParentId, node.ParentId),
                ReadingOrder = node.Id == id && node.Kind == NodeKind.Component ? node.ReadingOrder + 1 : node.ReadingOrder,
                Links = [.. node.Links.Select(l => ids.GetValueOrDefault(l, l))],
                Prerequisites = [.. node.Prerequisites.Select(p => ids.GetValueOrDefault(p, p))], Activity = activity,
            }));
        }
        return Apply(ids[id], [new DuplicateNode(id, ids), .. renamed]);
    }

    /// <summary>Removes the node and selects its neighbour.</summary>
    public Edited Delete(Guid id)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        if (Find(id) is not { } node) return Edited.Refused("Select something to delete.");
        var gone = InOrder(id).Select(n => n.Id).Prepend(id).ToHashSet();
        if (Pages.All(p => gone.Contains(p.Id))) return Edited.Refused("A course needs at least one lesson.");
        if (course.Nodes.Any(n => !gone.Contains(n.Id) && n.Links.Concat(n.Prerequisites).Any(gone.Contains)))
            return Edited.Refused("Something else links to it or waits for it.");
        var siblings = Children(node.ParentId);
        var at = Array.FindIndex(siblings, n => n.Id == id);
        var next = at + 1 < siblings.Length ? siblings[at + 1].Id : at > 0 ? siblings[at - 1].Id : node.ParentId;
        // Graded questions that go leave the assessment in the same change. With none left the course is ungraded.
        NodeEdit[] changes = course.Assessment is { } a && a.Questions.Any(gone.Contains)
            ? [new SetAssessment(a.Questions.All(gone.Contains) ? null
                : Keeping(a, [.. a.Questions.Where(q => !gone.Contains(q))])), new DeleteNode(id)]
            : [new DeleteNode(id)];
        return Apply(next, changes);
    }

    /// <summary>
    /// One step up or down. Past the end of its container it goes into the neighbouring one, on this lesson
    /// or the next. It is what a drag does, by keyboard.
    /// </summary>
    public Edited Shift(Guid id, int step)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        if (Find(id) is not { } node) return Edited.Refused("Select something to move.");
        var siblings = Children(node.ParentId);
        var to = Array.FindIndex(siblings, n => n.Id == id) + step;
        if (to >= 0 && to < siblings.Length) return Apply(id, new MoveNode(id, node.ParentId, to));
        var edge = step < 0 ? "It is already first." : "It is already last.";
        if (node.Kind is NodeKind.Page or NodeKind.Group || Find(node.ParentId) is not { } parent)
            return Edited.Refused(edge);
        var containers = InOrder(course.Header.Id).Where(n => n.Kind == parent.Kind).ToArray();
        var next = Array.FindIndex(containers, n => n.Id == parent.Id) + step;
        if (next < 0 || next >= containers.Length) return Edited.Refused(edge);
        var target = containers[next].Id;
        return Apply(id, new MoveNode(id, target, step > 0 ? 0 : Children(target).Length));
    }

    /// <summary>To the end of another lesson, keeping its identity and so every reference to it.</summary>
    public Edited MoveToPage(Guid id, Guid page)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        var kind = Find(id)?.Kind;
        var article = Children(page).LastOrDefault();
        var target = kind switch
        {
            NodeKind.Article => page,
            NodeKind.Block => article?.Id,
            NodeKind.Component => article is null ? null : Children(article.Id).LastOrDefault()?.Id,
            _ => null,
        };
        if (target is not { } parent) return Edited.Refused("That lesson has nowhere to put it.");
        return Find(id)!.ParentId == parent ? new(id, null)
            : Apply(id, new MoveNode(id, parent, Children(parent).Length));
    }

    /// <summary>A drag dropped before, after or into another node.</summary>
    public Edited Drop(Guid id, Guid target, Place place)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        if (Find(id) is null || Find(target) is not { } onto || Line(target).Any(n => n.Id == id))
            return Edited.Refused("It cannot go there.");
        var parent = place == Place.Into ? onto.Id : onto.ParentId;
        var siblings = Children(parent).Where(n => n.Id != id).ToArray();
        var at = place == Place.Into ? siblings.Length
            : Array.FindIndex(siblings, n => n.Id == target) + (place == Place.After ? 1 : 0);
        return Apply(id, new MoveNode(id, parent, at));
    }

    public Edited Undo() => History(() =>
    {
        var before = course;
        var result = project!.Session.Undo(course.Header.Revision);
        if (result == Rejection.None) redo.Push(before);
        return result;
    }, "There is nothing to undo.");

    public Edited Redo() => History(() =>
    {
        if (!redo.TryPeek(out var next)) return Rejection.EmptyHistory;
        var result = project!.Session.Execute(new(course.Header.Id, course.Header.Revision,
            [new RevertContent(next.Nodes, next.Assets), new SetAssessment(next.Assessment)]));
        if (result == Rejection.None) redo.Pop();
        return result;
    }, "There is nothing to redo.");

    private Edited History(Func<Rejection> step, string nothing)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        var had = course.Nodes.Select(n => n.Id).ToHashSet();
        try
        {
            var result = step();
            Refresh();
            // What came back is what the author will look for, such as a block that was deleted.
            return result == Rejection.None
                ? new(course.Nodes.FirstOrDefault(n => !had.Contains(n.Id) && (had.Contains(n.ParentId)
                    || n.ParentId == course.Header.Id))?.Id, null)
                : Edited.Refused(result == Rejection.EmptyHistory ? nothing : $"Edit rejected: {result}");
        }
        catch (Exception error) when (Storage(error)) { return Edited.Refused($"Not saved: {error.Message}"); }
        finally { Refresh(); }
    }

    private bool Ready(out string problem)
    {
        problem = ReadOnly ? "Save a copy to edit." : Flush() ? "" : "The last edit could not be saved.";
        return problem.Length == 0;
    }

    private Edited Apply(Guid select, params NodeEdit[] changes)
    {
        try
        {
            var result = project!.Session.Execute(new(course.Header.Id, course.Header.Revision, changes));
            if (result != Rejection.None) return Edited.Refused("It cannot go there.");
            redo.Clear();
            return new(select, null);
        }
        catch (Exception error) when (Storage(error)) { return Edited.Refused($"Not saved: {error.Message}"); }
        finally { Refresh(); }
    }

    private static bool Storage(Exception error) => error is IOException or Microsoft.Data.Sqlite.SqliteException
        or UnauthorizedAccessException or InvalidDataException;
}
