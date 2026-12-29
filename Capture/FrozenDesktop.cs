using System.Windows.Media.Imaging;
using KillerShot.Native;

namespace KillerShot.Capture;

/// <summary>One monitor in physical virtual-desktop coordinates.</summary>
internal sealed record MonitorBounds(IntPtr Handle, Win32.RECT Bounds, bool Primary);

/// <summary>A capturable top-level window and its visible frame, recorded at freeze time.</summary>
internal sealed record WindowBounds(IntPtr Handle, Win32.RECT Bounds)
{
    /// <summary>Whether a window this size is one a person sees. Programs keep helper windows of a few pixels.</summary>
    public static bool Shows(Win32.RECT bounds) => bounds is { Width: >= 16, Height: >= 16 };
}

/// <summary>A visible top-level window recorded at freeze time, with its process and whether it is a
/// captionless popup: a context menu, flyout or tooltip that floats over its app's window. A dialog
/// is an owned window that can take focus, unlike a tool window, menu or tooltip.</summary>
internal sealed record TopWindow(IntPtr Handle, uint ProcessId, Win32.RECT Bounds, bool Popup, IReadOnlyList<IntPtr>? Owners = null, bool Dialog = false);

/// <summary>A copy of the whole virtual desktop taken the moment a capture starts. Region,
/// monitor and all-monitor modes crop from it, so open menus and tooltips stay in the picture
/// and the selection overlay can never appear in the result. The platform side, taking the copy
/// and listing windows and monitors, is in FrozenDesktop.Windows.cs and the Linux app's own file.</summary>
internal sealed partial class FrozenDesktop
{
    public Win32.RECT Bounds { get; }
    public IReadOnlyList<MonitorBounds> Monitors { get; }
    /// <summary>Capturable windows, topmost first, as they were when the desktop was frozen. A window
    /// with dialogs open over it is listed with their frames too, since its capture keeps them.</summary>
    public IReadOnlyList<WindowBounds> Windows { get; }
    /// <summary>Every visible top-level window, topmost first, popups included.</summary>
    public IReadOnlyList<TopWindow> TopWindows { get; }
    private readonly byte[] _pixels;   // BGRA rows, top-down, stride Bounds.Width * 4
    // Each window's own frame, in the same order as Windows, for hit testing.
    private readonly IReadOnlyList<WindowBounds> _frames;

    /// <summary>Whether a window capture brings the dialogs the window has open over it.</summary>
    public bool JoinsDialogs { get; }

    internal FrozenDesktop(Win32.RECT bounds, byte[] pixels, IReadOnlyList<MonitorBounds> monitors, IReadOnlyList<WindowBounds> windows,
        IReadOnlyList<TopWindow>? topWindows = null, bool joinDialogs = true)
    {
        Bounds = bounds;
        _pixels = pixels;
        Monitors = monitors;
        _frames = windows;
        TopWindows = topWindows ?? [];
        JoinsDialogs = joinDialogs;
        Windows = joinDialogs ? windows.Select(w => w with { Bounds = WithDialogs(w) }).ToList() : windows;
    }

    /// <summary>The window's frame joined with the frames of the dialogs it has open over it,
    /// directly or through another dialog.</summary>
    private Win32.RECT WithDialogs(WindowBounds window)
    {
        var r = window.Bounds;
        foreach (var dialog in DialogsOver(window.Handle))
            if (_frames.FirstOrDefault(f => f.Handle == dialog.Handle) is { } frame)
                r = Win32.RECT.Union(r, frame.Bounds);
        return r;
    }

    /// <summary>The same app's dialogs above <paramref name="window"/> in z-order that it owns,
    /// directly or through another dialog, topmost first.</summary>
    public IEnumerable<TopWindow> DialogsOver(IntPtr window)
    {
        var owner = TopWindows.FirstOrDefault(t => t.Handle == window);
        if (owner is null) yield break;
        foreach (var t in TopWindows)
        {
            if (t.Handle == window) yield break;
            if (t.Dialog && t.ProcessId == owner.ProcessId && t.Owners?.Contains(window) == true) yield return t;
        }
    }

    /// <summary>The window a window capture of <paramref name="window"/> takes: for a dialog, while
    /// dialogs join their windows, the outermost capturable window it belongs to, which brings the
    /// dialog with it. Any other window is taken as it is.</summary>
    public IntPtr DialogOwner(IntPtr window)
    {
        if (!JoinsDialogs || TopWindows.FirstOrDefault(t => t.Handle == window) is not { Dialog: true, Owners: { } owners } dialog)
            return window;
        for (int i = owners.Count - 1; i >= 0; i--)
            if (_frames.Any(f => f.Handle == owners[i])
                && TopWindows.FirstOrDefault(t => t.Handle == owners[i]) is { } owner && owner.ProcessId == dialog.ProcessId)
                return owners[i];
        return window;
    }

    /// <summary>The app's own popups that sat over <paramref name="window"/> when the desktop froze: its context
    /// menus, flyouts and tooltips. Window capture reads only the window's surface, so these come from the
    /// frozen desktop instead. Dialogs the window owns count too, directly or through another dialog, since they read as part of it on screen.</summary>
    public IEnumerable<Win32.RECT> PopupsOver(IntPtr window) => KeptOver(window).Select(t => t.Bounds);

    /// <summary>What sits over <paramref name="window"/> that its capture keeps, topmost first: the
    /// same app's popups and the windows it owns. These are the windows <see cref="PopupsOver"/> names.</summary>
    public IEnumerable<TopWindow> KeptOver(IntPtr window) => KeptOver(TopWindows, window);

    /// <summary>The same for any list of windows, topmost first.</summary>
    public static IEnumerable<TopWindow> KeptOver(IReadOnlyList<TopWindow> windows, IntPtr window)
    {
        var owner = windows.FirstOrDefault(t => t.Handle == window);
        if (owner is null) yield break;
        foreach (var t in windows)
        {
            if (t.Handle == window) yield break;
            if (t.ProcessId == owner.ProcessId && (t.Popup || t.Owners?.Contains(window) == true)) yield return t;
        }
    }

    /// <summary>A window as a recording follows it, with the dialogs it had open. Null for one that is not
    /// in <see cref="Windows"/>.</summary>
    public RecordedWindow? Recorded(IntPtr window)
    {
        for (int i = 0; i < _frames.Count; i++)
            if (_frames[i].Handle == window) return Scenes.WindowFeed.Readable(new(window, _frames[i].Bounds, Windows[i].Bounds));
        return null;
    }

    /// <summary>The topmost recorded window whose own frame is under a point, with the dialogs it
    /// keeps, clipped to the desktop.</summary>
    public WindowBounds? WindowAt(Win32.POINT p)
    {
        for (int i = 0; i < _frames.Count; i++)
            if (_frames[i].Bounds.Contains(p))
            {
                var r = Win32.RECT.Intersect(Windows[i].Bounds, Bounds);
                return r.IsEmpty ? null : Windows[i] with { Bounds = r };
            }
        return null;
    }

    public MonitorBounds MonitorAt(Win32.POINT p) =>
        Monitors.FirstOrDefault(m => m.Bounds.Contains(p))
        ?? Monitors.FirstOrDefault(m => m.Primary)
        ?? new MonitorBounds(IntPtr.Zero, Bounds, true);

    /// <summary>Raw BGRA copy of a rectangle in virtual-desktop coordinates, clamped to the desktop.</summary>
    public (byte[] Pixels, Win32.RECT Rect) CopyPixels(Win32.RECT r)
    {
        var c = Win32.RECT.Intersect(r, Bounds);
        if (c.IsEmpty) return (Array.Empty<byte>(), c);
        int srcStride = Bounds.Width * 4, dstStride = c.Width * 4;
        var dst = new byte[(long)dstStride * c.Height];
        for (int row = 0; row < c.Height; row++)
        {
            long src = (long)(c.Top - Bounds.Top + row) * srcStride + (long)(c.Left - Bounds.Left) * 4;
            Buffer.BlockCopy(_pixels, (int)src, dst, row * dstStride, dstStride);
        }
        return (dst, c);
    }

    /// <summary>A frozen 96-DPI bitmap of the rectangle, so WPF never rescales it by monitor DPI.</summary>
    public BitmapSource? Crop(Win32.RECT r)
    {
        var (px, c) = CopyPixels(r);
        return c.IsEmpty ? null : ToBitmap(px, c.Width, c.Height);
    }
}
