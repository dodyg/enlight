using Goo;

/// <summary>What the workspace asks of the preview. Tests stand in for it, so they need no browser engine.</summary>
internal interface IPreview
{
    /// <summary>0 while starting, 1 when ready, negative when it failed.</summary>
    int Status();
    void Show(string assets, string modules, string code);
    /// <summary>Outlines a part and asks what was clicked. See <see cref="CourseBrowser.Mark"/>.</summary>
    void Mark(string code);
    /// <summary>The ID of a part clicked in the preview.</summary>
    event Action<Guid>? Picked;
    /// <summary>A key in the preview asked to go back to the editor; true when it asked for help.</summary>
    event Action<bool>? Left;
    /// <summary>The preview where it is docked, filling the space it is given.</summary>
    Blob Surface();
    /// <summary>Lays the page out at this width, drawn to fit the space it has.</summary>
    void Pin(int width) { }
    /// <summary>Keeps the page the size of where it is shown.</summary>
    void Fit(double scale);
    /// <summary>Moves the preview to its own window or back. True while it is away.</summary>
    bool Detach(bool away);
    bool Detached { get; }
    /// <summary>Gives the preview keyboard focus. A negative result is a failure.</summary>
    int Focus();
}
