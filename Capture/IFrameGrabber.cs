namespace KillerShot.Capture;

/// <summary>A source of recorded frames, all of one size: a part of the screen, a window or a scene, read again and again.</summary>
internal interface IFrameGrabber : IDisposable
{
    int Width { get; }
    int Height { get; }

    /// <summary>Fills <paramref name="bgra"/> (Width * Height * 4 bytes, top-down) with how it looks now.</summary>
    bool Grab(byte[] bgra);
}
