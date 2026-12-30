using System.Text.Json;
using System.Text.Json.Serialization;
using Enlight.Contracts;

internal sealed record LessonText(string Text, string Summary, string Detail)
{
    /// <summary>Null for schema 1 text, which is not Markdown.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Dialect { get; init; }
}
internal sealed record QuizQuestion(string Question, string[] Choices, int[] Correct)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Hint { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FeedbackCorrect { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FeedbackIncorrect { get; init; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(LessonText))]
[JsonSerializable(typeof(QuizQuestion))]
[JsonSerializable(typeof(ImageData))]
[JsonSerializable(typeof(MediaData))]
[JsonSerializable(typeof(AccordionData))]
[JsonSerializable(typeof(HotspotData))]
[JsonSerializable(typeof(Enlight.Application.ExerciseSource))]
[JsonSerializable(typeof(InteractiveVideoData))]
internal sealed partial class LessonJson : JsonSerializerContext;

/// <summary>The blank course and the starter lessons. Each page gets its first article and block.</summary>
internal static class Templates
{
    public const string TextModule = LearnerContract.TextModule;
    public const string QuizModule = LearnerContract.QuizModule;

    public static CourseContent Blank(string title)
    {
        var course = Guid.NewGuid();
        var nodes = new List<CourseNode>();
        Page(nodes, course, "First lesson", new("", "", ""));
        return new(new Course(course, 0, title), nodes.ToArray(), [], null);
    }

    public static CourseContent Starter(string title)
    {
        var course = Guid.NewGuid();
        var nodes = new List<CourseNode>();
        Page(nodes, course, "Safety equipment", new(
            "Check the signs at the warehouse entrance before you step onto the floor.",
            "What should I wear?",
            "Wear safety footwear and a high-visibility vest. Follow the posted requirements for each zone."));
        var block = Page(nodes, course, "Marked walkways", new(
            "Stay inside the marked pedestrian route when moving between work areas.",
            "What if the route is blocked?",
            "Stop and report the obstruction. Use a designated alternative route."));
        var quiz = new CourseNode(Guid.NewGuid(), block, NodeKind.Component, "Walkway check", 1, [], [], [],
            new Activity(QuizModule, 1, true, "submit", JsonSerializer.SerializeToUtf8Bytes(new QuizQuestion(
                "The marked route is blocked. What do you do?",
                ["Stop and report it", "Step around it through the vehicle lane"], [0]),
                LessonJson.Default.QuizQuestion)));
        nodes.Add(quiz);
        return new(new Course(course, 0, title), nodes.ToArray(), [], new Assessment([quiz.Id], 80, 3));
    }

    /// <summary>A new text component, written in Markdown.</summary>
    public static Activity Text(string text, string summary = "", string detail = "") =>
        new(TextModule, MarkdownTextData.Schema, false, "view", JsonSerializer.SerializeToUtf8Bytes(
            new LessonText(text, summary, detail) { Dialect = MarkdownTextData.Current },
            LessonJson.Default.LessonText));

    private static Guid Page(List<CourseNode> nodes, Guid course, string title, LessonText text)
    {
        var page = new CourseNode(Guid.NewGuid(), course, NodeKind.Page, title, 0, [], [], [], null);
        var article = new CourseNode(Guid.NewGuid(), page.Id, NodeKind.Article, title, 0, [], [], [], null);
        var block = new CourseNode(Guid.NewGuid(), article.Id, NodeKind.Block, title, 0, [], [], [], null);
        nodes.AddRange([page, article, block, new CourseNode(Guid.NewGuid(), block.Id, NodeKind.Component, "Text",
            0, [], [], [], Text(text.Text, text.Summary, text.Detail))]);
        return block.Id;
    }
}
