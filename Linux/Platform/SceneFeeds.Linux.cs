using System.Globalization;
using KillerShot.Capture;
using KillerShot.Native;

namespace KillerShot.Scenes;

/// <summary>
/// A whole monitor or a fixed part of the desktop, live, mouse pointer included. X11 reads the
/// screen directly; Wayland reads the ScreenCast portal's stream, the one recordings use, so the
/// desktop asks once which screen to share and remembers the answer.
/// </summary>
/// <param name="find">Where it is now, or null while it is not on any monitor.</param>
internal sealed class ScreenFeed(Func<Win32.RECT?> find) : SceneFeed
{
    // Thirty pictures a second, the camera's own rate. A grab of a big X screen is not free.
    private const int LeastBetween = 33;

    private ScreenGrabber? _grabber;
    private Win32.RECT _place;
    private long _placeChecked, _published, _ownChecked;
    private bool _held, _refused;
    private SceneArea[] _own = [];

    /// <summary>The target of a monitor: its RandR name on X11, such as HDMI-1. Empty is the main one.</summary>
    internal static ScreenFeed Monitor(string target) => Find(() =>
    {
        var monitors = FrozenDesktop.EnumerateMonitors();
        // Wayland has no main monitor, so there the first one stands in for it.
        if (target.Length == 0) return (monitors.FirstOrDefault(m => m.Primary) ?? monitors.FirstOrDefault())?.Bounds;
        return monitors.FirstOrDefault(m => NameOf(m) == target)?.Bounds;
    });

    internal static ScreenFeed Region(string target) => Find(() =>
        ParseRegion(target) is { } rect && FrozenDesktop.EnumerateMonitors().Any(m => !Win32.RECT.Intersect(m.Bounds, rect).IsEmpty) ? rect : null);

    /// <summary>Wayland's monitors come from Avalonia, which answers only on the interface thread, so
    /// there the place is looked up now and kept. While there is none, each check asks that thread to look
    /// again, so a screen plugged in later shows up. X11 asks the server again whenever it checks.</summary>
    private static ScreenFeed Find(Func<Win32.RECT?> find)
    {
        if (!DesktopSession.IsWayland) return new(find);
        object? place = find();   // boxed, so the feed's thread reads all of it or none
        return new(() =>
        {
            if (place == null) Avalonia.Threading.Dispatcher.UIThread.Post(() => place ??= find());
            return (Win32.RECT?)place;
        });
    }

    /// <summary>Wayland gives no names, so its screens go by their number, and the first one has none.</summary>
    internal static string NameOf(MonitorBounds monitor) => !DesktopSession.IsWayland ? X11.MonitorName(monitor.Handle)
        : monitor.Primary ? "" : monitor.Handle.ToString(CultureInfo.InvariantCulture);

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
        // A feed that fails starts over every second, which would bring the sharing dialog back each time.
        if (_refused) throw new SceneFeedException(FeedProblem.Blocked);
        // Missing GStreamer parts are not a refusal, and asking again once they are installed is right.
        if (DesktopSession.IsWayland) Gst.Require("pipewiresrc");
        try { _grabber = new ScreenGrabber(_place, includeCursor: true); }
        catch (InvalidOperationException) when (DesktopSession.IsWayland)
        {
            _refused = true;
            throw new SceneFeedException(FeedProblem.Blocked);
        }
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
        if (_grabber.Grab(frame.Pixels)) FeedPixels.MakeOpaque(frame.Pixels);
        else if (!_held) return false;
        _published = now;
        // One that was held back is still in the frame, so it goes out when its turn comes.
        _held = !Publish(OwnWindows(now));
        return !_held;
    }

    /// <summary>Where KillerShot's windows are in the picture, menus and dialogs included. Wayland
    /// tells a program nothing about where its windows are, so there a scene of its own screen
    /// simply updates as often as it changes.</summary>
    private SceneArea[] OwnWindows(long now)
    {
        if (DesktopSession.IsWayland || now - _ownChecked < 250) return _own;
        _ownChecked = now;
        var list = new List<SceneArea>();
        try
        {
            foreach (var w in X11.TopWindows())
                if (w.ProcessId == (uint)Environment.ProcessId && !Win32.RECT.Intersect(w.Bounds, _place).IsEmpty)
                    list.Add(new(w.Bounds.Left - _place.Left, w.Bounds.Top - _place.Top, w.Bounds.Right - _place.Left, w.Bounds.Bottom - _place.Top));
        }
        catch (InvalidOperationException) { }
        return _own = [.. list];
    }

    protected override void Close()
    {
        _held = false;
        _grabber?.Dispose();
        _grabber = null;
    }
}

/// <summary>
/// One window, live, followed as it moves and resizes. X11 keeps no picture of a covered window
/// without a compositor, so this is the window's place cut from the live screen, the same honest
/// source window capture uses on Linux: whatever covers it shows. Wayland lists no other program's
/// windows, so there the source's target is only a name for its portal permission: the desktop's own
/// dialog picks the window when the source first starts, and its restore token brings the same window
/// back after that. A refused dialog or a closed window is not asked about again until the window is
/// added again, because a feed that fails starts over on its own.
/// </summary>
/// <param name="only">For a recording on X11: this very window, read from its own picture where the
/// desktop keeps one, so what covers it stays out.</param>
internal sealed class WindowFeed(string target, IntPtr only = default, bool cursor = true) : SceneFeed
{
    /// <summary>How often a recording looks for menus and dialogs that opened, in milliseconds. Listing
    /// the windows asks the X server several things about each one.</summary>
    internal const int LookEvery = 100;

    private const int LeastBetween = 33, LeastBetweenRecorded = 15;
    private const string PortalPrefix = "portal:";
    private static readonly HashSet<string> Refused = [], Gone = [];

    private IntPtr _window;
    private Win32.RECT _place;
    private long _placeChecked, _published;
    private ScreenCastStream? _cast;
    // The stream's size is worked out from the screens, which Avalonia reads only on the interface thread.
    private readonly int _screens = DesktopSession.IsWayland ? FrozenDesktop.EnumerateMonitors().Count : 0;

    /// <summary>What a recording can show of the picked window: not the empty border some window managers put
    /// around the frame, and not a title bar that is only on the screen.</summary>
    internal static RecordedWindow Readable(RecordedWindow picked) =>
        !DesktopSession.IsWayland && X11.ShownFrame(picked.Handle) is { } shown ? picked.Showing(shown) : picked;

    /// <summary>A recorded window's frame on the screen when it was last read, or null while it is minimized
    /// or hidden.</summary>
    internal Win32.RECT? Place { get { lock (_placeGate) return _seenAt; } }
    private readonly Lock _placeGate = new();
    private Win32.RECT? _seenAt;

    /// <summary>X11 takes the windows of another desktop off the screen, so they count as hidden.</summary>
    internal static bool IsAway(IntPtr window) => false;

    /// <summary>One program runs both windows, as it does a window and its menus. The list already has only
    /// the program's own, unless neither window names one.</summary>
    internal static bool RunTogether(IntPtr a, IntPtr b) => X11.ProcessId(a) != 0;

    /// <summary>Wayland's window choice is the desktop's, so a window source starts with a new name for
    /// its portal permission and nothing else.</summary>
    internal static bool PickedByDesktop => DesktopSession.IsWayland;
    internal static string PortalTarget() => PortalPrefix + Guid.NewGuid().ToString("N");

    internal static IReadOnlyList<WindowTarget> OpenWindows()
    {
        if (DesktopSession.IsWayland) return [];
        var list = new List<WindowTarget>();
        try
        {
            foreach (var w in X11.TopWindows())
                if (!w.Popup && WindowCapture.CapturableRoot(w.Handle) == w.Handle && Describe(w.Handle, w.ProcessId) is { } found && found.Title.Length > 0)
                    list.Add(found);
        }
        catch (InvalidOperationException) { }
        return list;
    }

    private static WindowTarget? Describe(IntPtr window, uint process)
    {
        if (process == 0) return null;
        string name;
        try { name = File.ReadAllText($"/proc/{process}/comm").Trim(); }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        return new(name, X11.ClassName(window), X11.Title(window), (long)window, (int)process);
    }

    protected override void Open()
    {
        if (only != IntPtr.Zero) return;
        if (DesktopSession.IsWayland)
        {
            // A window picked on X11 has no portal permission; it is a different window here.
            if (!target.StartsWith(PortalPrefix, StringComparison.Ordinal)) throw new SceneFeedException(FeedProblem.Missing);
            lock (Refused)
            {
                if (Refused.Contains(target)) throw new SceneFeedException(FeedProblem.Blocked);
                if (Gone.Contains(target)) throw new SceneFeedException(FeedProblem.Missing);
            }
            // Missing GStreamer parts are not a refusal, and asking again once they are installed is right.
            Gst.Require("pipewiresrc");
            try { _cast = ScreenCastStream.OpenWindow("ScreenCastWindow." + target[PortalPrefix.Length..], cursor: false); }
            catch (InvalidOperationException)
            {
                lock (Refused) Refused.Add(target);
                throw new SceneFeedException(FeedProblem.Blocked);
            }
            return;
        }
        if (WindowTarget.Parse(target) is not { } wanted) throw new SceneFeedException(FeedProblem.Other);
        _window = wanted.Find(OpenWindows().ToList()) is { } found ? (IntPtr)found.Handle : throw new SceneFeedException(FeedProblem.Missing);
        _place = PlaceOnScreen() ?? throw new SceneFeedException(FeedProblem.Missing);
        _placeChecked = Environment.TickCount64;
    }

    /// <summary>The window's frame, kept to the screen: X refuses a grab that reaches past its edge.</summary>
    private Win32.RECT? PlaceOnScreen()
    {
        if (X11.FrameOf(_window) is not { } frame) return null;
        var screen = X11.Monitors().Select(m => m.Bounds).Aggregate(Win32.RECT.Union);
        var inside = Win32.RECT.Intersect(frame, screen);
        return inside.IsEmpty ? null : inside;
    }

    protected override bool Read()
    {
        long now = Environment.TickCount64;
        if (only != IntPtr.Zero)
        {
            if (now - _published < LeastBetweenRecorded) return false;
            _published = now;
            var read = X11.GrabWindow(only, cursor, out var place, (w, h) => Begin(w, h).Pixels);
            lock (_placeGate) _seenAt = place;
            if (read == X11.WindowRead.Gone) throw new SceneFeedException(FeedProblem.Missing);
            if (read != X11.WindowRead.Read) return false;
            Publish();
            return true;
        }
        if (_cast != null)
        {
            if (_cast.Ended)
            {
                lock (Refused) Gone.Add(target);
                throw new SceneFeedException(FeedProblem.Missing);
            }
            if (now - _published < LeastBetween) return false;
            byte[] shared = [];
            if (!_cast.GrabWindow((w, h) => shared = Begin(w, h).Pixels)) return false;
            _published = now;
            FeedPixels.MakeOpaque(shared);
            Publish();
            return true;
        }
        if (now - _placeChecked > 500)
        {
            _placeChecked = now;
            // A closed or minimized window is no longer on the screen, and the scene says so.
            _place = PlaceOnScreen() ?? throw new SceneFeedException(FeedProblem.Missing);
        }
        if (now - _published < LeastBetween) return false;
        _published = now;
        var frame = Begin(_place.Width, _place.Height);
        if (!X11.GrabInto(_place, includeCursor: false, frame.Pixels)) return false;
        FeedPixels.MakeOpaque(frame.Pixels);
        Publish();
        return true;
    }

    protected override void Close()
    {
        _window = IntPtr.Zero;
        _cast?.Dispose();
        _cast = null;
    }
}
