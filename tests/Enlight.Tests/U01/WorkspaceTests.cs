using System.Diagnostics;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Storage;
using Goo;
using Goo.Embedding;
using Microsoft.Extensions.Time.Testing;

namespace Enlight.Tests.U01;

// Drives the real workspace with no window, after https://github.com/obselate/goo/blob/main/docs/guides/testing.md.
// The WebView preview is stood in for, so nothing here says what the learner sees.
// Each test stays on one thread, as the headless host requires, so the bodies are not asynchronous.
[NotInParallel]
public sealed class WorkspaceTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("enlight-ui-").FullName;
    private readonly FakePreview preview = new();
    private Launcher? launcher;
    private Workspace? workspace;
    private HeadlessWindowHost? host;

    public void Dispose()
    {
        host?.Dispose();
        launcher?.Dispose();
        Directory.Delete(root, true);
    }

    private sealed class FakePreview : IPreview
    {
        public bool Visible { get; private set; }
        public bool Detached { get; private set; }
        public int Status() => 1;
        public void Show(string assets, string modules, string code) { }
        public void SetVisible(bool visible) => Visible = visible;
        public void SetPane(int left, int top, int width, int height) { }
        public bool Detach(bool away) => Detached = away;
        public int Focus() => 0;
    }

    private sealed class Immediate : IUiDispatcher
    {
        public void Post(Action action) => action();
    }

    private sealed class NoChoices : IPicker
    {
        public Task<string?> FolderAsync(string title) => Task.FromResult<string?>(null);
        public Task<string?> OpenFileAsync(string title, string label, string extensions, string? folder = null) =>
            Task.FromResult<string?>(null);
        public Task<string?> SaveFileAsync(string title, string suggestedName) => Task.FromResult<string?>(null);
    }

    private Desk Desk => launcher!.Desk!;

    private void Open(int width = 1280)
    {
        var folder = Path.Combine(root, "Induction.enlight");
        Project.Create(folder, Templates.Starter("Induction")).Dispose();
        var clock = new FakeTimeProvider();
        launcher = new Launcher(Path.Combine(root, "device"), new NoChoices(),
            new Reactive.Timers(clock, new Immediate()), clock);
        workspace = new Workspace(launcher, preview);
        launcher.Open(folder);
        host = new HeadlessWindowHost(workspace, width, 800);
        Frame();
    }

    // What the window's timer does, then enough frames for a rebuild to be laid out.
    private void Frame()
    {
        for (var i = 0; i < 3; i++)
        {
            workspace!.Tick(1);
            host!.RenderFrame();
        }
    }

    private void Wait(Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            Must(clock.Elapsed < TimeSpan.FromSeconds(5), "Timed out.");
            Thread.Sleep(20);
            Frame();
        }
    }

    private static void Must(bool holds, string why)
    {
        if (!holds) throw new InvalidOperationException(why);
    }

    private bool Has(AccessibilityRole role, string name) => host!.Find(role, name) is not null;

    private void Click(AccessibilityRole role, string name)
    {
        host!.Click(role, name);
        Frame();
    }

    private void Press(Key key, KeyModifiers modifiers = default)
    {
        host!.Input.KeyPress(key, modifiers);
        host.Input.KeyRelease(key, modifiers);
        Frame();
    }

    // A click ends in the row's text field, so typing replaces what is selected there.
    private void Replace(AccessibilityRole role, string name, string text)
    {
        Click(role, name);
        Press(Key.A, KeyModifiers.Primary);
        if (text.Length == 0) Press(Key.Backspace);
        else host!.TypeText(text);
        Frame();
    }

    private CourseNode Lesson => Desk.Pages[0];
    private CourseNode Block => Desk.Children(Desk.Children(Lesson.Id)[0].Id)[0];
    private string StoredText() => Desk.FieldsOf(Desk.Children(Block.Id)[0]).Text;

    // Opens the first lesson down to its text component, as a user does, with the keyboard.
    private void SelectText()
    {
        Click(AccessibilityRole.Button, $"Lesson 1, {Lesson.Title}");
        for (var i = 0; i < 3; i++)
        {
            Press(Key.Right);
            Press(Key.Down);
        }
        Must(Has(AccessibilityRole.TextEditor, "Text"), "The text editor is not shown.");
    }

    [Test]
    public void Modes_hide_panes_and_keep_the_editor()
    {
        Open();
        SelectText();
        var title = Lesson.Title;
        Must(preview.Visible, "Split shows the preview.");

        Click(AccessibilityRole.Button, "Focus");
        Must(!preview.Visible && !Has(AccessibilityRole.Button, $"Lesson 1, {title}"), "Focus shows the editor alone.");
        Press(Key.Escape);
        Must(preview.Visible && Has(AccessibilityRole.Button, $"Lesson 1, {title}"), "Escape returns from Focus.");

        Click(AccessibilityRole.Button, "Preview");
        Must(preview.Visible && !Has(AccessibilityRole.TextEditor, "Text"), "Preview shows the learner view alone.");
        Click(AccessibilityRole.Button, "Back to editing");
        Must(Has(AccessibilityRole.TextEditor, "Text"), "The same item is still being edited.");

        Click(AccessibilityRole.Button, "Edit");
        Must(!preview.Visible && Has(AccessibilityRole.TextEditor, "Text"), "Edit hides the preview.");
    }

    [Test]
    public void Typing_is_kept_without_apply_and_is_one_undo_step()
    {
        Open();
        SelectText();
        var before = StoredText();

        Replace(AccessibilityRole.TextEditor, "Text", "Wear the vest.");
        Must(!Has(AccessibilityRole.Button, "Apply changes"), "There is no Apply step.");
        Wait(() => StoredText() == "Wear the vest.");

        Click(AccessibilityRole.Button, "Undo");
        Must(StoredText() == before, "One undo takes back the burst of typing.");
    }

    [Test]
    public void An_invalid_title_stays_in_the_editor_until_discarded()
    {
        Open();
        var title = Lesson.Title;
        Click(AccessibilityRole.Button, $"Lesson 1, {title}");

        Replace(AccessibilityRole.TextInput, "Lesson title", "");
        Must(Has(AccessibilityRole.Button, "Discard invalid edit"), "The problem is offered for discarding.");
        Click(AccessibilityRole.Button, $"Lesson 2, {Desk.Pages[1].Title}");
        Must(Has(AccessibilityRole.Button, "Discard invalid edit"), "The selection stays until it is corrected.");

        Click(AccessibilityRole.Button, "Discard invalid edit");
        Must(!Has(AccessibilityRole.Button, "Discard invalid edit") && Lesson.Title == title, "The title is restored.");
    }

    [Test]
    public void Add_content_inserts_at_the_selection()
    {
        Open();
        SelectText();
        var count = Desk.Children(Block.Id).Length;

        Click(AccessibilityRole.Button, "Add content");
        Click(AccessibilityRole.MenuItem, "Insert question");

        var children = Desk.Children(Block.Id);
        Must(children.Length == count + 1 && children[1].Activity?.ModuleId == Templates.QuizModule,
            "A question follows the selected text.");
    }

    [Test]
    public void The_outline_menu_opens_by_keyboard_and_duplicates()
    {
        Open();
        var count = Desk.Pages.Length;
        Click(AccessibilityRole.Button, $"Lesson 1, {Lesson.Title}");

        Press(Key.F10, KeyModifiers.Shift);
        Click(AccessibilityRole.MenuItem, "Duplicate");

        Must(Desk.Pages.Length == count + 1, "The lesson was duplicated.");
    }

    [Test]
    public void Properties_and_completion_rules_start_closed()
    {
        Open();
        SelectText();
        Must(!Has(AccessibilityRole.TextInput, "Disclosure heading"), "Properties start closed.");

        Click(AccessibilityRole.Button, "Properties");
        Must(Has(AccessibilityRole.TextInput, "Disclosure heading"), "Properties open.");
        Click(AccessibilityRole.Button, "Completion rules");
        Must(Has(AccessibilityRole.Checkbox, "Required to complete"), "Completion rules open.");
    }

    [Test]
    public void A_narrow_window_shows_the_outline_for_a_moment()
    {
        Open(width: 860);
        var row = $"Lesson 1, {Lesson.Title}";
        Must(preview.Visible && !Has(AccessibilityRole.Button, row), "The outline gives way first.");

        Click(AccessibilityRole.Button, "Show outline");
        Must(preview.Visible && Has(AccessibilityRole.Button, row), "The preview stays beside the outline.");
        Click(AccessibilityRole.Button, row);
        Must(!Has(AccessibilityRole.Button, row) && Has(AccessibilityRole.TextInput, "Lesson title"),
            "Choosing a row returns to the editor.");
    }

    [Test]
    public void The_preview_detaches_and_docks()
    {
        Open();
        Click(AccessibilityRole.Button, "Detach preview");
        Must(preview.Detached && preview.Visible, "The preview is away and still shown.");

        Click(AccessibilityRole.Button, "Dock preview");
        Must(!preview.Detached && preview.Visible, "The preview is back.");

        Click(AccessibilityRole.Button, "Detach preview");
        Click(AccessibilityRole.Button, "Preview");
        Must(!preview.Detached, "Testing at full width docks the preview.");
    }
}
