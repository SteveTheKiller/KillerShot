using KillerShot.Capture;

namespace KillerShot.Scenes;

/// <summary>Hands the live scene to the recorder in place of a part of the desktop. A scene where
/// nothing moves gives the same picture again, so the video keeps its pace.</summary>
internal sealed class SceneGrabber(SceneStudio studio) : IFrameGrabber
{
    public int Width => SceneStudio.Width;
    public int Height => SceneStudio.Height;
    public bool Grab(byte[] bgra) => studio.CopyTo(bgra);
    public void Dispose() { }
}
