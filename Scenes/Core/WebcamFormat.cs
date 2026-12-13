namespace KillerShot.Scenes;

/// <summary>One way a webcam can send its picture.</summary>
/// <param name="Compressed">Costs a little more to read and can show blocks.</param>
internal readonly record struct WebcamFormat(int Width, int Height, double FramesPerSecond, bool Compressed)
{
    /// <summary>The place in the list of the one to use, or -1 for an empty list. Smooth comes
    /// first, then sharp up to the 1080p the camera sends on, then uncompressed.</summary>
    internal static int Best(IReadOnlyList<WebcamFormat> formats)
    {
        if (formats.Count == 0) return -1;
        return Enumerable.Range(0, formats.Count)
            .OrderByDescending(i => formats[i].Width <= 1920 && formats[i].Height <= 1080)
            .ThenByDescending(i => formats[i].FramesPerSecond >= 24)
            .ThenByDescending(i => formats[i].Width * formats[i].Height)
            .ThenByDescending(i => Math.Min(30, Math.Round(formats[i].FramesPerSecond)))
            .ThenBy(i => formats[i].Compressed)
            .ThenBy(i => formats[i].FramesPerSecond)
            .First();
    }
}
