using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace KillerShot.Scenes;

/// <summary>
/// The user's scenes and the live picture made from them. It belongs to the app, not to the Scenes
/// page, so the picture goes on while the page is closed and something else needs it. It runs only
/// while someone does: with nobody watching, every webcam and monitor is let go.
/// Everything here is for the interface thread. The drawing has a thread of its own.
/// </summary>
internal sealed class SceneStudio : IDisposable
{
    internal const int Width = 1920, Height = 1080, Rate = 30;
    internal const int ThumbWidth = 320, ThumbHeight = 180;

    private readonly string _file;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly SceneFeeds _feeds;
    private readonly SceneMixer _mixer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly ConcurrentDictionary<string, SceneFrame> _drawn = [];
    private readonly Dictionary<string, string> _drawnAs = [];
    private readonly Dictionary<string, WriteableBitmap> _thumbs = [];
    private readonly HashSet<string> _seenLive = [];
    private readonly Dictionary<SourceKind, SceneFrame> _standIns = [];
    private readonly HashSet<object> _watchers = [];
    private readonly DispatcherTimer _save;
    private readonly SceneFrame _latest = new(Width, Height);
    private readonly object _latestGate = new();
    private Thread? _thread;
    private volatile bool _stop, _thumbOwed, _ready;
    private int _showing;
    private TimeSpan _thumbDue;
    private string _shownId = "";

    internal SceneSet Set { get; }
    /// <summary>The live picture, for the page.</summary>
    internal WriteableBitmap Picture { get; } = new(Width, Height, 96, 96, PixelFormats.Pbgra32, null);
    /// <summary>A scene was added, deleted, renamed, moved or switched to, or a source changed.</summary>
    internal event Action? Changed;
    /// <summary>Picture has a new frame. WPF redraws a written bitmap by itself; Avalonia waits to be told.</summary>
    internal event Action? PictureShown;

    internal SceneStudio(string file)
    {
        _file = file;
        Set = SceneSet.Load(file);
        _feeds = new SceneFeeds(source => IsDrawn(source) ? null : WindowsFeeds.Open(source));
        _mixer = new SceneMixer(Width, Height, FrameOf);
        _save = new DispatcherTimer(DispatcherPriority.Background, _dispatcher) { Interval = TimeSpan.FromMilliseconds(600) };
        _save.Tick += (_, _) => SaveNow();
    }

    internal bool Running => _thread != null;

    internal SceneFeed? FeedOf(SceneSource source) => Running ? _feeds.FeedOf(source) : null;

    /// <summary>The picture is running, and nothing in the scene is still on its way.</summary>
    internal bool Settled => _ready && (Set.Current is not { } scene || _feeds.Settled(scene));

    internal bool ShowsWebcam => Set.Current?.Sources.Exists(s => s.Visible && s.Kind == SourceKind.Webcam) == true;

    /// <summary>Turns the live picture on for someone, or off when the last one leaves.</summary>
    internal void Watch(object who, bool on)
    {
        if (on ? !_watchers.Add(who) : !_watchers.Remove(who)) return;
        if (_watchers.Count > 0 && _thread == null)
        {
            _stop = _ready = false;
            _thread = new Thread(Draw) { IsBackground = true, Name = "KillerShot scenes" };
            Show();
            _thread.Start();
        }
        else if (_watchers.Count == 0 && _thread != null)
        {
            _stop = true;
            _thread.Join();
            _thread = null;
            _feeds.Use([]);
        }
    }

    internal void SwitchTo(string id)
    {
        if (Set.CurrentId == id || !Set.Scenes.Exists(s => s.Id == id)) return;
        Set.CurrentId = id;
        Edited();
    }

    /// <summary>Call after any change to the set: it reaches the picture now and the file shortly.</summary>
    internal void Edited()
    {
        Show();
        _save.Stop();
        _save.Start();
        Changed?.Invoke();
    }

    /// <summary>An edit that only moves things in the showing scene. The page that made it knows.</summary>
    internal void Moved()
    {
        Show();
        _save.Stop();
        _save.Start();
    }

    internal void SaveNow()
    {
        if (!_save.IsEnabled) return;
        _save.Stop();
        try { Set.Save(_file); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { _save.Start(); }
    }

    /// <summary>Sends the showing scene to the picture again, after a new theme or language.</summary>
    internal void Refresh()
    {
        _standIns.Clear();   // their icon goes by the theme
        Show();
    }

    private void Show()
    {
        var scene = SceneCaptions.Lay(Set.Current ?? new Scene());
        // No thumbnail is taken part way through a change of scenes.
        if (scene.Id != _shownId) _thumbDue = _clock.Elapsed + TimeSpan.FromSeconds(1);
        _shownId = scene.Id;
        Prepare(scene, Width, Height);
        _mixer.Transition = Set.Transition;
        _mixer.Show(scene, _clock.Elapsed);
        if (_thread != null) _feeds.Use([scene], Set.Exposures);
        // Pictures of deleted text are dropped once nothing can be fading from them.
        if (_drawn.Count > 200)
            foreach (string id in _drawn.Keys.Except(Set.Scenes.SelectMany(s => SceneCaptions.Lay(s).Sources).Select(s => s.Id)).ToList())
            {
                _drawn.TryRemove(id, out _);
                _drawnAs.Remove(id);
            }
        // Thumbnails of deleted scenes go with them.
        if (_thumbs.Count > Set.Scenes.Count || _seenLive.Count > Set.Scenes.Count)
        {
            var kept = Set.Scenes.Select(s => s.Id).ToHashSet();
            foreach (string id in _thumbs.Keys.Where(id => !kept.Contains(id)).ToList()) _thumbs.Remove(id);
            _seenLive.IntersectWith(kept);
        }
    }

    internal static bool IsDrawn(SceneSource source) => source.IsDrawn;

    /// <summary>Draws the text and wallpapers of a scene that changed since the last time.</summary>
    private void Prepare(Scene scene, int width, int height)
    {
        foreach (var source in scene.Sources.Where(IsDrawn))
        {
            var accent = (Application.Current?.TryFindResource("PrimaryBrush") as SolidColorBrush)?.Color ?? Colors.Teal;
            string now = source.Kind == SourceKind.Picture ? "wallpaper " + accent
                : FormattableString.Invariant($"{source.Face} {source.Font} {source.Bold} {source.Align} {source.Color} {source.Outline} {source.OutlineColor} {source.OutlineWidth} {source.Shadow} {source.Plate}{source.Place.Width * width:0} {source.Place.Height * height:0} {Services.LocaleManager.Current} {source.Text}");
            foreach (var (name, amount) in source.Effects.OrderBy(e => e.Key, StringComparer.Ordinal)) now += FormattableString.Invariant($" {name}={amount}");
            if (_drawnAs.GetValueOrDefault(source.Id) == now) continue;
            _drawn[source.Id] = SourceEffects.Apply(source, source.Kind == SourceKind.Picture ? SceneArt.Wallpaper(accent) : SceneArt.Text(source, width, height));
            _drawnAs[source.Id] = now;
        }
    }

    private SceneFrame? FrameOf(SceneSource source) => IsDrawn(source) ? _drawn.GetValueOrDefault(source.Id) : _feeds.FrameOf(source);

    private void Draw()
    {
        var between = TimeSpan.FromSeconds(1.0 / Rate);
        var next = _clock.Elapsed;
        while (!_stop)
        {
            var frame = _mixer.Render(_clock.Elapsed);
            if (_mixer.Changed)
            {
                lock (_latestGate) Buffer.BlockCopy(frame.Pixels, 0, _latest.Pixels, 0, frame.Pixels.Length);
                _thumbOwed = true;
            }
            _ready = true;
            // A busy window skips pictures instead of falling behind. A still scene only has its
            // thumbnail to catch up with, and then nothing happens until something moves.
            if ((_mixer.Changed || (_thumbOwed && _clock.Elapsed >= _thumbDue)) && Interlocked.Exchange(ref _showing, 1) == 0)
                _dispatcher.BeginInvoke(DispatcherPriority.Render, ShowPicture);
            next += between;
            var wait = next - _clock.Elapsed;
            if (wait > TimeSpan.Zero) Thread.Sleep(wait);
            else next = _clock.Elapsed;
        }
    }

    /// <summary>Copies the picture as it is now. For any thread. False until the first one is drawn.</summary>
    internal bool CopyTo(byte[] bgra)
    {
        if (!_ready) return false;
        lock (_latestGate) Buffer.BlockCopy(_latest.Pixels, 0, bgra, 0, _latest.Pixels.Length);
        return true;
    }

    private void ShowPicture()
    {
        Interlocked.Exchange(ref _showing, 0);
        if (_thread == null) return;
        lock (_latestGate) Picture.WritePixels(new Int32Rect(0, 0, Width, Height), _latest.Pixels, Width * 4, 0);
        PictureShown?.Invoke();
        if (_clock.Elapsed < _thumbDue || Set.Current is not { } scene) return;
        _thumbDue = _clock.Elapsed + TimeSpan.FromSeconds(1);
        var waiting = scene.Sources.Where(s => s.Visible && !IsDrawn(s) && _feeds.FeedOf(s)?.State != FeedState.Live).ToList();
        // A webcam that is warming up gets a moment before the thumbnail changes.
        if (waiting.Exists(s => _feeds.FeedOf(s) is null or { State: FeedState.Opening })) return;
        _thumbOwed = false;
        // Anything unplugged or closed keeps its stand-in, where it is now. What is in front of one goes over it again.
        var whole = new SceneSource();
        var parts = new Dictionary<SceneSource, SceneFrame> { [whole] = _latest };
        lock (_latestGate)
        {
            bool covered = false;
            foreach (var source in scene.Sources.Where(s => s.Visible))
            {
                if (waiting.Contains(source)) { parts[source] = StandIn(source.Kind); covered = true; }
                else if (covered && PartOf(_latest, source) is { } part) parts[part.Source] = part.Picture;
            }
            WriteThumb(scene.Id, new Scene { Sources = [.. parts.Keys] }, s => parts[s]);
        }
        _seenLive.Add(scene.Id);
    }

    /// <summary>What a source shows, cut out of the finished picture: its effects, border and caption are in it already.</summary>
    private static (SceneSource Source, SceneFrame Picture)? PartOf(SceneFrame whole, SceneSource source)
    {
        var place = source.Place;
        int Pixel(double at, int size) => (int)Math.Round(Math.Clamp(at, 0, 1) * size);
        int left = Pixel(place.X, whole.Width), right = Pixel(place.X + place.Width, whole.Width);
        int top = Pixel(place.Y, whole.Height), bottom = Pixel(place.Y + place.Height, whole.Height);
        if (left >= right || top >= bottom) return null;
        var picture = new SceneFrame(right - left, bottom - top);
        for (int y = top; y < bottom; y++)
            Buffer.BlockCopy(whole.Pixels, (y * whole.Width + left) * 4, picture.Pixels, (y - top) * picture.Width * 4, picture.Width * 4);
        var at = new SceneRect((double)left / whole.Width, (double)top / whole.Height, (double)picture.Width / whole.Width, (double)picture.Height / whole.Height);
        return (new SceneSource { Place = at, Shape = source.Shape }, picture);
    }

    /// <summary>A small picture of a scene: how it last looked live, or its layout with stand-ins.
    /// The same bitmap is updated, so it can be bound once.</summary>
    internal BitmapSource ThumbOf(Scene scene)
    {
        if (!_seenLive.Contains(scene.Id) || !_thumbs.ContainsKey(scene.Id))
        {
            var laid = SceneCaptions.Lay(scene);
            Prepare(laid, Width, Height);
            WriteThumb(scene.Id, laid, source => IsDrawn(source) ? _drawn.GetValueOrDefault(source.Id) : StandIn(source.Kind));
        }
        return _thumbs[scene.Id];
    }

    private SceneFrame StandIn(SourceKind kind) => _standIns.TryGetValue(kind, out var frame) ? frame : _standIns[kind] = SceneArt.StandIn(kind);

    private void WriteThumb(string id, Scene scene, Func<SceneSource, SceneFrame?> frameOf)
    {
        var small = new SceneFrame(ThumbWidth, ThumbHeight);
        SceneCompositor.Draw(scene, frameOf, small);
        if (!_thumbs.TryGetValue(id, out var bitmap))
            _thumbs[id] = bitmap = new WriteableBitmap(ThumbWidth, ThumbHeight, 96, 96, PixelFormats.Pbgra32, null);
        bitmap.WritePixels(new Int32Rect(0, 0, ThumbWidth, ThumbHeight), small.Pixels, ThumbWidth * 4, 0);
    }

    public void Dispose()
    {
        foreach (var who in _watchers.ToList()) Watch(who, false);
        SaveNow();
        _feeds.Dispose();
    }
}
