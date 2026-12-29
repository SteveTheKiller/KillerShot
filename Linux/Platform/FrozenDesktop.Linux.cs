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
        top.Where(t => !t.Popup && WindowBounds.Shows(t.Bounds) && t.ProcessId != (uint)Environment.ProcessId).Select(t => new WindowBounds(t.Handle, t.Bounds)).ToList();

    public static IReadOnlyList<MonitorBounds> EnumerateMonitors() => DesktopSession.IsWayland ? WaylandMonitors() : X11.Monitors();

    /// <summary>Wayland lays its screens out in scaled units: a 1920x1080 screen at 200% is 960x540 there.
    /// Everything in KillerShot counts in the pixels of the desktop's own picture instead, so this keeps
    /// the layout beside the size of its picture. Taken is false while that size is only worked out.</summary>
    private sealed record Seen(Win32.RECT Layout, Win32.RECT Picture, bool Taken);
    private static volatile Seen? _seen;

    private static IReadOnlyList<MonitorBounds> WaylandMonitors()
    {
        var screens = ScreensFromAvalonia();
        if (screens.Count == 0) return screens;
        var layout = screens.Select(m => m.Bounds).Aggregate(Win32.RECT.Union);
        if (_seen is not { Taken: true } seen || !seen.Layout.Equals(layout))
        {
            // A screen's own scaling is always 1 from Avalonia on Wayland, and a window's is the real one.
            double scale = OwnWindows.Select(w => w.RenderScaling).DefaultIfEmpty(1).Max();
            _seen = seen = new(layout, new Win32.RECT(0, 0, (int)Math.Round(layout.Width * scale), (int)Math.Round(layout.Height * scale)), false);
        }
        return _lastMonitors = FitMonitors(screens, seen.Picture);
    }

    /// <summary>Wayland's monitors as they were last read. Avalonia answers only on the interface thread, and a recording starts on another.</summary>
    internal static IReadOnlyList<MonitorBounds> LastMonitors => _lastMonitors;
    private static volatile IReadOnlyList<MonitorBounds> _lastMonitors = [];

    /// <summary>Where a shared screen lies in the desktop's picture, from its place in Wayland's layout.</summary>
    internal static Win32.RECT InPicture(Win32.RECT place) => _seen is { } seen ? Fit(place, seen.Layout, seen.Picture) : place;

    public static FrozenDesktop Capture(bool includeCursor = false)
    {
        if (DesktopSession.IsWayland)
        {
            // The portal decides whether the pointer is in its picture; it has no option for it.
            var (w, h, pixels) = ScreenshotPortal.Grab();
            var bounds = new Win32.RECT(0, 0, w, h);
            var screens = ScreensFromAvalonia();
            if (screens.Count > 0) _seen = new(screens.Select(m => m.Bounds).Aggregate(Win32.RECT.Union), bounds, true);
            return new FrozenDesktop(bounds, pixels, _lastMonitors = FitMonitors(screens, bounds), []);
        }
        var top = X11.TopWindows();
        var (screen, bgra) = X11.GrabScreen(includeCursor);
        return new FrozenDesktop(screen, bgra, X11.Monitors(), Capturable(top), top, Services.CaptureSettings.WindowDialogs);
    }

    /// <summary>Fills a picture of <paramref name="place"/>, black where it reaches past the desktop.</summary>
    internal void CopyTo(Win32.RECT place, byte[] bgra)
    {
        var both = Win32.RECT.Intersect(place, Bounds);
        if (!both.Equals(place)) Array.Clear(bgra);
        for (int y = both.Top; y < both.Bottom; y++)
            Buffer.BlockCopy(_pixels, ((y - Bounds.Top) * Bounds.Width + both.Left - Bounds.Left) * 4,
                bgra, ((y - place.Top) * place.Width + both.Left - place.Left) * 4, both.Width * 4);
    }

    /// <summary>KillerShot's open windows. A command line capture has only its own, which is never shown.</summary>
    private static IReadOnlyList<Avalonia.Controls.Window> OwnWindows =>
        Avalonia.Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime life ? []
        : life.Windows.Count > 0 ? life.Windows : life.MainWindow is { } main ? [main] : [];

    /// <summary>The screens as Avalonia sees them, in Wayland's layout, from any open KillerShot window.</summary>
    private static IReadOnlyList<MonitorBounds> ScreensFromAvalonia()
    {
        var screens = OwnWindows.FirstOrDefault()?.Screens.All ?? [];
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
        return monitors.Select(m => m with { Bounds = Fit(m.Bounds, layout, picture) }).ToList();
    }

    private static Win32.RECT Fit(Win32.RECT place, Win32.RECT layout, Win32.RECT picture)
    {
        double sx = (double)picture.Width / layout.Width, sy = (double)picture.Height / layout.Height;
        return new Win32.RECT((int)Math.Round((place.Left - layout.Left) * sx), (int)Math.Round((place.Top - layout.Top) * sy),
            (int)Math.Round((place.Right - layout.Left) * sx), (int)Math.Round((place.Bottom - layout.Top) * sy));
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
