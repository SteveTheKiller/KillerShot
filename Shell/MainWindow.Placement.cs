using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace KillerShot.Shell;

// KillerShot opens as a short window. A saved size that fills the monitor's height (a window
// dragged or snapped to full height) comes back at the default height, centered where it was.
public partial class MainWindow
{
    private const double OpeningHeight = 620;

#if !WINDOWS
    partial void BeforeWorkAreaFit()
    {
        if (WindowState != WindowState.Normal || Height <= OpeningHeight) return;
        // A window saved on a screen that is gone is on none, and WorkAreaFit brings it back onto the nearest under X11.
        bool x11 = TryGetPlatformHandle()?.HandleDescriptor == "XID";
        var nearest = x11 ? Screens.All.MinBy(s => Math.Pow(s.Bounds.Center.X - Left, 2) + Math.Pow(s.Bounds.Center.Y - Top, 2)) : null;
        if ((Screens.ScreenFromWindow(this) ?? nearest) is not { } screen) return;
        // Height is in the app's units, and Top in pixels.
        double areaHeight = screen.WorkingArea.Height / screen.Scaling;
        if (Height < areaHeight * 0.85) return;
        Height = OpeningHeight;
        // After the new height is in place: a desktop pushes a window that is still tall back up.
        double top = screen.WorkingArea.Y + (areaHeight - OpeningHeight) / 2 * screen.Scaling;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => Top = top, Avalonia.Threading.DispatcherPriority.Background);
    }
#else
    partial void BeforeWorkAreaFit()
    {
        if (WindowState != WindowState.Normal || Height <= OpeningHeight) return;
        var handle = new WindowInteropHelper(this).Handle;
        var info = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
        IntPtr monitor = MonitorFromWindow(handle, MONITOR_DEFAULTTONEAREST);
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return;
        double scale = HwndSource.FromHwnd(handle)?.CompositionTarget?.TransformToDevice.M22 ?? 1;
        double areaTop = info.rcWork.top / scale, areaHeight = (info.rcWork.bottom - info.rcWork.top) / scale;
        if (Height < areaHeight * 0.85) return;
        Height = OpeningHeight;
        Top = areaTop + (areaHeight - OpeningHeight) / 2;
    }
#endif
}
