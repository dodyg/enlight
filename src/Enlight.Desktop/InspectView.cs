using Enlight.Plugin.Abstractions;
using Enlight.Publishing;
using Goo;
using Goo.Widgets;

// Package inspection (QA04), shown on the Publish page.
internal sealed partial class Workspace
{
    private (string Path, InspectionItem[] Items)? inspected;

    internal InspectionItem[]? Inspected => inspected?.Items;

    internal void InspectPackage(string path, long? maxBytes)
    {
        inspected = (path, PackageInspection.Inspect(path, maxBytes));
        Rebuild();
    }

    private void Inspection(List<Blob> column, TargetPreset preset)
    {
        if (!Tools.Active(DesktopModules.Inspection)) return;
        column.Add(Heading("Inspect a package", 15));
        column.Add(Hint("Reads a ZIP back and says what an LMS would find. It runs nothing."));
        column.Add(Buttons("inspect", new ActionButton("Choose a ZIP…", () => Run(async () =>
        {
            if (await launcher.ChooseFileAsync("Choose a package", "ZIP package", "zip") is { } path)
                InspectPackage(path, preset.MaxBytes);
        }), ButtonVariant.Outline)));
        if (inspected is not { } result) return;
        column.Add(Line(result.Path));
        var problems = result.Items.Count(i => i.Severity != FindingSeverity.Information);
        column.Add(Heading(problems == 0 ? "Nothing wrong found" : $"{problems} to look at", 14));
        for (var i = 0; i < result.Items.Length; i++)
        {
            var item = result.Items[i];
            column.Add(item.Severity == FindingSeverity.Information ? new Text(item.Message) { FontSize = 13, Key = $"inspect-{i}" }
                : new Banner(item.Message, Tone.Warning) { Key = $"inspect-{i}" });
        }
    }
}
