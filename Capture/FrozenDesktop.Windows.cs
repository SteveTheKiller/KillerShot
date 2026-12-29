using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShot.Native;

namespace KillerShot.Capture;

/// <summary>Windows' side of <see cref="FrozenDesktop"/>: the GDI copy of the desktop and the window,
/// monitor and pointer lists it is taken with. The Linux app has its own in Linux/Platform.</summary>
internal sealed partial class FrozenDesktop
{
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();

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

    /// <summary>Visible, capturable top-level windows in z-order, topmost first.</summary>
    public static IReadOnlyList<WindowBounds> EnumerateWindows()
    {
        var list = new List<WindowBounds>();
        Win32.EnumWindows((h, _) =>
        {
            if (WindowCapture.CapturableRoot(h) == h && WindowCapture.FrameBounds(h) is { } r && WindowBounds.Shows(r))
                list.Add(new WindowBounds(h, r));
            return true;
        }, IntPtr.Zero);
        return list;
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

    public static BitmapSource ToBitmap(byte[] bgra, int w, int h)
    {
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, bgra, w * 4);
        bmp.Freeze();
        return bmp;
    }
}
