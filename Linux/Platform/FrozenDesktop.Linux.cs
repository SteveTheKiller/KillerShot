using System.Runtime.InteropServices;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using KillerShot.Native;

namespace KillerShot.Capture;

/// <summary>Linux's side of <see cref="FrozenDesktop"/>. The grab itself comes with the capture slice
/// (X11 directly, Wayland through the desktop portal); until then a capture says so instead of
/// returning an empty picture.</summary>
internal sealed partial class FrozenDesktop
{
    public static IReadOnlyList<TopWindow> EnumerateTopWindows() => [];

    public static IReadOnlyList<WindowBounds> EnumerateWindows() => [];

    public static IReadOnlyList<MonitorBounds> EnumerateMonitors() => [];

    public static FrozenDesktop Capture(bool includeCursor = false) =>
        throw new PlatformNotSupportedException("Screen capture is not in the Linux app yet.");

    /// <summary>A 96-DPI bitmap of BGRA rows, as the Windows side makes with BitmapSource.Create.</summary>
    public static Bitmap ToBitmap(byte[] bgra, int w, int h)
    {
        var bmp = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using var fb = bmp.Lock();
        for (int row = 0; row < h; row++)
            Marshal.Copy(bgra, row * w * 4, fb.Address + row * fb.RowBytes, w * 4);
        return bmp;
    }
}
