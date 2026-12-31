using Enlight.Contracts;
using static Enlight.Contracts.LearnerContract;

internal sealed record InteractionTool(string Module, string Title, string Noun, string Heading, string Body,
    string Instructions, AccordionSection[] Initial, bool Pictures = false, string? Extra = null)
{
    public string Command => Module.Replace("org.enlight.", "org.enlight.editor.", StringComparison.Ordinal);

    public static readonly InteractionTool[] All =
    [
        new(ComparisonModule, "Before and after", "Image", "label", "description",
            "Choose two aligned pictures. Learners move the divider to compare them, or read both descriptions.",
            [new("Before", ""), new("After", "")], true),
        new(ResourcesModule, "Downloadable resources", "File", "title", "instructions",
            "Attach a PDF, Word, Excel, PowerPoint or text file to each entry. Completion records download requests.",
            [new("Worksheet", "")]),
        new(ChecklistModule, "Interactive checklist", "Task", "name", "instructions",
            "Learners check each task. Checking all tasks completes the activity.", [new("First task", ""), new("Second task", "")]),
        new(RevealModule, "Reveal cards", "Card", "prompt", "answer",
            "Each card opens independently. Reveal every answer to finish.", [new("What would you do?", "Explain the answer here.")]),
        new(DiagramModule, "Interactive diagram", "Node", "label", "explanation",
            "Enter the labels of connected nodes, one per line. Each arrow leads to a related explanation.",
            [new("Input", "") { Connections = "Process" }, new("Process", "") { Connections = "Output" }, new("Output", "")],
            Extra: "connections"),
        new(ZonesModule, "Drag and drop zones", "Item", "label", "hint",
            "Give each item its correct zone. Repeat a zone name to group items. Learners can drag or choose a destination.",
            [new("Helmet", "") { Zone = "Wear" }, new("Hammer", "") { Zone = "Carry" }], Extra: "zone"),
        new(SequenceModule, "Image sequencing", "Step", "caption", "hint",
            "Arrange pictures in the correct order here. Learners get a mixed sequence and can retry.",
            [new("First action", ""), new("Second action", "")], true),
        new(ChartModule, "Interactive data chart", "Point", "label", "annotation",
            "Enter a number for each bar. Learners can explore annotations or use the data table.",
            [new("A", "") { Value = "20" }, new("B", "") { Value = "40" }], Extra: "value")
    ];

    public static InteractionTool? For(string? module) => All.FirstOrDefault(t => t.Module == module);
    public static InteractionTool? FromCommand(string id) => All.FirstOrDefault(t => t.Command == id);
}
