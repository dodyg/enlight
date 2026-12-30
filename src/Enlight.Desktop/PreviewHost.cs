using System.Runtime.InteropServices;

/// <summary>What the workspace asks of the preview window. Tests stand in for it, so they need no WebView.</summary>
internal interface IPreview
{
    /// <summary>0 while starting, 1 when ready, negative when it failed.</summary>
    int Status();
    void Show(string assets, string modules, string code);
    void SetVisible(bool visible);
    void SetPane(int left, int top, int width, int height);
    /// <summary>Moves the preview to its own window or back. True while it is away.</summary>
    bool Detach(bool away);
    bool Detached { get; }
    /// <summary>Gives the preview keyboard focus. A negative result is a failure.</summary>
    int Focus();
}

internal sealed partial class NativePreview : IPreview
{
    [LibraryImport("Enlight.Preview")]
    private static partial int PreviewStatus();
    [LibraryImport("Enlight.Preview", StringMarshalling = StringMarshalling.Utf16)]
    private static partial void ShowCourse(string assets, string modules, string code);
    [LibraryImport("Enlight.Preview")]
    private static partial void ShowPreview(int visible);
    [LibraryImport("Enlight.Preview", EntryPoint = "SetPane")]
    private static partial void Place(int left, int top, int width, int height);
    [LibraryImport("Enlight.Preview")]
    private static partial int DetachPreview(int detach);
    [LibraryImport("Enlight.Preview")]
    private static partial int PreviewDetached();
    [LibraryImport("Enlight.Preview")]
    private static partial int FocusPreview();

    public int Status() => PreviewStatus();
    public void Show(string assets, string modules, string code) => ShowCourse(assets, modules, code);
    public void SetVisible(bool visible) => ShowPreview(visible ? 1 : 0);
    public void SetPane(int left, int top, int width, int height) => Place(left, top, width, height);
    public bool Detach(bool away) => DetachPreview(away ? 1 : 0) != 0;
    public bool Detached => PreviewDetached() != 0;
    public int Focus() => FocusPreview();
}
