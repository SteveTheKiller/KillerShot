namespace KillerShot.Scenes;

internal enum FeedState { Opening, Live, Failed }

/// <summary>Why a source shows nothing. The page puts it into words.</summary>
internal enum FeedProblem { None, Missing, InUse, Blocked, Other }

internal sealed class SceneFeedException(FeedProblem problem) : Exception(problem.ToString())
{
    internal FeedProblem Problem => problem;
}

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

    internal void Start()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "KillerShot " + GetType().Name };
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

    /// <summary>A picture of this size to fill. Its old content is whatever was there.</summary>
    protected SceneFrame Begin(int width, int height)
    {
        lock (_gate)
        {
            if (_filling?.Width != width || _filling.Height != height) _filling = new SceneFrame(width, height);
            return _filling;
        }
    }

    /// <summary>Hands over the picture from Begin, unless it is the same as the last one. Windows
    /// sends a screen again whenever anything on it is redrawn, even a window that is kept out of
    /// capture. Passing that on would redraw the scene, which redraws the screen, without end.</summary>
    protected void Publish()
    {
        SceneFrame? last;
        lock (_gate) last = !_hasPicture ? null : _waiting ? _finished : _drawing;
        // Only this thread fills a picture, so the last one cannot change while it is compared.
        if (last != null && last.Width == _filling!.Width && last.Height == _filling.Height && last.Pixels.AsSpan().SequenceEqual(_filling.Pixels)) return;
        lock (_gate)
        {
            (_filling, _finished) = (_finished, _filling);
            _waiting = _hasPicture = true;
            State = FeedState.Live;
            Problem = FeedProblem.None;
        }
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
                while (!_stop.IsSet)
                    if (!Read()) _stop.Wait(5);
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
