using System.Diagnostics;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Storage;
using Goo;
using Goo.Embedding;
using Microsoft.Extensions.Time.Testing;

namespace Enlight.Tests;

// Drives the real workspace with no window, after https://github.com/obselate/goo/blob/main/docs/guides/testing.md.
// The WebView preview is stood in for, so nothing here says what the learner sees.
// Each test stays on one thread, as the headless host requires, so the bodies are not asynchronous.
public abstract class HeadlessEditor : IDisposable
{
    protected readonly string root = Directory.CreateTempSubdirectory("enlight-ui-").FullName;
    protected readonly FakePreview preview = new();
    private protected Launcher? launcher;
    private protected Workspace? workspace;
    protected HeadlessWindowHost? host;

    public virtual void Dispose()
    {
        host?.Dispose();
        launcher?.Dispose();
        Directory.Delete(root, true);
    }

    protected sealed class FakePreview : IPreview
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

    protected sealed class Immediate : IUiDispatcher
    {
        public void Post(Action action) => action();
    }

    protected sealed class NoChoices : IPicker
    {
        public Task<string?> FolderAsync(string title) => Task.FromResult<string?>(null);
        public Task<string?> OpenFileAsync(string title, string label, string extensions, string? folder = null) =>
            Task.FromResult<string?>(null);
        public Task<string?> SaveFileAsync(string title, string suggestedName) => Task.FromResult<string?>(null);
    }

    private protected Desk Desk => launcher!.Desk!;

    protected void Open(int width = 1280, Action<string>? prepare = null)
    {
        var folder = Path.Combine(root, "Induction.enlight");
        Project.Create(folder, Templates.Starter("Induction")).Dispose();
        prepare?.Invoke(folder);
        var clock = new FakeTimeProvider();
        launcher = new Launcher(Path.Combine(root, "device"), new NoChoices(),
            new Reactive.Timers(clock, new Immediate()), clock);
        workspace = new Workspace(launcher, preview);
        launcher.Open(folder);
        host = new HeadlessWindowHost(workspace, width, 800);
        Frame();
    }

    // What the window's timer does, then enough frames for a rebuild to be laid out.
    protected void Frame()
    {
        for (var i = 0; i < 3; i++)
        {
            workspace!.Tick(1);
            host!.RenderFrame();
        }
    }

    protected void Wait(Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            Must(clock.Elapsed < TimeSpan.FromSeconds(5), "Timed out.");
            Thread.Sleep(20);
            Frame();
        }
    }

    protected static void Must(bool holds, string why)
    {
        if (!holds) throw new InvalidOperationException(why);
    }

    protected bool Has(AccessibilityRole role, string name) => host!.Find(role, name) is not null;

    protected void Click(AccessibilityRole role, string name)
    {
        host!.Click(role, name);
        Frame();
    }

    protected void Press(Key key, KeyModifiers modifiers = default)
    {
        host!.Input.KeyPress(key, modifiers);
        host.Input.KeyRelease(key, modifiers);
        Frame();
    }

    // A click ends in the row's text field, so typing replaces what is selected there.
    protected void Replace(AccessibilityRole role, string name, string text)
    {
        Click(role, name);
        Press(Key.A, KeyModifiers.Primary);
        if (text.Length == 0) Press(Key.Backspace);
        else host!.TypeText(text);
        Frame();
    }

    protected CourseNode Lesson => Desk.Pages[0];
    protected CourseNode Block => Desk.Children(Desk.Children(Lesson.Id)[0].Id)[0];
    protected string StoredText() => Desk.FieldsOf(Desk.Children(Block.Id)[0]).Text;

    // Opens the first lesson down to its text component, as a user does, with the keyboard.
    protected void SelectText()
    {
        Click(AccessibilityRole.Button, $"Lesson 1, {Lesson.Title}");
        for (var i = 0; i < 3; i++)
        {
            Press(Key.Right);
            Press(Key.Down);
        }
        Must(Has(AccessibilityRole.TextEditor, "Text"), "The text editor is not shown.");
    }
}
