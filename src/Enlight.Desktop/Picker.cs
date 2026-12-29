// IPicker and WindowPicker are from Larik's Desk.cs and WorkspaceWindow.cs (MIT, see third-party/Larik/LICENSE).
using Enlight.Application;
using Goo;

/// <summary>The choosers of the machine, so that window actions can be exercised without one.</summary>
internal interface IPicker
{
    Task<string?> FolderAsync(string title);

    Task<string?> OpenFileAsync(string title, string label, string extensions, string? folder = null);

    Task<string?> SaveFileAsync(string title, string suggestedName);
}

internal sealed class WindowPicker : IPicker
{
    public Window? Window { get; set; }

    public Task<string?> FolderAsync(string title) =>
        ChooseAsync(FileDialogKind.Folder, new FileDialogOptions(title, "", false, [], ""));

    public Task<string?> OpenFileAsync(string title, string label, string extensions, string? folder = null) => ChooseAsync(
        FileDialogKind.OpenFile, new FileDialogOptions(title, folder ?? "", false, [new FileDialogFilter(label, extensions)], ""));

    public Task<string?> SaveFileAsync(string title, string suggestedName) =>
        ChooseAsync(FileDialogKind.SaveFile, new FileDialogOptions(title, "", false, [], suggestedName));

    private async Task<string?> ChooseAsync(FileDialogKind kind, FileDialogOptions options)
    {
        if (Window is not { } window)
        {
            return null;
        }

        var picked = await window.ShowFileDialogAsync(kind, options, default);
        return picked is [var first, ..] ? first.LocalPath : null;
    }
}

/// <summary>Runs an action on the thread of the window.</summary>
internal sealed class GooDispatcher : IUiDispatcher
{
    public void Post(Action action) => Goo.Application.Post(action);
}
