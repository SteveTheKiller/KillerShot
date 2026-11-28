using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShot.Native;

namespace KillerShot.Capture;

/// <summary>One monitor in physical virtual-desktop coordinates.</summary>
internal sealed record MonitorBounds(IntPtr Handle, Win32.RECT Bounds, bool Primary);

/// <summary>A capturable top-level window and its visible frame, recorded at freeze time.</summary>
internal sealed record WindowBounds(IntPtr Handle, Win32.RECT Bounds);

/// <summary>A visible top-level window recorded at freeze time, with its process and whether it is a
/// captionless popup: a context menu, flyout or tooltip that floats over its app's window. A dialog
/// is an owned window that can take focus, unlike a tool window, menu or tooltip.</summary>
internal sealed record TopWindow(IntPtr Handle, uint ProcessId, Win32.RECT Bounds, bool Popup, IReadOnlyList<IntPtr>? Owners = null, bool Dialog = false);

/// <summary>A copy of the whole virtual desktop taken the moment a capture starts. Region,
/// monitor and all-monitor modes crop from it, so open menus and tooltips stay in the picture
/// and the selection overlay can never appear in the result.</summary>
internal sealed class FrozenDesktop
{
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();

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

    /// <summary>Visible top-level windows in z-order, topmost first, with their process and popup style.</summary>
    public static IReadOnlyList<TopWindow> EnumerateTopWindows()
    {
        var list = new List<TopWindow>();
        Win32.EnumWindows((h, _) =>
        {
            if (!Win32.IsWindowVisible(h)) return true;
            if (Win32.DwmGetWindowAttribute(h, Win32.DWMWA_CLOAKED, out int cloaked, 4) == 0 && cloaked != 0) return true;
            if (!Win32.GetWindowRect(h, out Win32.RECT r) || r.IsEmpty) return true;
            Win32.GetWindowThreadProcessId(h, out uint pid);
            uint style = unchecked((uint)Win32.GetWindowLong(h, Win32.GWL_STYLE));
            bool popup = (style & Win32.WS_POPUP) != 0 && (style & Win32.WS_CAPTION) != Win32.WS_CAPTION;
            uint ex = unchecked((uint)Win32.GetWindowLong(h, Win32.GWL_EXSTYLE));
            var owners = OwnerChain(h);
            bool dialog = owners.Count > 0 && (ex & (Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE)) == 0;
            list.Add(new TopWindow(h, pid, r, popup, owners, dialog));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    // GetAncestor's root owner follows GetParent, which skips the owner of a window without WS_POPUP,
    // and WPF dialogs have none. The owner chain itself is what ties a dialog to its window. The
    // whole chain is kept, not just its top, so a dialog opened from a dialog still belongs to the
    // dialog when that is the window being captured.
    private static IReadOnlyList<IntPtr> OwnerChain(IntPtr h)
    {
        var owners = new List<IntPtr>();
        for (int i = 0; i < 16; i++)
        {
            IntPtr next = Win32.GetWindow(h, Win32.GW_OWNER);
            if (next == IntPtr.Zero) break;
            owners.Add(h = next);
        }
        return owners;
    }

    /// <summary>The app's own popups that sat over <paramref name="window"/> when the desktop froze: its context
    /// menus, flyouts and tooltips. Window capture reads only the window's surface, so these come from the
    /// frozen desktop instead. Dialogs the window owns count too, directly or through another dialog, since they read as part of it on screen.</summary>
    public IEnumerable<Win32.RECT> PopupsOver(IntPtr window) => KeptOver(window).Select(t => t.Bounds);

    /// <summary>What sits over <paramref name="window"/> that its capture keeps, topmost first: the
    /// same app's popups and the windows it owns. These are the windows <see cref="PopupsOver"/> names.</summary>
    public IEnumerable<TopWindow> KeptOver(IntPtr window)
    {
        var owner = TopWindows.FirstOrDefault(t => t.Handle == window);
        if (owner is null) yield break;
        foreach (var t in TopWindows)
        {
            if (t.Handle == window) yield break;
            if (t.ProcessId == owner.ProcessId && (t.Popup || t.Owners?.Contains(window) == true)) yield return t;
        }
    }

    /// <summary>Visible, capturable top-level windows in z-order, topmost first.</summary>
    public static IReadOnlyList<WindowBounds> EnumerateWindows()
    {
        var list = new List<WindowBounds>();
        Win32.EnumWindows((h, _) =>
        {
            if (WindowCapture.CapturableRoot(h) == h && WindowCapture.FrameBounds(h) is { IsEmpty: false } r)
                list.Add(new WindowBounds(h, r));
            return true;
        }, IntPtr.Zero);
        return list;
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

    public static IReadOnlyList<MonitorBounds> EnumerateMonitors()
    {
        var list = new List<MonitorBounds>();
        Win32.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr _, ref Win32.RECT _, IntPtr _) =>
        {
            var info = new Win32.MONITORINFOEX { cbSize = Marshal.SizeOf<Win32.MONITORINFOEX>(), szDevice = "" };
            if (Win32.GetMonitorInfo(h, ref info))
                list.Add(new MonitorBounds(h, info.rcMonitor, (info.dwFlags & 1) != 0));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    public static FrozenDesktop Capture(bool includeCursor = false)
    {
        int x = Win32.GetSystemMetrics(Win32.SM_XVIRTUALSCREEN);
        int y = Win32.GetSystemMetrics(Win32.SM_YVIRTUALSCREEN);
        int w = Win32.GetSystemMetrics(Win32.SM_CXVIRTUALSCREEN);
        int h = Win32.GetSystemMetrics(Win32.SM_CYVIRTUALSCREEN);
        if (w <= 0 || h <= 0) throw new InvalidOperationException("Windows reported an empty desktop.");

        IntPtr screen = Win32.GetDC(IntPtr.Zero);
        IntPtr mem = IntPtr.Zero, dib = IntPtr.Zero, old = IntPtr.Zero;
        try
        {
            mem = Win32.CreateCompatibleDC(screen);
            var bmi = new Win32.BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf<Win32.BITMAPINFOHEADER>(),
                biWidth = w,
                biHeight = -h,            // top-down rows
                biPlanes = 1,
                biBitCount = 32,
            };
            dib = Win32.CreateDIBSection(screen, ref bmi, 0, out IntPtr bits, IntPtr.Zero, 0);
            if (dib == IntPtr.Zero) throw new InvalidOperationException("Could not allocate the desktop copy.");
            old = Win32.SelectObject(mem, dib);
            if (!Win32.BitBlt(mem, 0, 0, w, h, screen, x, y, Win32.SRCCOPY | Win32.CAPTUREBLT))
                throw new InvalidOperationException("Windows refused to copy the desktop.");
            if (includeCursor) DrawCursor(mem, x, y);
            // GDI batches calls, so the DIB bits are only final once the batch is flushed.
            GdiFlush();
            var pixels = new byte[(long)w * h * 4];
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            return new FrozenDesktop(new Win32.RECT(x, y, x + w, y + h), pixels, EnumerateMonitors(), EnumerateWindows(), EnumerateTopWindows(),
                Services.CaptureSettings.WindowDialogs);
        }
        finally
        {
            if (old != IntPtr.Zero) Win32.SelectObject(mem, old);
            if (dib != IntPtr.Zero) Win32.DeleteObject(dib);
            if (mem != IntPtr.Zero) Win32.DeleteDC(mem);
            Win32.ReleaseDC(IntPtr.Zero, screen);
        }
    }

    /// <summary>Draws the current mouse pointer into the desktop copy at its hotspot.</summary>
    internal static void DrawCursor(IntPtr dc, int originX, int originY)
    {
        var ci = new Win32.CURSORINFO { cbSize = Marshal.SizeOf<Win32.CURSORINFO>() };
        if (!Win32.GetCursorInfo(ref ci) || (ci.flags & Win32.CURSOR_SHOWING) == 0 || ci.hCursor == IntPtr.Zero) return;
        int hx = 0, hy = 0;
        if (Win32.GetIconInfo(ci.hCursor, out var info))
        {
            hx = info.xHotspot; hy = info.yHotspot;
            if (info.hbmMask != IntPtr.Zero) Win32.DeleteObject(info.hbmMask);
            if (info.hbmColor != IntPtr.Zero) Win32.DeleteObject(info.hbmColor);
        }
        Win32.DrawIconEx(dc, ci.ptScreenPos.X - hx - originX, ci.ptScreenPos.Y - hy - originY, ci.hCursor, 0, 0, 0, IntPtr.Zero, Win32.DI_NORMAL);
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

    public static BitmapSource ToBitmap(byte[] bgra, int w, int h)
    {
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, bgra, w * 4);
        bmp.Freeze();
        return bmp;
    }
}
