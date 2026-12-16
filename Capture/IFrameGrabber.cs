namespace KillerShot.Capture;

/// <summary>A source of recorded frames: one fixed screen rectangle, read again and again.</summary>
internal interface IFrameGrabber : IDisposable
{
    int Width { get; }
    int Height { get; }

    /// <summary>Fills <paramref name="bgra"/> (Width * Height * 4 bytes, top-down) with the screen now.</summary>
    bool Grab(byte[] bgra);
}
