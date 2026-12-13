namespace KillerShot.Scenes;

/// <summary>
/// The picture that goes to the camera, the preview and the recording. The page hands scenes over
/// with Show from its own thread, and one drawing thread calls Render for each frame.
/// </summary>
internal sealed class SceneMixer(int width, int height, Func<SceneSource, SceneFrame?> frameOf)
{
    private readonly object _gate = new();
    private readonly SceneFrame _scene = new(width, height), _before = new(width, height);
    private SceneFrame _output = new(width, height);
    private Scene _shown = new();
    private bool _any, _keepOutput;
    private TimeSpan? _switchedAt;
    private SceneTransition _how;

    private Scene? _drawn;
    private SceneFrame?[] _drawnFrom = [];

    /// <summary>The last Render drew something. A scene where nothing moves is not drawn again.</summary>
    internal bool Changed { get; private set; }
    internal int Width => width;
    internal int Height => height;
    internal SceneTransition Transition { get; set; }
    internal TimeSpan TransitionTime { get; set; } = TimeSpan.FromMilliseconds(400);

    /// <summary>Puts a scene on. A different scene comes in with the transition. The scene already
    /// showing is only updated, which is how an edit on the page reaches the picture.</summary>
    internal void Show(Scene scene, TimeSpan now)
    {
        var copy = scene.Copy();
        lock (_gate)
        {
            if (_any && copy.Id != _shown.Id)
            {
                _switchedAt = now;
                _how = Transition;
                _keepOutput = true;
            }
            _shown = copy;
            _any = true;
        }
    }

    /// <summary>The picture at this moment. It is reused, so it is good until the next call.</summary>
    internal SceneFrame Render(TimeSpan now)
    {
        Scene scene;
        double done = 1;
        SceneTransition how;
        lock (_gate)
        {
            scene = _shown;
            how = _how;
            // The last picture sent, even one part way through a change, is where the next change starts.
            if (_keepOutput) Buffer.BlockCopy(_output.Pixels, 0, _before.Pixels, 0, _output.Pixels.Length);
            _keepOutput = false;
            if (_switchedAt is { } start && TransitionTime > TimeSpan.Zero) done = (now - start) / TransitionTime;
            if (done >= 1) _switchedAt = null;
        }
        // Every new picture arrives in another frame than the one before it, so the same frames mean
        // the same picture. An edit arrives as another scene.
        var from = new SceneFrame?[scene.Sources.Count];
        for (int i = 0; i < from.Length; i++)
            if (scene.Sources[i].Visible) from[i] = frameOf(scene.Sources[i]);
        SceneFrame? Taken(SceneSource source) => from[scene.Sources.IndexOf(source)];
        if (done >= 1)
        {
            Changed = !ReferenceEquals(scene, _drawn) || !from.SequenceEqual(_drawnFrom);
            if (Changed) SceneCompositor.Draw(scene, Taken, _output);
            (_drawn, _drawnFrom) = (scene, from);
            return _output;
        }
        Changed = true;
        _drawn = null;
        SceneCompositor.Draw(scene, Taken, _scene);
        SceneTransitions.Blend(how, _before, _scene, done, _output);
        return _output;
    }
}
