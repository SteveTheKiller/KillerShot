using System.Windows.Media.Imaging;
using KillerShot.Native;

namespace KillerShot.Capture;

// Linux's capture types the shared files name. X11 reads the screen straight from the server
// (X11.Linux.cs). Recording a Wayland desktop needs a PipeWire stream from the portal, which is not
// in yet, so a Wayland recording says so instead of returning empty frames.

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
    public bool Grab(byte[] bgra) => _stream?.Grab(bgra) ?? X11.GrabInto(_rect, _cursor, bgra);
    public void Dispose() => _stream?.Dispose();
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
/// Window capture on Linux is the window's frame cut from the frozen desktop, as on Windows when
/// graphics capture is unavailable. X11 keeps no picture of a covered window without a compositor,
/// and Wayland shows a program no other window at all, so the frozen desktop is the honest source.
/// It counts as the normal path here, so the Windows fallback warning never shows.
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
        var frame = frozen.Windows.FirstOrDefault(w => w.Handle == hwnd)?.Bounds;
        if (frame is not { } r) return Task.FromResult<(BitmapSource?, bool)>((null, true));
        return Task.FromResult<(BitmapSource?, bool)>((frozen.Crop(r), true));
    }
}
