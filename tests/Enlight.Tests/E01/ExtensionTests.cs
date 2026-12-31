using Enlight.Contracts;
using Enlight.Plugin.Abstractions;
using Enlight.Plugin.Hosting;
using Goo;
using System.Text.Json;

namespace Enlight.Tests.E01;

[NotInParallel]
public sealed class ExtensionTests : HeadlessEditor
{
    [Test]
    public void Panels_are_scoped_to_their_own_declared_properties()
    {
        var original = ManifestRules.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "sdk/checklist/manifest.json")));
        var first = original.Contributes[0];
        PluginManifest With(EditorPanel panel) => original with
        {
            Contributes = [first with { Activity = first.Activity! with
            {
                Learner = new() { ["note"] = "text", ["items"] = "texts" }, Panel = panel
            } }]
        };
        var field = new EditorProperty("note", "Note", "Some help", "trim");
        var valid = With(new(1, [field]));
        var result = ManifestRules.Parse(JsonSerializer.SerializeToUtf8Bytes(valid, PluginJson.Default.PluginManifest));
        Must(result.Contributes[0].Activity!.Panel!.Fields[0].Apply("  hello ") == "hello", "Transform the draft.");
        foreach (var invalid in new EditorPanel[] { new(2, [field]), new(1, [field, field]),
            new(1, [field with { Name = "private" }]), new(1, [field with { Transform = "script" }]),
            new(1, [field with { Name = "items" }]) })
            Must(ManifestRules.Problem(With(invalid)) != null, "Reject an unsupported request.");
    }

    [Test]
    public void Local_icons_and_licensed_sources_are_offline_and_safe()
    {
        Open(height: 1800);
        var local = launcher!.Sources;
        Click(AccessibilityRole.Button, "Library");
        Click(AccessibilityRole.Button, "Asset sources");
        Click(AccessibilityRole.Button, "Star");
        var star = local.Read().Single();
        Must(star.Files.Single().MediaType == "image/png", "Keep pixels only.");
        Click(AccessibilityRole.Button, "Preview image Star v1");
        Click(AccessibilityRole.Button, "Add to course Star v1");
        Must(launcher.Desk!.Media.Any(i => i.Asset.Sha256 == star.Files[0].Sha256), "Copy the selected icon.");
        var path = Path.Combine(root, "source.svg");
        File.WriteAllText(path, "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 10 10'><script/></svg>");
        try { local.Add("Sketch", 1, "Designer", "Internal", path); throw new Exception("Accepted script."); }
        catch (InvalidDataException) { }
        Must(local.Read().Length == 1, "Rejected input leaves no revision.");
        File.WriteAllText(path, "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 10 10'><path d='M0 0 H10 V10 Z'/></svg>");
        local.Add("Sketch", 1, "Designer", "Internal", path);
        File.Delete(path);
        Must(local.Read().Single(e => e.Name == "Sketch").License == "Internal", "Preserve usage rights offline.");
    }

    [Test]
    public void Library_modules_switch_independently_and_keep_copies()
    {
        Open(height: 1800);
        var modules = launcher!.Modules;
        var item = launcher.Sources.Add("Check", 1, "Team", "Internal", "Check", true);
        modules.SetBlocked(launcher.Desk, DesktopModules.Sources, true);
        Click(AccessibilityRole.Button, "Library");
        Must(!Has(AccessibilityRole.Button, "Asset sources") &&
             Has(AccessibilityRole.Button, "Shared libraries"), "Only the disabled tab disappears.");
        modules.SetBlocked(launcher.Desk, DesktopModules.Sources, false);
        modules.SetBlocked(launcher.Desk, DesktopModules.Shared, true);
        Click(AccessibilityRole.Button, "Course library");
        Must(!Has(AccessibilityRole.Button, "Shared libraries"), "Disable sharing alone.");
        Click(AccessibilityRole.Button, "Asset sources");
        Must(Has(AccessibilityRole.Button, $"Add to course {item.Display}"), "Re-enabling retains the local copy.");
    }

    [Test]
    public void Shared_revisions_are_immutable_verified_and_pinned()
    {
        Open(height: 1800);
        var desk = launcher!.Desk!;
        var repo = new LibraryShelf(Path.Combine(root, "repo"));
        var pins = launcher.Pins;
        var block = desk.Course.Nodes.First(n => n.Kind == NodeKind.Block);
        var saved = launcher.Templates.Save(desk, block.Id, "Training");
        var initial = repo.Publish(launcher.Templates, saved, 1, "Team", "Internal");
        pins.Pin(repo, initial);
        var second = repo.Publish(launcher.Templates, saved, 2, "Team", "Revised");
        try { repo.Publish(launcher.Templates, saved, 2, "Team", "Conflict"); throw new Exception("Overwrote revision."); }
        catch (IOException) { }
        Must(repo.Read().First().Digest == second.Digest && pins.Read().Single().Digest == initial.Digest,
            "A new revision cannot change a pin.");
        var media = repo.Add("Approved", 1, "Team", "Internal", "Arrow", true);
        var file = Directory.GetFiles(Path.Combine(repo.Folder, media.Key), "*.bin").Single();
        File.WriteAllText(file, "broken");
        try { pins.Pin(repo, media); throw new Exception("Pinned damaged media."); }
        catch (InvalidDataException) { }
        var broken = Directory.CreateDirectory(Path.Combine(repo.Folder, "incomplete"));
        File.WriteAllText(Path.Combine(broken.FullName, "revision.json"), "{}");
        Must(repo.Read().Length == 3 && repo.Unreadable == 1, "Isolate malformed revisions.");
        Directory.Move(repo.Folder, repo.Folder + "-offline");
        var result = pins.Use(desk, pins.Read().Single(), block.Id);
        Must(result.Problem == null && result.Node != block.Id && result.Node != null, "Insert an independent local copy.");
        Click(AccessibilityRole.Button, "Library");
        Click(AccessibilityRole.Button, "Shared libraries");
        Must(Has(AccessibilityRole.Button, "Insert layout Training v1"), "The pinned layout stays available.");
    }
}
