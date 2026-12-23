using KillerShot.Native;
using KillerShot.Scenes;

namespace KillerShot.Capture;

/// <summary>The picked window, read from its own picture, with what it has open over it: its dialogs, when
/// they are captured with their window, its menus and its tooltips. Each of those is a window of its own,
/// so each has a feed of its own. Windows can add the menus itself (IncludeSecondaryWindows), but it
/// leaves them out while an always on top window lies over the window. Read is for one thread at a time.</summary>
internal sealed class WindowSource : IWindowSource
{
    private readonly RecordedWindow _window;
    private readonly bool _cursor, _dialogs;
    private readonly WindowFeed _feed;
    private readonly Dictionary<IntPtr, WindowFeed> _open = [];
    private List<IntPtr> _over = [];
    private List<WindowLayer> _layers = [];
    private long? _looked;

    internal WindowSource(RecordedWindow window, bool cursor, bool dialogs)
    {
        (_window, _cursor, _dialogs) = (window, cursor, dialogs);
        _feed = Feed(window.Handle);
        // The recorder gives up after a second without a picture.
        _feed.RetryAfter = TimeSpan.FromMilliseconds(100);
    }

    private WindowFeed Feed(IntPtr window)
    {
        var feed = new WindowFeed("", window, _cursor);
        feed.Start();
        return feed;
    }

    public Win32.RECT? Place => WindowFeed.IsAway(_window.Handle) ? null : _feed.Place;

    public IReadOnlyList<WindowLayer> Read()
    {
        if (_feed is { State: FeedState.Failed, Problem: FeedProblem.Missing }) throw new WindowClosedException();
        // Minimized or hidden: its dialogs are too, so the last picture stays with them on it. Nobody may
        // have asked for that picture yet.
        var where = _feed.Place;
        if (where == null && _layers.Count > 0) return _layers;
        if (_feed.Latest() is not { } picture) return [];
        if (where is not { } place) return _layers = [new(picture, 0, 0)];
        // The windows on another virtual desktop are not listed, but this one's dialogs went there with it.
        if (!WindowFeed.IsAway(_window.Handle)) Look(_window.AreaAt(place));
        var layers = new List<WindowLayer> { new(picture, 0, 0) };
        foreach (var window in _over)
            if (_open[window] is var feed && feed.Latest() is { } over && feed.Place is { } at)
                layers.Add(new(over, at.Left - place.Left, at.Top - place.Top));
        return _layers = layers;
    }

    private void Look(Win32.RECT area)
    {
        long now = Environment.TickCount64;
        if (now - _looked < WindowFeed.LookEvery) return;
        _looked = now;
        _over = FrozenDesktop.KeptOver(FrozenDesktop.EnumerateTopWindows(), _window.Handle)
            .Where(w => Belongs(w) && !Win32.RECT.Intersect(w.Bounds, area).IsEmpty).Select(w => w.Handle).Reverse().ToList();
        foreach (var closed in _open.Keys.Except(_over).ToList())
            if (_open.Remove(closed, out var feed)) _ = Task.Run(feed.Dispose);
        foreach (var window in _over) if (!_open.ContainsKey(window)) _open[window] = Feed(window);
    }

    private bool Belongs(TopWindow over)
    {
        if (over.Owners?.Contains(_window.Handle) == true) return !over.Dialog || _dialogs;
        // A menu that names no owner. KillerShot's own windows without one are the recording's frame and bar.
        return over.Owners is not { Count: > 0 } && over.ProcessId != (uint)Environment.ProcessId && WindowFeed.RunTogether(over.Handle, _window.Handle);
    }

    public void Dispose()
    {
        _feed.Dispose();
        foreach (var feed in _open.Values) feed.Dispose();
        _open.Clear();
        _over = [];
    }
}
