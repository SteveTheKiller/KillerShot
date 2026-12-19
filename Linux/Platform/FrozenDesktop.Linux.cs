using System.Runtime.InteropServices;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using KillerShot.Native;

namespace KillerShot.Capture;

/// <summary>Linux's side of <see cref="FrozenDesktop"/>. On X11 the copy, monitors and windows come
/// straight from the X server (X11.Linux.cs). On Wayland the copy comes from the desktop portal
/// (ScreenshotPortal.Linux.cs) and the monitors from Avalonia; Wayland lists no other program's
/// windows, so there is nothing to hover in window mode there.</summary>
internal sealed partial class FrozenDesktop
{
    public static IReadOnlyList<TopWindow> EnumerateTopWindows() => DesktopSession.IsWayland ? [] : X11.TopWindows();

    /// <summary>Capturable windows, topmost first: every program window that is not a popup and not one of KillerShot's own.</summary>
    public static IReadOnlyList<WindowBounds> EnumerateWindows() => Capturable(EnumerateTopWindows());

    private static List<WindowBounds> Capturable(IReadOnlyList<TopWindow> top) =>
        top.Where(t => !t.Popup && t.ProcessId != (uint)Environment.ProcessId).Select(t => new WindowBounds(t.Handle, t.Bounds)).ToList();

    public static IReadOnlyList<MonitorBounds> EnumerateMonitors() => DesktopSession.IsWayland ? ScreensFromAvalonia() : X11.Monitors();

    public static FrozenDesktop Capture(bool includeCursor = false)
    {
        if (DesktopSession.IsWayland)
        {
            // The portal decides whether the pointer is in its picture; it has no option for it.
            var (w, h, pixels) = ScreenshotPortal.Grab();
            var bounds = new Win32.RECT(0, 0, w, h);
            return new FrozenDesktop(bounds, pixels, FitMonitors(ScreensFromAvalonia(), bounds), []);
        }
        var top = X11.TopWindows();
        var (screen, bgra) = X11.GrabScreen(includeCursor);
        return new FrozenDesktop(screen, bgra, X11.Monitors(), Capturable(top), top);
    }

    /// <summary>The screens as Avalonia sees them, in physical pixels, from any open KillerShot window.</summary>
    private static IReadOnlyList<MonitorBounds> ScreensFromAvalonia()
    {
        // A command line capture has only its own window, which is never shown.
        var life = Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
        var window = life?.Windows.FirstOrDefault() ?? life?.MainWindow;
        var screens = window?.Screens.All ?? [];
        // Wayland names no primary screen, so the first one stands in, as it does under X11.
        bool named = screens.Any(s => s.IsPrimary);
        return screens.Select((s, i) => new MonitorBounds((IntPtr)(i + 1),
            new Win32.RECT(s.Bounds.X, s.Bounds.Y, s.Bounds.Right, s.Bounds.Bottom), named ? s.IsPrimary : i == 0)).ToList();
    }

    /// <summary>Monitors moved and scaled onto the portal's picture, which starts at 0,0 and can be in
    /// a different scale than the layout Avalonia reports. With nothing to go on, the picture is one monitor.</summary>
    private static IReadOnlyList<MonitorBounds> FitMonitors(IReadOnlyList<MonitorBounds> monitors, Win32.RECT picture)
    {
        if (monitors.Count == 0) return [new MonitorBounds((IntPtr)1, picture, true)];
        var layout = monitors.Select(m => m.Bounds).Aggregate(Win32.RECT.Union);
        double sx = (double)picture.Width / layout.Width, sy = (double)picture.Height / layout.Height;
        return monitors.Select(m => m with
        {
            Bounds = new Win32.RECT((int)Math.Round((m.Bounds.Left - layout.Left) * sx), (int)Math.Round((m.Bounds.Top - layout.Top) * sy),
                (int)Math.Round((m.Bounds.Right - layout.Left) * sx), (int)Math.Round((m.Bounds.Bottom - layout.Top) * sy)),
        }).ToList();
    }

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
