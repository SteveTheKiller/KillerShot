using System.Globalization;
using KillerShot.Capture;
using KillerShot.Native;

namespace KillerShot.Scenes;

// Linux stand-ins for the live screen and window feeds. The capture slice gives them their
// pictures (X11 directly, Wayland through a ScreenCast portal session); until then a scene shows
// the source as unavailable.

internal sealed class ScreenFeed : SceneFeed
{
    internal static ScreenFeed Monitor(string target) => new();
    internal static ScreenFeed Region(string target) => new();

    /// <summary>The target of a monitor. Empty is the main one; the capture slice names the others by their outputs.</summary>
    internal static string NameOf(MonitorBounds monitor) => "";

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

    protected override void Open() => throw new SceneFeedException(FeedProblem.Other);
    protected override bool Read() => false;
    protected override void Close() { }
}

internal sealed class WindowFeed(string target) : SceneFeed
{
    internal static IReadOnlyList<WindowTarget> OpenWindows() => [];

    protected override void Open()
    {
        _ = target;
        throw new SceneFeedException(FeedProblem.Other);
    }

    protected override bool Read() => false;
    protected override void Close() { }
}
