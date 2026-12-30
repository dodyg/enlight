using Goo;

/// <summary>
/// The course preview drawn by Starling into an ordinary Goo element, docked or in a window of its own. The
/// learner's session lives in the one browser page, so moving it loses nothing. Used from the UI thread.
/// </summary>
internal sealed class StarlingPreview : IPreview, IDisposable
{
    private readonly CourseBrowser browser = new(Path.Combine(AppContext.BaseDirectory, "player"));
    private readonly ImageSource blank = new(1, 1, new byte[4]);
    private readonly DynamicImageSource picture;
    private readonly ElementHandle docked = new(), detached = new();
    private Window? away;
    private (int, int, double) size;
    private int pinned;
    private double shrink = 1;

    /// <summary>Lays the page out this many pixels wide whatever room it has, drawn to fit.</summary>
    public void Pin(int width) => pinned = width;

    public StarlingPreview()
    {
        picture = new DynamicImageSource(blank, false);
        browser.Frame += (width, height, pixels) =>
            Goo.Application.Post(() => { if (!picture.IsDisposed) picture.Publish(width, height, pixels); });
        browser.Picked += id => Goo.Application.Post(() => Picked?.Invoke(id));
    }

    public event Action<Guid>? Picked;
    public event Action<bool>? Left;
    /// <summary>What the engine reported when <see cref="Status"/> is negative.</summary>
    public string Problem => browser.Problem;

    public int Status() => browser.Status;
    public void Show(string assets, string modules, string code) => browser.Show(assets, modules, code);
    public void Mark(string code) => browser.Mark(code);
    public Blob Surface() => Element(docked);
    public bool Detached => away is not null;

    public void Fit(double scale)
    {
        var shown = away is null ? docked : detached;
        if (!shown.IsMounted) return;
        var box = shown.BorderBox;
        shrink = pinned > 0 && box.Width > 0 ? pinned / box.Width : 1;
        var next = ((int)Math.Round(box.Width * shrink), (int)Math.Round(box.Height * shrink),
            (away?.PixelScale ?? scale) / shrink);
        if (next.Item1 < 1 || next.Item2 < 1 || next == size) return;
        size = next;
        browser.Resize(next.Item1, next.Item2, next.Item3);
    }

    public bool Detach(bool to)
    {
        if (!to)
        {
            var closing = away;
            away = null;
            closing?.Close();
        }
        else if (away is null)
        {
            var window = new Window
            {
                Title = "Enlight preview", Icon = Workspace.AppIcon, Root = new Away(this),
                Size = new LayoutSize(960, 720),
            };
            // Its own title bar docks it again.
            window.OnClosing = () =>
            {
                if (away == window) away = null;
                return true;
            };
            away = window;
            window.Open();
            window.Show(true);
        }
        return Detached;
    }

    /// <summary>Closes the detached window as its title bar would. For the probe.</summary>
    public void CloseAway() => away?.RequestClose();

    public int Focus()
    {
        var shown = away is null ? docked : detached;
        if (!shown.IsMounted) return -1;
        away?.RequestActivation();
        shown.Focus();
        return 0;
    }

    private Blob Element(ElementHandle handle) => new Column(
        new Image(picture, ContentFit.Fill) { FlexBasis = 0, FlexGrow = 1, MinWidth = 0, MinHeight = 0 })
    {
        Handle = handle, FlexBasis = 0, FlexGrow = 1, MinWidth = 0, MinHeight = 0, Focusable = true,
        AccessibilityName = "Course preview. F6 returns to the outline.", AccessibilityRole = AccessibilityRole.Group,
        OnFocus = _ => browser.Focus(true),
        OnBlur = _ => browser.Focus(false),
        OnPointerMove = e => browser.Move(e.Position.X * shrink, e.Position.Y * shrink),
        OnPointerDown = e =>
        {
            if (e.Button != PointerButton.Primary) return;
            handle.Focus();
            e.Capture();
            browser.Down(e.Position.X * shrink, e.Position.Y * shrink, e.Modifiers.HasShift, e.Modifiers.HasPrimary);
        },
        OnPointerUp = e =>
        {
            if (e.Button != PointerButton.Primary) return;
            browser.Up(e.Position.X * shrink, e.Position.Y * shrink, e.Modifiers.HasShift, e.Modifiers.HasPrimary);
        },
        // Platform wheel movement is in notches, upward positive.
        OnWheel = e =>
        {
            browser.Wheel(e.Position.X * shrink, e.Position.Y * shrink, e.Delta.X * 80, -e.Delta.Y * 80);
            e.StopPropagation();
        },
        OnKeyDown = Press,
    };

    private bool Press(KeyEvent e)
    {
        if (e.Key is Goo.Key.F6 or Goo.Key.F1)
        {
            Left?.Invoke(e.Key == Goo.Key.F1);
            return true;
        }
        var shift = e.Modifiers.HasShift;
        var name = e.Key switch
        {
            Goo.Key.Tab => "Tab", Goo.Key.Enter or Goo.Key.KeypadEnter => "Enter", Goo.Key.Space => " ",
            Goo.Key.Escape => "Escape", Goo.Key.Backspace => "Backspace", Goo.Key.Delete => "Delete",
            Goo.Key.Left => "ArrowLeft", Goo.Key.Right => "ArrowRight", Goo.Key.Up => "ArrowUp",
            Goo.Key.Down => "ArrowDown", Goo.Key.Home => "Home", Goo.Key.End => "End",
            Goo.Key.PageUp => "PageUp", Goo.Key.PageDown => "PageDown",
            Goo.Key.Period => ".", Goo.Key.Comma => ",", Goo.Key.Minus => "-",
            >= Goo.Key.A and <= Goo.Key.Z => ((char)((shift ? 'A' : 'a') + (e.Key - Goo.Key.A))).ToString(),
            >= Goo.Key.Number0 and <= Goo.Key.Number9 => ((char)('0' + (e.Key - Goo.Key.Number0))).ToString(),
            _ => null,
        };
        if (name is null) return false;
        browser.Press(name, shift, e.Modifiers.HasPrimary, e.Modifiers.HasAlt);
        return true;
    }

    public void Dispose()
    {
        Detach(false);
        browser.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(5));
        picture.Dispose();
        blank.Dispose();
    }

    private sealed class Away(StarlingPreview preview) : Cell
    {
        protected override Blob Build() => preview.Element(preview.detached);
    }
}
