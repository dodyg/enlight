using System.Text.Json;
using Enlight.Application;
using Enlight.Contracts;
using Microsoft.Data.Sqlite;

internal enum ReviewField { Heading, Description, Captions, Transcript, Text, Detail }

internal sealed record ReviewIssue(Guid Node, ReviewField Field, string Message);

/// <summary>Completion and grading rules, navigation locks and the theme.</summary>
internal sealed partial class Desk
{
    public CourseFinding[] Findings => CourseRules.Check(course);

    public static IEnumerable<ReviewIssue> Accessibility(CourseContent content)
    {
        var captions = content.Assets.Where(a => a.MediaType == "text/vtt").Select(a => a.Id).ToHashSet();
        foreach (var node in content.Nodes)
        {
            if (node.Kind is NodeKind.Page or NodeKind.Article && string.IsNullOrWhiteSpace(node.Title))
                yield return new(node.Id, ReviewField.Heading, "Give this heading a descriptive title.");
            var kind = node.Activity?.ModuleId;
            if (kind == Templates.TextModule)
            {
                var text = FieldsOf(node);
                foreach (var (words, field) in new[] { (text.Text, ReviewField.Text), (text.Detail, ReviewField.Detail) })
                    foreach (var problem in Prose(node, words))
                        yield return new(node.Id, field, problem);
                continue;
            }
            if (kind == LearnerContract.HotspotsModule)
            {
                var alt = FieldsOf(node).Alt;
                if (string.IsNullOrWhiteSpace(alt) || alt == node.Title)
                    yield return new(node.Id, ReviewField.Description, $"Review the image description for “{node.Title}”. Say what the picture shows.");
                continue;
            }
            if (LearnerContract.HasPartAssets(kind) && FieldsOf(node).Sections is { } items
                && items.Any(i => i.Picture is not null && string.IsNullOrWhiteSpace(i.Alt)))
                yield return new(node.Id, ReviewField.Description, $"Say what each picture in “{node.Title}” shows.");
            if (kind == LearnerContract.InteractiveVideoModule) kind = LearnerContract.VideoModule;
            if (kind is not (LearnerContract.ImageModule or LearnerContract.VideoModule or LearnerContract.AudioModule))
                continue;
            var fields = FieldsOf(node);
            if (kind == LearnerContract.ImageModule)
            {
                if (!fields.Decorative && (string.IsNullOrWhiteSpace(fields.Alt) || fields.Alt == node.Title))
                    yield return new(node.Id, ReviewField.Description, $"Review the image description for “{node.Title}”. Describe its purpose or mark it decorative.");
                continue;
            }
            if (kind == LearnerContract.VideoModule && !node.AssetIds.Any(captions.Contains))
                yield return new(node.Id, ReviewField.Captions, $"Attach captions to “{node.Title}”.");
            if (string.IsNullOrWhiteSpace(fields.Transcript))
                yield return new(node.Id, ReviewField.Transcript, $"Add a transcript for “{node.Title}”.");
        }
    }

    private static readonly HashSet<string> Vague = new(StringComparer.OrdinalIgnoreCase)
        { "click here", "here", "link", "this link", "more", "read more", "this", "this page" };

    // Headings that skip a level, and link text that says nothing on its own. Both are read from the parsed
    // text, so code and literal characters are not mistaken for either.
    private static IEnumerable<string> Prose(CourseNode node, string source)
    {
        if (string.IsNullOrWhiteSpace(source)) yield break;
        var parsed = EnlightMarkdown.Parse(source).Nodes;
        var last = 0;
        foreach (var heading in EnlightMarkdown.OfType(parsed, "heading"))
        {
            var level = heading.Level ?? 1;
            if (last > 0 && level > last + 1)
                yield return $"In “{node.Title}”, the heading “{Words(heading)}” skips a level. Use one # more than the heading before it.";
            last = level;
        }
        foreach (var link in EnlightMarkdown.OfType(parsed, "link").Concat(EnlightMarkdown.OfType(parsed, "courseLink")))
        {
            var label = Words(link).Trim().TrimEnd('.', ':');
            if (label.Length == 0 || Vague.Contains(label)
                || label.StartsWith("http", StringComparison.OrdinalIgnoreCase) || label.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
                yield return $"In “{node.Title}”, the link “{label}” does not say where it goes.";
        }
    }

    private static string Words(MarkdownNode node) => node.Text ?? string.Concat((node.Children ?? []).Select(Words));

    public CourseTheme Theme => view?.Theme ?? project!.Theme;

    public bool IsGraded(Guid node) => course.Assessment?.Questions.Contains(node) == true;

    /// <summary>Whether completion waits for the activity, and what completes it.</summary>
    public Edited SetCompletion(Guid component, bool required, string trigger)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        if (Find(component) is not { Activity: { } activity } node) return Edited.Refused("Select an activity.");
        if (!CourseRules.Triggers(activity.ModuleId).Contains(trigger))
            return Edited.Refused("That does not complete this kind of activity.");
        return Apply(component, new EditNode(node with
            { Activity = activity with { Required = required, Trigger = trigger } }));
    }

    /// <summary>A graded question counts toward the score. Any other is practice.</summary>
    public Edited SetGraded(Guid component, bool graded)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        if (!CourseRules.IsQuestion(Find(component)?.Activity?.ModuleId)) return Edited.Refused("Select a question.");
        var now = course.Assessment ?? new([], 80, 1);
        // In the order the learner meets them.
        var wanted = InOrder(course.Header.Id).Select(n => n.Id)
            .Where(id => id == component ? graded : now.Questions.Contains(id)).ToArray();
        return Apply(component, new SetAssessment(wanted.Length == 0 ? null : Keeping(now, wanted)));
    }

    /// <summary>The assessment with only these graded questions: banks and notes let go of the others.</summary>
    private static Assessment Keeping(Assessment assessment, Guid[] questions)
    {
        QuestionDraw[] draws = [.. (assessment.Draws ?? [])
            .Select(d => d with { Questions = [.. d.Questions.Where(questions.Contains)] })
            .Where(d => d.Questions.Length > 0)];
        QuestionTag[] tags = [.. (assessment.Tags ?? []).Where(t => questions.Contains(t.Question))];
        var rules = assessment.Rules is { } held
            ? held with { Weights = [.. held.Weights.Where(w => questions.Contains(w.Question))] } : null;
        return assessment with
        {
            Rules = rules, Questions = questions, Draws = draws.Length == 0 ? null : draws, Tags = tags.Length == 0 ? null : tags,
        };
    }

    /// <summary>Puts a graded question in the bank of a topic, or takes it out so that every attempt is asked it.</summary>
    public Edited SetTopic(Guid question, string topic)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        if (course.Assessment is not { } now || !now.Questions.Contains(question))
            return Edited.Refused("Only a graded question goes in a bank.");
        topic = topic.Trim();
        var draws = (now.Draws ?? []).Select(d => d with { Questions = [.. d.Questions.Where(q => q != question)] })
            .ToList();
        if (topic.Length > 0)
        {
            var at = draws.FindIndex(d => string.Equals(d.Topic, topic, StringComparison.CurrentCultureIgnoreCase));
            if (at < 0) draws.Add(new(topic, 1, [question]));
            else draws[at] = draws[at] with { Questions = [.. draws[at].Questions, question] };
        }
        draws.RemoveAll(d => d.Questions.Length == 0);
        return Apply(question, new SetAssessment(now with { Draws = draws.Count == 0 ? null : [.. draws] }));
    }

    /// <summary>How many of a bank one attempt is asked. More than it holds is reported until it is put right.</summary>
    public Edited SetDraw(string topic, int count)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        if (course.Assessment is not { Draws: { } draws } now || !draws.Any(d => d.Topic == topic))
            return Edited.Refused("There is no such bank.");
        if (count is < 1 or > 100) return Edited.Refused("A bank draws from 1 to 100 questions.");
        return Apply(course.Header.Id, new SetAssessment(now with
            { Draws = [.. draws.Select(d => d.Topic == topic ? d with { Count = count } : d)] }));
    }

    /// <summary>The author's notes of how hard a graded question is and what it is for.</summary>
    public Edited SetTag(Guid question, string difficulty, string objective)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        if (course.Assessment is not { } now || !now.Questions.Contains(question))
            return Edited.Refused("Only a graded question takes notes.");
        var tags = (now.Tags ?? []).Where(t => t.Question != question).ToList();
        var tag = new QuestionTag(question, difficulty.Trim(), objective.Trim());
        if (tag.Difficulty.Length > 0 || tag.Objective.Length > 0) tags.Add(tag);
        return Apply(question, new SetAssessment(now with { Tags = tags.Count == 0 ? null : [.. tags] }));
    }

    public Edited SetPassing(int percent, int submissions)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        if (course.Assessment is not { } now) return Edited.Refused("Mark a question as graded first.");
        if (percent is < 0 or > 100) return Edited.Refused("The pass mark is from 0 to 100.");
        if (submissions is < 1 or > 5) return Edited.Refused("Allow one to five submissions.");
        return Apply(course.Header.Id, new SetAssessment(now with { PassPercent = percent, MaxSubmissions = submissions }));
    }

    public Edited SetRules(AssessmentRules rules)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        if (course.Assessment is not { } now) return Edited.Refused("Mark a question as graded first.");
        if (rules.Minutes is < 0 or > 600) return Edited.Refused("Allow from 1 to 600 minutes, or 0 for no limit.");
        if (rules.Weights.Any(w => w.Points is < 1 or > 100)) return Edited.Refused("A question is worth 1 to 100 points.");
        rules = rules with { Weights = [.. rules.Weights.Where(w => w.Points != 1 && now.Questions.Contains(w.Question))] };
        var plain = rules is { Partial: false, Shuffle: false, Minutes: 0 } && rules.Weights.Length == 0;
        return Apply(course.Header.Id, new SetAssessment(now with { Rules = plain ? null : rules }));
    }

    /// <summary>One correct answer or several. Going back to one keeps the first of them.</summary>
    public Edited SetMultiple(Guid component, bool multiple)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        if (Find(component) is not { Activity: { } activity } node || activity.ModuleId is not (Templates.QuizModule or LearnerContract.MultipleResponseModule)
            || JsonSerializer.Deserialize(activity.Payload, LessonJson.Default.QuizQuestion) is not { } quiz)
            return Edited.Refused("Select a question.");
        if (!multiple) quiz = quiz with { Correct = [.. quiz.Correct.Take(1)] };
        return Apply(component, new EditNode(node with { Activity = activity with
        {
            ModuleId = multiple ? LearnerContract.MultipleResponseModule : Templates.QuizModule,
            Payload = JsonSerializer.SerializeToUtf8Bytes(quiz, LessonJson.Default.QuizQuestion),
        } }));
    }

    /// <summary>
    /// Keeps a node closed until another is done. A lock that nothing could ever open, or that goes in a
    /// circle, is refused.
    /// </summary>
    public Edited SetLock(Guid node, Guid until, bool locked)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        if (Find(node) is not { } held || Find(until) is null) return Edited.Refused("Select something to lock.");
        var changed = held with
        {
            Prerequisites = locked ? [.. held.Prerequisites.Where(p => p != until), until]
                : [.. held.Prerequisites.Where(p => p != until)],
        };
        if (locked)
        {
            const string Never = "That would leave something locked for ever.";
            if (Line(node).Any(n => n.Id == until) || Line(until).Any(n => n.Id == node))
                return Edited.Refused(Never);
            var known = Findings.Select(f => f.Message).ToHashSet();
            var after = course with { Nodes = [.. course.Nodes.Select(n => n.Id == node ? changed : n)] };
            if (CourseRules.Check(after).Any(f => !known.Contains(f.Message))) return Edited.Refused(Never);
        }
        var result = Apply(node, new EditNode(changed));
        return result.Problem is null ? result : Edited.Refused("That would make the lessons wait for each other.");
    }

    /// <summary>A block shows its components in two columns, read across then down.</summary>
    public Edited SetPaired(Guid block, bool paired)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        if (Find(block) is not { Kind: NodeKind.Block } node) return Edited.Refused("Select a block.");
        return Apply(block, new EditNode(node with { Paired = paired }));
    }

    /// <summary>A button after the node that takes the learner to the target.</summary>
    public Edited SetLink(Guid node, Guid target, bool linked)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        if (Find(node) is not { Kind: not NodeKind.Group } source || Find(target) is not { Kind: not NodeKind.Group })
            return Edited.Refused("A group has no link.");
        Guid[] others = [.. source.Links.Where(l => l != target)];
        return Apply(node, new EditNode(source with { Links = linked ? [.. others, target] : others }));
    }

    /// <summary>A lesson or group goes to the end of a group, or back to the top with the course's own ID.</summary>
    public Edited MoveToGroup(Guid node, Guid group)
    {
        if (!Ready(out var problem)) return Edited.Refused(problem);
        if (Find(node) is not { Kind: NodeKind.Page or NodeKind.Group } moved
            || group != course.Header.Id && Find(group) is not { Kind: NodeKind.Group }
            || Line(group).Any(n => n.Id == node))
            return Edited.Refused("It cannot go there.");
        return moved.ParentId == group ? new(node, null)
            : Apply(node, new MoveNode(node, group, Children(group).Length));
    }

    /// <summary>The theme is a project setting, so it is kept at once and undo leaves it.</summary>
    public Edited SetTheme(CourseTheme theme)
    {
        if (ReadOnly) return Edited.Refused("Save a copy to edit.");
        if (new[] { theme.Accent, theme.Background, theme.Text }.Any(c => c is not null && !CourseRules.IsColour(c)))
            return Edited.Refused("Write a colour as # and six hexadecimal digits, such as #1f4fbf.");
        if (theme.Logo is { } logo && FindAsset(logo)?.MediaType.StartsWith("image/", StringComparison.Ordinal) != true)
            return Edited.Refused("The logo is an image from the library.");
        if (theme.Cover is { } cover && FindAsset(cover)?.MediaType.StartsWith("image/", StringComparison.Ordinal) != true)
            return Edited.Refused("The cover is an image from the library.");
        if (theme.Language.Length > 0 && (theme.Language.Length > 20 || !CourseLanguage.IsCode(theme.Language)))
            return Edited.Refused("Write the language as a code, such as fr or pt-BR.");
        if (theme.CertificateNote.Length > 300) return Edited.Refused("The certificate note is at most 300 characters.");
        try
        {
            project!.SetTheme(theme);
            return new(null, null);
        }
        catch (SqliteException error) { return Edited.Refused($"Not saved: {error.Message}"); }
    }
}
