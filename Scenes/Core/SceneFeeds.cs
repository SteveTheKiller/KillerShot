namespace KillerShot.Scenes;

/// <summary>Keeps open the feeds that the given scenes need, one for each device however many
/// sources show it, and gives the drawing thread their pictures with each source's effects.</summary>
internal sealed class SceneFeeds(Func<SceneSource, SceneFeed?> open) : IDisposable
{
    private readonly object _gate = new();
    private readonly Dictionary<(SourceKind, string), SceneFeed> _open = [];
    // Webcams with a fixed exposure that are closing.
    private readonly List<Task> _handingBack = [];
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (SceneFeed Feed, long Version, long Mask, string Effects, SceneFrame Frame, SceneFrame? Spare)> _changed = [];
    // One for each feed, so sources and scenes that show the same webcam share the work, and a change of scene has its mask at once.
    // It goes when its feed does.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<SceneFeed, PersonMask> _people = [];

    /// <summary>Opens what these scenes show and closes everything else. A hidden source counts as
    /// not shown, so hiding the webcam turns its light off. During a change from one scene to
    /// another, pass both.</summary>
    /// <param name="exposures">The webcams with a fixed exposure, by their Target.</param>
    internal void Use(IEnumerable<Scene> scenes, Dictionary<string, double>? exposures = null)
    {
        double? ExposureOf(SceneSource source) =>
            source.Kind == SourceKind.Webcam && exposures?.TryGetValue(source.Target, out double fix) == true ? fix : null;
        var wanted = new Dictionary<(SourceKind, string), SceneSource>();
        foreach (var source in scenes.SelectMany(s => s.Sources).Where(s => s.Visible)) wanted.TryAdd(Key(source), source);
        var closing = new List<SceneFeed>();
        lock (_gate)
        {
            foreach (var key in _open.Keys.Where(k => !wanted.ContainsKey(k)).ToList())
            {
                var feed = _open[key];
                closing.Add(feed);
                _open.Remove(key);
                // Closing can take a moment, so it happens where nobody waits for it.
                bool holds = feed.HoldsExposure;
                var closed = Task.Run(feed.Dispose);
                if (holds) _handingBack.Add(closed);
            }
            _handingBack.RemoveAll(t => t.IsCompleted);
            foreach (var (key, source) in wanted)
            {
                if (_open.TryGetValue(key, out var running)) { running.FixedExposure = ExposureOf(source); continue; }
                if (open(source) is not { } feed) continue;
                _open[key] = feed;
                feed.FixedExposure = ExposureOf(source);
                // The webcam may be the one that is closing, and its exposure goes back to automatic then.
                feed.Start(source.Kind == SourceKind.Webcam && _handingBack.Count > 0 ? Task.WhenAll(_handingBack) : null);
            }
        }
        foreach (var (id, kept) in _changed)
            if (closing.Contains(kept.Feed)) _changed.TryRemove(id, out _);
    }

    internal SceneFeed? FeedOf(SceneSource source)
    {
        lock (_gate) return _open.GetValueOrDefault(Key(source));
    }

    /// <summary>Everything that can be seen in the scene has its picture, and its people when an effect needs them, or has
    /// failed. While people aren't known yet, all of a picture counts as background.</summary>
    internal bool Settled(Scene scene) => scene.Sources.Where(s => s.Visible).All(source => FeedOf(source) is not { } feed || feed.State switch
    {
        FeedState.Opening => false,
        FeedState.Live => !SourceEffects.NeedsPeople(source) || _people.TryGetValue(feed, out var people) && people.Version > 0,
        _ => true,
    });

    /// <summary>The source's newest picture with its effects. Only the drawing thread calls this.</summary>
    internal SceneFrame? FrameOf(SceneSource source)
    {
        if (FeedOf(source) is not { } feed || feed.Latest() is not { } frame) return null;
        if (source.Effects.Count == 0) return frame;
        // A still monitor sends nothing new, so its effects are worked out once.
        string effects = string.Join('|', source.Effects.OrderBy(e => e.Key, StringComparer.Ordinal).Select(e => FormattableString.Invariant($"{e.Key}={e.Value}")));
        PersonMask? people = null;
        if (SourceEffects.NeedsPeople(source))
        {
            people = _people.GetValue(feed, _ => new PersonMask());
            people.Look(frame, feed.Version);
        }
        // A mask comes after its picture, so a still picture is worked out again once it has one.
        long mask = people?.Version ?? 0;
        if (_changed.TryGetValue(source.Id, out var kept) && kept.Feed == feed && kept.Version == feed.Version && kept.Mask == mask && kept.Effects == effects) return kept.Frame;
        // Two buffers take turns, because the mixer tells a new picture from the last one by its frame.
        var result = SourceEffects.Apply(source, frame, kept.Spare, people);
        // With every effect at zero the result is the feed's own buffer, which is not ours to keep.
        if (ReferenceEquals(result, frame)) _changed.TryRemove(source.Id, out _);
        else _changed[source.Id] = (feed, feed.Version, mask, effects, result, kept.Frame);
        return result;
    }

    private static (SourceKind, string) Key(SceneSource source) => (source.Kind, source.Target);

    /// <summary>Closes everything. The process often ends right after this, and a webcam would keep a fixed
    /// exposure for every other program, so that one is waited for.</summary>
    public void Dispose()
    {
        Use([]);
        Task last;
        lock (_gate) last = Task.WhenAll(_handingBack);
        ((IAsyncResult)last).AsyncWaitHandle.WaitOne(2500);
    }
}
