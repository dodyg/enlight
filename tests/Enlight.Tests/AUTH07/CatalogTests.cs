using Enlight.Application;
using Enlight.Storage;
using Goo;

namespace Enlight.Tests.AUTH07;

[NotInParallel]
public sealed class CatalogTests : HeadlessEditor
{
    [Test]
    public void Courses_are_listed_noted_and_found_without_being_changed()
    {
        var shelf = Path.Combine(root, "shelf");
        var other = Path.Combine(shelf, "Forklifts.enlight");
        Project.Create(other, Templates.Blank("Forklifts")).Dispose();
        var database = File.ReadAllBytes(Path.Combine(other, "project.sqlite"));

        Open(height: 2400);
        var catalog = launcher!.Catalog;
        Must(catalog.Entries.Single().Title == "Induction", "An opened course is listed.");
        Must(catalog.Add(shelf) == 1, "And those in a folder.");
        var forklifts = catalog.Entries.Single(e => e.Title == "Forklifts");
        catalog.Note(forklifts with { Owner = "Sam", Tags = ["vehicles"], ReviewBy = "1969-07-01" });
        Must(catalog.Overdue(catalog.Entries.Single(e => e.Title == "Forklifts")), "Past its date.");
        Must(File.ReadAllBytes(Path.Combine(other, "project.sqlite")).SequenceEqual(database), "The course is untouched.");

        launcher.Close();
        Frame();
        Click(AccessibilityRole.Button, "Course catalog");
        Click(AccessibilityRole.Button, "Show Overdue courses");
        Must(Has(AccessibilityRole.Button, "Open course Forklifts") && !Has(AccessibilityRole.Button, "Open course Induction"), "Only the overdue one.");
        Click(AccessibilityRole.Button, "Notes on Forklifts");
        Replace(AccessibilityRole.TextInput, "Language of Forklifts", "ar");
        Click(AccessibilityRole.Button, "Mark Forklifts Published");
        Must(new CourseCatalog(Path.Combine(root, "device"), TimeProvider.System).Entries.Single(e => e.Title == "Forklifts")
            is { Language: "ar", Status: "Published", Owner: "Sam" }, "The notes are kept.");

        Directory.Move(other, other + ".away");
        Click(AccessibilityRole.Button, "Read the courses again");
        Click(AccessibilityRole.Button, "Show Missing courses");
        Must(Has(AccessibilityRole.Button, "Open course Forklifts"), "A moved course is shown as missing.");
        Directory.Move(other + ".away", other);
        Click(AccessibilityRole.Button, "Read the courses again");
        Click(AccessibilityRole.Button, "Show All courses");
        Click(AccessibilityRole.Button, "Open course Forklifts");
        Must(launcher.Desk?.Name == "Forklifts", "Opened from the catalog.");
    }
}
