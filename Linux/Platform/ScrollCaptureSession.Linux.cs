using System.Windows.Media.Imaging;
using KillerShot.Capture;
using KillerShot.Native;

namespace KillerShot.Shell;

/// <summary>Linux's scrolling capture. It needs a live grabber and a way to scroll another app's
/// window (XTest on X11, a RemoteDesktop portal session on Wayland), both from the capture slice;
/// until then a start says so.</summary>
internal sealed class ScrollCaptureSession(Win32.RECT rect, Func<IFrameGrabber>? grabberFactory = null)
{
    public Task<BitmapSource?> RunAsync()
    {
        _ = (rect, grabberFactory);
        return Task.FromException<BitmapSource?>(new PlatformNotSupportedException(CaptureBackends.NotYet));
    }
}
