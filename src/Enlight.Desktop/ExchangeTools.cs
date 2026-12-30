using System.Globalization;
using Enlight.Application;
using Goo;
using Goo.Widgets;

// Translation (Y06) and offline review (Y04).
internal sealed partial class Workspace
{
    private string translateTo = "fr-FR", translationReport = "", reviewer = Environment.UserName, remark = "";

    private void ShowTranslation()
    {
        if (!Tools.Active(DesktopModules.Translation) || !Apply()) return;
        translationReport = "";
        OpenTool(new("Translation", desk =>
        {
            var column = new List<Blob>
            {
                Hint("Texts go out as XLIFF 1.2 for a translator and come back by their place in the course."),
                Hint("To keep the original, choose Save as a new course first and import into the copy."),
                new TextField(translateTo, v => translateTo = v.Trim(), "fr-FR")
                    { Label = "Translate to", AccessibilityName = "Translate to", MaxLength = 20 },
                Buttons("xliff",
                    new ActionButton("Export XLIFF…", () => Run(async () =>
                    {
                        if (await launcher.ChooseSaveAsync("Save the texts", $"{desk.Name} {translateTo}.xlf") is not { } path) return;
                        var (document, count) = Xliff.Export(desk.Course, language, translateTo);
                        File.WriteAllText(path, document);
                        translationReport = $"{count} texts written to {Path.GetFileName(path)}.";
                        Rebuild();
                    }), ButtonVariant.Primary),
                    new ActionButton("Import a translation…", () => Run(async () =>
                    {
                        if (desk.ReadOnly || await launcher.ChooseFileAsync("Choose the translation", "XLIFF", "xlf") is not { } path) return;
                        var (applied, problems) = desk.ImportTranslation(await File.ReadAllTextAsync(path));
                        translationReport = $"{applied} texts translated. {string.Join(" ", problems.Take(8))}";
                        Rebuild();
                    }), ButtonVariant.Outline)),
                Hint("Pictures, sound and video are not translated. Replace them in the copy."),
            };
            if (translationReport.Length > 0) column.Add(new Banner(translationReport, Tone.Info));
            return column;
        }));
    }

    private void ShowExchangeReview()
    {
        if (!Tools.Active(DesktopModules.Comments) || !Apply()) return;
        var about = selected;
        remark = "";
        OpenTool(new("Review comments", desk =>
        {
            var file = desk.Reviews();
            var column = new List<Blob>
            {
                Hint("Comments stay beside the course on this device until you export them. They are never published."),
                new TextField(reviewer, v => reviewer = v, "Your name") { Label = "Your name", AccessibilityName = "Your name", MaxLength = 60 },
                new TextArea(remark, v => remark = v, "Comment")
                    { Label = $"Comment on “{desk.Find(about)?.Title ?? desk.Name}”", AccessibilityName = "Comment" },
                Buttons("comment",
                    new ActionButton("Add the comment", () =>
                    {
                        if (remark.Trim().Length == 0) return;
                        desk.Comment(about, reviewer, remark);
                        remark = "";
                        Rebuild();
                    }, ButtonVariant.Primary),
                    new ActionButton("Approve this revision", () => { desk.Approve(reviewer); Rebuild(); }, ButtonVariant.Outline),
                    new ActionButton("Export…", () => Run(async () =>
                    {
                        if (await launcher.ChooseSaveAsync("Save the review", $"{desk.Name} review.json") is { } path)
                            desk.ExportReview(path);
                    }), ButtonVariant.Outline),
                    new ActionButton("Import…", () => Run(async () =>
                    {
                        if (await launcher.ChooseFileAsync("Choose a review", "Review", "json") is not { } path) return;
                        var (added, problem) = desk.ImportReview(path);
                        launcher.Say(problem ?? $"{added} added.");
                        Rebuild();
                    }), ButtonVariant.Outline)),
            };
            foreach (var approval in file.Approvals.OrderByDescending(a => a.At).Take(5))
                column.Add(Line($"Approved by {approval.Author} at revision {approval.Revision}"
                    + (approval.Revision == desk.Course.Header.Revision ? ", the current one." : ". The course has changed since.")));
            column.Add(Heading($"{file.Comments.Count(c => !c.Resolved)} open comments", 15));
            foreach (var comment in file.Comments.OrderBy(c => c.Resolved).ThenByDescending(c => c.At).Take(100))
            {
                var there = desk.Find(comment.Node) is not null || comment.Node == desk.Course.Header.Id;
                column.Add(Line($"{(comment.Resolved ? "Resolved · " : "")}{comment.Author} on “{comment.Title}”"
                    + $"{(there ? "" : " (removed from the course)")}, revision {comment.Revision}: {comment.Text}"));
                var actions = new List<Blob>
                {
                    new ActionButton(comment.Resolved ? "Reopen" : "Resolve",
                        () => { desk.ResolveComment(comment.Id, !comment.Resolved); Rebuild(); }, ButtonVariant.Outline)
                        { AccessibilityName = $"{(comment.Resolved ? "Reopen" : "Resolve")}: {comment.Text}" },
                };
                if (there && desk.Find(comment.Node) is not null)
                    actions.Add(new ActionButton("Go to it", () => GoTo(comment.Node), ButtonVariant.Ghost));
                else if (!there)
                    actions.Add(new ActionButton("Move to the selected part",
                        () => { desk.MoveComment(comment.Id, about); Rebuild(); }, ButtonVariant.Ghost));
                column.Add(Buttons(comment.Id.ToString(), [.. actions]));
            }
            return column;
        }));
    }
}
