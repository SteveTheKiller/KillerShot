using System.Windows.Media.Imaging;
using KillerShot.Native;

namespace KillerShot.Capture;

// Linux stand-ins for the Windows capture types the shared files name. The capture slice replaces
// each one (X11 directly, Wayland through the desktop portal and PipeWire); until then a capture,
// a recording or a scroll capture says so instead of returning an empty picture.

internal static class CaptureBackends
{
    internal const string NotYet = "Screen capture is not in the Linux app yet.";
}

internal sealed class ScreenGrabber : IFrameGrabber
{
    public ScreenGrabber(Win32.RECT rect, bool includeCursor) => throw new PlatformNotSupportedException(CaptureBackends.NotYet);
    public int Width => 0;
    public int Height => 0;
    public bool Grab(byte[] bgra) => false;
    public void Dispose() { }
}

internal sealed class MonitorGrabber : IFrameGrabber
{
    private MonitorGrabber() { }
    public static MonitorGrabber? TryCreate(Win32.RECT rect, bool includeCursor) => null;
    public int Width => 0;
    public int Height => 0;
    public bool Grab(byte[] bgra) => false;
    public void Dispose() { }
}

internal static class WindowCapture
{
    public static bool IsSupported => false;
    public static IntPtr CapturableRoot(IntPtr hwnd) => IntPtr.Zero;
    public static Task<(BitmapSource? Bitmap, bool UsedGraphicsCapture)> CaptureAsync(IntPtr hwnd, FrozenDesktop frozen, int timeoutMs = 1500, bool? includeCursor = null) =>
        throw new PlatformNotSupportedException(CaptureBackends.NotYet);
}

