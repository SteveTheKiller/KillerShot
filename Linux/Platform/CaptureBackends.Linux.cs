using System.Windows.Media.Imaging;
using KillerShot.Native;

namespace KillerShot.Capture;

// Linux's capture types the shared files name. X11 reads the screen straight from the server
// (X11.Linux.cs). A Wayland desktop is recorded from the stream its portal shares (ScreenCast.Linux.cs).

internal static class CaptureBackends
{
    internal const string NotYet = "Screen capture is not in the Linux app yet.";
}

/// <summary>Reads a rectangle of the X screen for each recorded frame.</summary>
internal sealed class ScreenGrabber : IFrameGrabber
{
    private readonly Win32.RECT _rect;
    private readonly bool _cursor;
    private readonly ScreenCastStream? _stream;   // Wayland: the portal's screen stream

    public ScreenGrabber(Win32.RECT rect, bool includeCursor)
    {
        _rect = rect;
        _cursor = includeCursor;
        if (DesktopSession.IsWayland) _stream = ScreenCastStream.Open(rect, includeCursor);
    }

    public int Width => _stream?.Width ?? _rect.Width;
    public int Height => _stream?.Height ?? _rect.Height;
    public bool Grab(byte[] bgra) => SelectorCover.Fill(_rect, bgra) || (_stream?.Grab(bgra) ?? X11.GrabInto(_rect, _cursor, bgra));
    public void Dispose() => _stream?.Dispose();
}

/// <summary>
/// While a capture is being picked, its shade lies over every monitor, and no Linux desktop can keep a window out of a
/// picture. Whatever reads the screen gets the desktop as it was just before instead, so a scene, the camera and a
/// recording stand still for that long and never go dark.
/// </summary>
internal static class SelectorCover
{
    /// <summary>How long a desktop can take to fade a closed window out, in milliseconds.</summary>
    private const int Fades = 400;
    private static FrozenDesktop? _before;

    internal static void Up(FrozenDesktop before) => Volatile.Write(ref _before, before);

    /// <summary>The selector has closed. One that opened since keeps its own desktop.</summary>
    internal static void Down(FrozenDesktop before) =>
        Task.Delay(Fades).ContinueWith(_ => Interlocked.CompareExchange(ref _before, null, before), TaskScheduler.Default);

    /// <summary>False while nothing covers the screen, and it can be read itself.</summary>
    internal static bool Fill(Win32.RECT place, byte[] bgra)
    {
        if (Volatile.Read(ref _before) is not { } before) return false;
        before.CopyTo(place, bgra);
        return true;
    }
}

/// <summary>Windows' per-monitor duplication path; X11 has one screen to read, so recording always uses ScreenGrabber.</summary>
internal sealed class MonitorGrabber : IFrameGrabber
{
    private MonitorGrabber() { }
    public static MonitorGrabber? TryCreate(Win32.RECT rect, bool includeCursor) => null;
    public int Width => 0;
    public int Height => 0;
    public bool Grab(byte[] bgra) => false;
    public void Dispose() { }
}

/// <summary>
/// Window capture on Linux is the window's frame cut from the frozen desktop while nothing covers it.
/// Something over it stays out as on Windows: under X11 a compositor keeps every window's own picture.
/// Without one, X11 has nothing to show of a covered window, and Wayland shows a program no other
/// window at all. Both count as the normal path here, so the Windows fallback warning never shows.
/// </summary>
internal static class WindowCapture
{
    public static bool IsSupported => false;

    /// <summary>The window itself, or zero for none or one of KillerShot's own windows.</summary>
    public static IntPtr CapturableRoot(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || DesktopSession.IsWayland) return IntPtr.Zero;
        return X11.ProcessId(hwnd) == (uint)Environment.ProcessId ? IntPtr.Zero : hwnd;
    }

    /// <summary>The window's frame in desktop pixels, or null when it is closed or hidden.</summary>
    public static Win32.RECT? FrameBounds(IntPtr hwnd) => DesktopSession.IsWayland ? null : X11.FrameOf(hwnd);

    public static Task<(BitmapSource? Bitmap, bool UsedGraphicsCapture)> CaptureAsync(IntPtr hwnd, FrozenDesktop frozen, int timeoutMs = 1500, bool? includeCursor = null)
    {
        var taken = Take(hwnd, frozen, includeCursor ?? Services.CaptureSettings.IncludeCursor);
        return Task.FromResult<(BitmapSource?, bool)>((taken is { Rect.IsEmpty: false } t ? FrozenDesktop.ToBitmap(t.Pixels, t.Rect.Width, t.Rect.Height) : null, true));
    }

    /// <summary>The window's picture and its place on the desktop, or null when it wasn't there as the desktop froze.</summary>
    internal static (byte[] Pixels, Win32.RECT Rect)? Take(IntPtr hwnd, FrozenDesktop frozen, bool cursor)
    {
        if (frozen.Windows.FirstOrDefault(w => w.Handle == hwnd)?.Bounds is not { } joined
            || frozen.TopWindows.FirstOrDefault(t => t.Handle == hwnd) is not { } window) return null;
        // What belongs to it: its menus, and its dialogs when they are captured with their window.
        var kept = frozen.KeptOver(hwnd).Where(t => frozen.JoinsDialogs || !t.Dialog).ToList();
        // Everything else above it. A compositor can have a window of its own over the whole screen, which says nothing of itself.
        var over = frozen.TopWindows.TakeWhile(t => t.Handle != hwnd)
            .Where(t => !kept.Contains(t) && !(t is { Popup: true, ProcessId: 0 } && Within(frozen.Bounds, t.Bounds)))
            .Select(t => t.Bounds).Where(r => !Win32.RECT.Intersect(r, joined).IsEmpty).ToList();
        if (over.Count == 0 && Within(joined, frozen.Bounds) || !X11.KeepsPictures || Own(window, frozen, over, cursor) is not { } own) return frozen.CopyPixels(joined);

        // Bottom first. A menu has usually closed by now, so it comes from the desktop's picture unless something covers it, and is
        // cut to the windows it was over.
        var place = own.Rect;
        List<(byte[] Pixels, Win32.RECT Rect)> layers = [own];
        foreach (var t in Enumerable.Reverse(kept))
        {
            bool covered = over.Any(r => !Win32.RECT.Intersect(r, t.Bounds).IsEmpty);
            var layer = (t.Dialog || covered) && Own(t, frozen, over, cursor) is { } whole ? whole : frozen.CopyPixels(t.Bounds);
            if (t.Dialog) place = Win32.RECT.Union(place, layer.Rect);
            layers.Add(layer);
        }
        var picture = new byte[place.Width * place.Height * 4];
        for (int i = 3; i < picture.Length; i += 4) picture[i] = 0xFF;
        Lay(picture, place, frozen.CopyPixels(place));
        foreach (var layer in layers) Lay(picture, place, layer);
        return (picture, place);
    }

    /// <summary>What the compositor keeps of one window, or null when it is gone, minimized or hidden by now.</summary>
    private static (byte[] Pixels, Win32.RECT Rect)? Own(TopWindow window, FrozenDesktop frozen, List<Win32.RECT> over, bool cursor)
    {
        byte[] pixels = [];
        if (X11.GrabWindow(window.Handle, cursor, out var place, (w, h) => pixels = new byte[w * h * 4]) != X11.WindowRead.Read || place is not { } at) return null;
        // KWin leaves its title bar out of the window's picture, so that comes from the desktop's, unless something is over it there.
        if (at.Equals(window.Bounds) || !Within(at, window.Bounds) || !Within(window.Bounds, frozen.Bounds)
            || !over.All(r => Within(Win32.RECT.Intersect(r, window.Bounds), at))) return (pixels, at);
        var whole = frozen.CopyPixels(window.Bounds);
        Lay(whole.Pixels, whole.Rect, (pixels, at));
        return whole;
    }

    private static bool Within(Win32.RECT inner, Win32.RECT outer) => inner.IsEmpty || Win32.RECT.Union(inner, outer).Equals(outer);

    /// <summary>Lays a picture over another where they meet. A window's clear corners show what is under them.</summary>
    private static void Lay(byte[] onto, Win32.RECT place, (byte[] Pixels, Win32.RECT Rect) layer)
    {
        var both = Win32.RECT.Intersect(place, layer.Rect);
        for (int y = both.Top; y < both.Bottom; y++)
        {
            int to = ((y - place.Top) * place.Width + both.Left - place.Left) * 4, from = ((y - layer.Rect.Top) * layer.Rect.Width + both.Left - layer.Rect.Left) * 4;
            for (int end = from + both.Width * 4; from < end; from += 4, to += 4)
            {
                int clear = 255 - layer.Pixels[from + 3];
                for (int c = 0; c < 3; c++) onto[to + c] = (byte)Math.Min(255, layer.Pixels[from + c] + (onto[to + c] * clear + 127) / 255);
            }
        }
    }
}
