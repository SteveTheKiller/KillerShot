using System.Globalization;
using System.Runtime.InteropServices;
using KillerShot.Capture;
using KillerShot.Native;

namespace KillerShot.Scenes;

/// <summary>A whole monitor or a fixed part of the desktop, live, mouse pointer included.</summary>
/// <param name="find">Where it is now, or null while it is not on any monitor.</param>
internal sealed class ScreenFeed(Func<Win32.RECT?> find) : SceneFeed
{
    // Twice the camera's own rate at most. A 4K monitor is 33 MB a picture.
    private const int LeastBetween = 16;

    private MonitorGrabber? _grabber;
    private Win32.RECT _place;
    private long _placeChecked, _published;
    private bool _held;

    /// <summary>The target of a monitor is what NameOf says. Empty is the main one.</summary>
    internal static ScreenFeed Monitor(string target) => new(() =>
    {
        foreach (var monitor in FrozenDesktop.EnumerateMonitors())
            if (Is(monitor, target)) return monitor.Bounds;
        return null;
    });

    internal static bool Is(MonitorBounds monitor, string target)
    {
        if (target.Length == 0) return monitor.Primary;
        string number = NumberOf(monitor);
        return Fits(target, IsNumber(target) ? "" : DeviceOf(number), number);
    }

    /// <summary>Whether a target means the monitor with this device path and this number. Scenes from
    /// before 2.0.2 have the number, and so does a monitor Windows gives no path for.</summary>
    internal static bool Fits(string target, string device, string number) =>
        string.Equals(target, IsNumber(target) ? number : device, StringComparison.OrdinalIgnoreCase);

    private static bool IsNumber(string target) => target.StartsWith(@"\\.\", StringComparison.Ordinal);

    internal static ScreenFeed Region(string target) => new(() =>
        ParseRegion(target) is { } rect && FrozenDesktop.EnumerateMonitors().Any(m => !Win32.RECT.Intersect(m.Bounds, rect).IsEmpty) ? rect : null);

    /// <summary>What a scene keeps to find a monitor again: its device path, which stays the same on the
    /// same connector. Its number does not, because Windows can give out new ones.</summary>
    internal static string NameOf(MonitorBounds monitor)
    {
        string number = NumberOf(monitor);
        return DeviceOf(number) is { Length: > 0 } device ? device : number;
    }

    private static string DeviceOf(string number)
    {
        if (number.Length == 0) return "";
        // Two monitors that show the same share a number. The first one in use stands for both.
        for (uint i = 0; ; i++)
        {
            var info = new Win32.DISPLAY_DEVICE { cb = Marshal.SizeOf<Win32.DISPLAY_DEVICE>(), DeviceName = "", DeviceString = "", DeviceID = "", DeviceKey = "" };
            if (!Win32.EnumDisplayDevices(number, i, ref info, Win32.EDD_GET_DEVICE_INTERFACE_NAME)) return "";
            if ((info.StateFlags & Win32.DISPLAY_DEVICE_ACTIVE) != 0 && info.DeviceID.Length > 0) return info.DeviceID;
        }
    }

    /// <summary>Such as \\.\DISPLAY1.</summary>
    internal static string NumberOf(MonitorBounds monitor)
    {
        var info = new Win32.MONITORINFOEX { cbSize = Marshal.SizeOf<Win32.MONITORINFOEX>(), szDevice = "" };
        return Win32.GetMonitorInfo(monitor.Handle, ref info) ? info.szDevice : "";
    }

    internal static string RegionTarget(Win32.RECT rect) =>
        string.Create(CultureInfo.InvariantCulture, $"{rect.Left},{rect.Top},{rect.Width},{rect.Height}");

    internal static Win32.RECT? ParseRegion(string target)
    {
        var parts = target.Split(',');
        if (parts.Length != 4) return null;
        var n = new int[4];
        for (int i = 0; i < 4; i++)
            if (!int.TryParse(parts[i], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n[i]) || Math.Abs((long)n[i]) > 100_000) return null;
        return n[2] > 0 && n[3] > 0 ? new Win32.RECT(n[0], n[1], n[0] + n[2], n[1] + n[3]) : null;
    }

    protected override void Open()
    {
        _place = find() ?? throw new SceneFeedException(FeedProblem.Missing);
        _grabber = MonitorGrabber.TryCreate(_place, includeCursor: true) ?? throw new SceneFeedException(FeedProblem.Other);
        _placeChecked = Environment.TickCount64;
    }

    protected override bool Read()
    {
        long now = Environment.TickCount64;
        // A monitor that is unplugged or moved just goes quiet, so its place is looked up now and then.
        if (now - _placeChecked > 1000)
        {
            _placeChecked = now;
            if (find() is not { } place) throw new SceneFeedException(FeedProblem.Missing);
            if (!place.Equals(_place)) throw new SceneFeedException(FeedProblem.Other);
        }
        if (now - _published < LeastBetween) return false;

        var frame = Begin(_grabber!.Width, _grabber.Height);
        if (_grabber.GrabNew(frame.Pixels)) FeedPixels.MakeOpaque(frame.Pixels);
        else if (!_held) return false;
        _published = now;
        // One that was held back is still in the frame, so it goes out when its turn comes.
        _held = !Publish(OwnWindows());
        return !_held;
    }

    /// <summary>Where KillerShot's windows are in the picture, menus and dialogs included.</summary>
    private SceneArea[] OwnWindows()
    {
        var list = new List<SceneArea>();
        Win32.EnumWindows((window, _) =>
        {
            Win32.GetWindowThreadProcessId(window, out uint process);
            if (process == (uint)Environment.ProcessId && Win32.IsWindowVisible(window) && !Win32.IsIconic(window) && InPicture(window)
                && Win32.GetWindowRect(window, out var at) && !Win32.RECT.Intersect(at, _place).IsEmpty)
                list.Add(new(at.Left - _place.Left, at.Top - _place.Top, at.Right - _place.Left, at.Bottom - _place.Top));
            return true;
        }, IntPtr.Zero);
        return [.. list];
    }

    /// <summary>False for a window kept out of screen captures, such as the shade of a capture being picked. That one
    /// covers whole monitors, so counting it would slow the source down to one picture a second.</summary>
    internal static bool InPicture(IntPtr window) =>
        !Win32.GetWindowDisplayAffinity(window, out uint affinity) || affinity != Win32.WDA_EXCLUDEFROMCAPTURE;

    protected override void Close()
    {
        _held = false;
        _grabber?.Dispose();
        _grabber = null;
    }
}
