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

    /// <summary>The target of a monitor: its Windows name, which stays the same when others are
    /// plugged in or out. Empty is the main one.</summary>
    internal static ScreenFeed Monitor(string target) => new(() =>
    {
        foreach (var monitor in FrozenDesktop.EnumerateMonitors())
            if (target.Length == 0 ? monitor.Primary : NameOf(monitor) == target) return monitor.Bounds;
        return null;
    });

    internal static ScreenFeed Region(string target) => new(() =>
        ParseRegion(target) is { } rect && FrozenDesktop.EnumerateMonitors().Any(m => !Win32.RECT.Intersect(m.Bounds, rect).IsEmpty) ? rect : null);

    internal static string NameOf(MonitorBounds monitor)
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
        if (!_grabber.GrabNew(frame.Pixels)) return false;
        FeedPixels.MakeOpaque(frame.Pixels);
        Publish();
        _published = now;
        return true;
    }

    protected override void Close()
    {
        _grabber?.Dispose();
        _grabber = null;
    }
}
