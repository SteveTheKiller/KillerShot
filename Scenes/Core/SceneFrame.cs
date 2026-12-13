namespace KillerShot.Scenes;

/// <summary>A picture in memory: rows from the top, four bytes a pixel in the order blue, green,
/// red, alpha, with the colors already multiplied by alpha.</summary>
internal sealed class SceneFrame(int width, int height)
{
    public int Width { get; } = width;
    public int Height { get; } = height;
    public byte[] Pixels { get; } = new byte[checked(width * height * 4)];
}
