namespace KillerShot.Scenes;

/// <summary>Linux's scene camera. The v4l2loopback camera is the last piece of the port; until it
/// is in, a start reports why and the camera stays off.</summary>
internal sealed class SceneCamera(SceneStudio studio) : IDisposable
{
    internal CameraState State { get; private set; }
    internal Exception? Problem { get; private set; }
    internal int Sent { get; private set; }
    internal event Action? StateChanged;

    internal void Start()
    {
        _ = studio;
        Problem = new PlatformNotSupportedException("The camera is not in the Linux app yet.");
        Tell(CameraState.Off);
    }

    internal void Stop() => Tell(CameraState.Off);

    public void Dispose() { }

    /// <summary>Only for drawing the page in a self-test, where there is no camera.</summary>
    internal void Pretend(CameraState state) => Tell(state);

    private void Tell(CameraState state)
    {
        State = state;
        StateChanged?.Invoke();
    }
}

/// <summary>Linux's webcams: the video4linux capture devices, by the names their drivers give. Reading
/// their pictures comes with the capture slice; until then a scene shows the webcam as unavailable.</summary>
internal sealed class WebcamFeed(string target) : SceneFeed
{
    protected override void Open()
    {
        _ = target;
        throw new SceneFeedException(FeedProblem.Other);
    }

    protected override bool Read() => false;
    protected override void Close() { }

    internal static IReadOnlyList<Webcam> Available()
    {
        var list = new List<Webcam>();
        try
        {
            foreach (var dir in Directory.EnumerateDirectories("/sys/class/video4linux").Order())
            {
                string node = "/dev/" + Path.GetFileName(dir);
                string name = File.Exists(Path.Combine(dir, "name")) ? File.ReadAllText(Path.Combine(dir, "name")).Trim() : node;
                // A webcam often lists a second node for its metadata; index 0 is the picture.
                string index = File.Exists(Path.Combine(dir, "index")) ? File.ReadAllText(Path.Combine(dir, "index")).Trim() : "0";
                if (index == "0") list.Add(new Webcam(name, node));
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return list;
    }
}
