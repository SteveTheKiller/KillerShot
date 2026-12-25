namespace KillerShot.Scenes;

internal enum FeedState { Opening, Live, Failed }

/// <summary>Why a source shows nothing. The page puts it into words.</summary>
internal enum FeedProblem { None, Missing, InUse, Blocked, Other }

internal sealed class SceneFeedException(FeedProblem problem) : Exception(problem.ToString())
{
    internal FeedProblem Problem => problem;
}

/// <summary>Part of a picture, in its pixels. It may reach past the picture's edges.</summary>
internal readonly record struct SceneArea(int Left, int Top, int Right, int Bottom);

/// <summary>
/// A source of live pictures, such as a webcam or a monitor, read on a thread of its own so a slow
/// one never holds up the scene. If it fails it closes, says why, and tries again until disposed.
/// Pictures move through three buffers: one being filled, one finished, one being drawn.
/// </summary>
internal abstract class SceneFeed : IDisposable
{
    private readonly object _gate = new();
    private readonly ManualResetEventSlim _stop = new();
    private SceneFrame? _filling, _finished, _drawing;
    private bool _waiting, _hasPicture;
    private SceneArea[] _own = [];
    private long _published;
    private Thread? _thread;

    internal FeedState State { get; private set; }
    /// <summary>Why it failed. None unless State is Failed.</summary>
    internal FeedProblem Problem { get; private set; }
    /// <summary>The error behind the last failure. It stays after the feed is live again.</summary>
    internal Exception? LastError { get; private set; }
    /// <summary>Goes up when Latest hands out a new picture.</summary>
    internal long Version { get; private set; }
    internal TimeSpan RetryAfter { get; set; } = TimeSpan.FromSeconds(1);
    protected bool Stopping => _stop.IsSet;

    /// <param name="after">What has to end before the device is opened. It is not waited for without end.</param>
    internal void Start(Task? after = null)
    {
        _thread = new Thread(() => { ((IAsyncResult?)after)?.AsyncWaitHandle.WaitOne(3000); Run(); }) { IsBackground = true, Name = "KillerShot " + GetType().Name };
        _thread.Start();
    }

    /// <summary>Opens the device. It can throw part way, because Close always follows.</summary>
    protected abstract void Open();
    /// <summary>Waits for a picture and publishes it. False when there is nothing new yet.</summary>
    protected abstract bool Read();
    /// <summary>Lets go of everything Open took. Runs on the feed's thread.</summary>
    protected abstract void Close();
    /// <summary>Lets go of a device whose Read has hung. Runs on the disposing thread, and only then.</summary>
    protected virtual void ForceClose() { }
    protected void Wait(int milliseconds) => _stop.Wait(milliseconds);

    // Not a number stands for automatic.
    private double _wantedExposure = double.NaN, _setExposure = double.NaN;

    /// <summary>What a webcam's exposure can be fixed at. Null when it can't be, or is not known yet.</summary>
    internal CameraExposure? Exposure { get; private set; }

    /// <summary>The exposure to keep a webcam at, or null to leave it to the webcam. It can change at any time.</summary>
    internal double? FixedExposure
    {
        set { lock (_gate) _wantedExposure = value is { } fix && double.IsFinite(fix) ? fix : double.NaN; }
    }

    /// <summary>The webcam has a fixed exposure from here, or is about to get one.</summary>
    internal bool HoldsExposure { get { lock (_gate) return !double.IsNaN(_wantedExposure) || !double.IsNaN(_setExposure); } }

    /// <summary>Asks the open webcam what it can do. Null when its exposure can't be fixed and handed back.</summary>
    protected virtual CameraExposure? ReadExposure() => null;
    /// <summary>Fixes the open webcam's exposure, or hands it back to the webcam for null.</summary>
    protected virtual void SetExposure(double? value) { }

    /// <summary>Other programs find a webcam as it was left, so what is fixed here is always handed back.</summary>
    private void KeepExposure(bool closing = false)
    {
        double wanted;
        lock (_gate)
        {
            wanted = closing || Exposure == null ? double.NaN : _wantedExposure;
            if (wanted.Equals(_setExposure)) return;
        }
        // A webcam that refuses still has a picture to show.
        try { SetExposure(double.IsNaN(wanted) ? null : Exposure!.Nearest(wanted)); }
        catch (Exception error) { System.Diagnostics.Trace.WriteLine($"KillerShot: the webcam's exposure: {error.Message}"); }
        lock (_gate) _setExposure = wanted;
    }

    /// <summary>A picture of this size to fill. Its old content is whatever was there.</summary>
    protected SceneFrame Begin(int width, int height)
    {
        lock (_gate)
        {
            if (_filling?.Width != width || _filling.Height != height) _filling = new SceneFrame(width, height);
            return _filling;
        }
    }

    /// <summary>How often a change that is only in KillerShot's own windows is passed on.</summary>
    internal TimeSpan OwnChangesEvery { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Hands over the picture from Begin, unless it is the same as the last one. Windows
    /// sends a screen again whenever anything on it is redrawn, even when it looks the same.</summary>
    /// <param name="own">Where KillerShot's own windows are in the picture. A scene of the screen
    /// they are on shows itself: each new picture redraws the preview, which changes the screen
    /// again, without end. So a change that is only in them waits its turn.</param>
    /// <returns>False when the picture has to wait. Publish it again later, or fill a newer one.</returns>
    protected bool Publish(SceneArea[]? own = null)
    {
        SceneFrame? last;
        lock (_gate) last = !_hasPicture ? null : _waiting ? _finished : _drawing;
        long now = Environment.TickCount64;
        // Only this thread fills a picture, so the last one cannot change while it is compared.
        if (last != null && last.Width == _filling!.Width && last.Height == _filling.Height)
        {
            if (last.Pixels.AsSpan().SequenceEqual(_filling.Pixels)) return true;
            if (own is { Length: > 0 } && now - _published < OwnChangesEvery.TotalMilliseconds
                && _own.AsSpan().SequenceEqual(own) && SameOutside(last, _filling, own)) return false;
        }
        _own = own ?? [];
        _published = now;
        lock (_gate)
        {
            (_filling, _finished) = (_finished, _filling);
            _waiting = _hasPicture = true;
            State = FeedState.Live;
            Problem = FeedProblem.None;
        }
        return true;
    }

    private static bool SameOutside(SceneFrame a, SceneFrame b, SceneArea[] areas)
    {
        for (int y = 0; y < a.Height; y++)
        {
            int x = 0;
            while (x < a.Width)
            {
                // The next stretch of this row that no area covers.
                int end = a.Width;
                bool covered = false;
                foreach (var area in areas)
                {
                    if (y < area.Top || y >= area.Bottom || area.Right <= x) continue;
                    if (area.Left <= x) { x = area.Right; covered = true; break; }
                    end = Math.Min(end, area.Left);
                }
                if (covered) continue;
                int from = (y * a.Width + x) * 4, length = (end - x) * 4;
                if (!a.Pixels.AsSpan(from, length).SequenceEqual(b.Pixels.AsSpan(from, length))) return false;
                x = end;
            }
        }
        return true;
    }

    /// <summary>The newest picture, or null while there is none. Only the drawing thread calls this,
    /// and the picture does not change until it calls again.</summary>
    internal SceneFrame? Latest()
    {
        lock (_gate)
        {
            if (!_hasPicture) return null;
            if (_waiting)
            {
                (_drawing, _finished) = (_finished, _drawing);
                _waiting = false;
                Version++;
            }
            return _drawing;
        }
    }

    private void Run()
    {
        while (!_stop.IsSet)
        {
            try
            {
                Open();
                Exposure = ReadExposure();
                while (!_stop.IsSet)
                {
                    KeepExposure();
                    if (!Read()) _stop.Wait(5);
                }
            }
            catch (Exception error)
            {
                lock (_gate)
                {
                    State = FeedState.Failed;
                    LastError = error;
                    Problem = error is SceneFeedException known ? known.Problem : FeedProblem.Other;
                    // A frozen last picture would pass for a live one.
                    _hasPicture = _waiting = false;
                }
            }
            KeepExposure(closing: true);
            try { Close(); } catch (Exception) { }
            _stop.Wait(RetryAfter);
        }
    }

    public void Dispose()
    {
        _stop.Set();
        // A driver that hangs keeps its own background thread. It must not take the app with it.
        if (_thread?.Join(2000) == false) ForceClose();
        lock (_gate) _hasPicture = _waiting = false;
    }
}
