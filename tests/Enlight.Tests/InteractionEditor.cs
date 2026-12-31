using System.Text.Json;
using System.Text.Json.Nodes;
using Enlight.Application;
using Enlight.Contracts;
using Goo;

namespace Enlight.Tests;

public abstract class InteractionEditor : HeadlessEditor
{
    protected (JsonObject Course, Guid Id) Author(string module)
    {
        try { return BuildCourse(module); }
        finally
        {
            // Goo must release its window on the same thread before the browser work awaits.
            host?.Dispose();
            host = null;
        }
    }

    private (JsonObject Course, Guid Id) BuildCourse(string module)
    {
        Open(height: 2200);
        SelectText();
        var tool = InteractionTool.For(module)!;
        workspace!.RunCommand(tool.Command);
        Frame();
        Must(Has(AccessibilityRole.TextInput, $"{tool.Noun} 1 {tool.Heading}"), "Editor mounted.");
        var part = Desk.Course.Nodes.Single(n => n.Activity?.ModuleId == module);
        var fields = Desk.FieldsOf(part);
        var items = fields.Sections!;
        if (module == LearnerContract.RevealModule)
        {
            items[0] = items[0] with { Body = "Explain the **answer** here." };
            Desk.Type(Desk.Compose(part, fields).Node!);
            Must(Desk.Flush(), "Markdown saved.");
        }
        if (tool.Pictures || module == LearnerContract.ResourcesModule)
        {
            Must(CourseRules.Check(Desk.Course).Any(f => f.Node == part.Id), "A missing attachment blocks delivery.");
            var preview = LearnerProjection.Create(Desk.Course, placeholders: true);
            Must(preview.Nodes.Single(n => n.Id == part.Id).Activity?.ModuleId == LearnerContract.TextModule,
                "Incomplete attachments show a repair note in preview.");
            if (tool.Pictures)
            {
                var picture = Desk.Import(Warehouse.Media("crossing.png")).Node!.Value;
                for (var i = 0; i < items.Length; i++)
                    items[i] = items[i] with { Picture = picture, Alt = "Crossing " + (i + 1) };
            }
            else
            {
                var path = Path.Combine(root, "worksheet.pdf");
                File.WriteAllText(path, "%PDF-1.4\n%%EOF");
                items[0] = items[0] with { Attachment = Desk.Import(path).Node!.Value };
            }
            Desk.Type(Desk.Compose(part, fields).Node!);
            Must(Desk.Flush() && Desk.Find(part.Id)!.AssetIds.Length == 1, "Own each referenced asset once.");
        }
        if (module == LearnerContract.ResourcesModule)
        {
            var archive = Path.Combine(root, "with-resources.zip");
            Desk.Export(archive);
            var copy = Path.Combine(root, "restored.enlight");
            Enlight.Storage.Project.Restore(archive, copy);
            Must(Directory.EnumerateFiles(copy, "*.pdf", SearchOption.AllDirectories).Any(), "Archive restores the document.");
        }
        Must(!CourseRules.Check(Desk.Course).Any(f => f.Node == part.Id), "Valid interaction.");
        var course = JsonSerializer.SerializeToNode(LearnerProjection.Create(Desk.Course), LearnerJson.Default.LearnerCourse)!.AsObject();
        launcher!.Modules.SetBlocked(Desk, tool.Command, true);
        Must(!launcher.Modules.Tools.Active(tool.Command) && Desk.Find(part.Id) != null, "Disabling the tool preserves content.");
        return (course, part.Id);
    }

    private protected static async Task Resume(L02.Browser browser, JsonObject course)
    {
        var state = await browser.Page.EvaluateAsync<string>("""
            async source => {
                const codec = await import('./dist/delivery/codec.js');
                const saved = codec.encode(window.player.session.snapshot());
                return JSON.stringify(codec.decode(saved, JSON.parse(source)));
            }
            """, course.ToJsonString());
        await browser.Start(course, JsonNode.Parse(state));
    }
}
