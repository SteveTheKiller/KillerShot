using System.Runtime.InteropServices;
using KillerShot.Capture;

namespace KillerShot.Native;

/// <summary>Linux's stand-in for Native/Win32.cs: the rectangle and point types and the handful of
/// calls the shared capture files make. A window handle here is an X11 window id. Only what the
/// shared files use is here, so a new Windows call is a compile error on Linux instead of a missing
/// user32 at the first capture.</summary>
internal static class Win32
{
    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_SHIFT = 0x0004;
    public const uint MOD_WIN = 0x0008;
    public const uint MOD_NOREPEAT = 0x4000;
    public const uint VK_SNAPSHOT = 0x2C;

    public const uint SWP_NOACTIVATE = 0x0010;
    public static readonly IntPtr HWND_TOPMOST = new(-1);

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
        public RECT(int left, int top, int right, int bottom) { Left = left; Top = top; Right = right; Bottom = bottom; }
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
        public readonly bool IsEmpty => Width <= 0 || Height <= 0;
        public readonly bool Contains(POINT p) => p.X >= Left && p.X < Right && p.Y >= Top && p.Y < Bottom;
        public static RECT Intersect(RECT a, RECT b)
        {
            var r = new RECT(Math.Max(a.Left, b.Left), Math.Max(a.Top, b.Top), Math.Min(a.Right, b.Right), Math.Min(a.Bottom, b.Bottom));
            return r.IsEmpty ? default : r;
        }
        public static RECT Union(RECT a, RECT b) =>
            a.IsEmpty ? b : b.IsEmpty ? a
            : new RECT(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom));
        public override readonly string ToString() => $"{Left},{Top} {Width}x{Height}";
    }

    /// <summary>The pointer in desktop pixels. Under X11 the server says; a Wayland desktop never
    /// tells an app where the pointer is outside its own windows, so there it is false.</summary>
    public static bool GetCursorPos(out POINT pt)
    {
        pt = default;
        if (DesktopSession.IsWayland || X11.Pointer() is not { } p) return false;
        pt = p;
        return true;
    }

    public static IntPtr GetForegroundWindow() => DesktopSession.IsWayland ? IntPtr.Zero : X11.ActiveWindow();

    /// <summary>Whether a handle names a program window that is on the screen now.</summary>
    public static bool IsWindow(IntPtr hwnd) => GetWindowRect(hwnd, out _);

    public static bool GetWindowRect(IntPtr hwnd, out RECT rect)
    {
        rect = DesktopSession.IsWayland ? default : X11.FrameOf(hwnd) ?? default;
        return !rect.IsEmpty;
    }

    public static string WindowTitle(IntPtr hwnd) => hwnd == IntPtr.Zero || DesktopSession.IsWayland ? "" : X11.Title(hwnd);

    /// <summary>The program that owns a window, from the process id the window gives, or null.</summary>
    public static string? ProcessName(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || DesktopSession.IsWayland) return null;
        uint pid = X11.ProcessId(hwnd);
        if (pid == 0) return null;
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById((int)pid);
            return p.ProcessName;
        }
        catch (ArgumentException) { return null; }
        catch (InvalidOperationException) { return null; }
    }

    /// <summary>Places one of KillerShot's own windows in desktop pixels, kept on top. Wayland lets
    /// the compositor place windows, so there only the size changes.</summary>
    public static bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags)
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is not Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime life) return false;
        var window = life.Windows.FirstOrDefault(w => w.TryGetPlatformHandle()?.Handle == hWnd);
        if (window == null) return false;
        double scale = window.RenderScaling;
        window.Position = new Avalonia.PixelPoint(x, y);
        window.Width = cx / scale;
        window.Height = cy / scale;
        if (after == HWND_TOPMOST) window.Topmost = true;
        return true;
    }

    // The Windows timer resolution has no Linux counterpart; the kernel's sleeps are already fine-grained.
    public static uint timeBeginPeriod(uint ms) => 0;
    public static uint timeEndPeriod(uint ms) => 0;
}
