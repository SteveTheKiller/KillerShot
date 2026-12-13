using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShot.Files;

namespace KillerShot.Scenes;

/// <summary>A picture file, read once.</summary>
internal sealed class PictureFeed(string path) : SceneFeed
{
    // Sharp enough for a 1080p scene to show half of it full size.
    private const int LongestSide = 3840;

    private bool _done;

    protected override void Open()
    {
        _done = false;
        if (!File.Exists(path)) throw new SceneFeedException(FeedProblem.Missing);
    }

    protected override bool Read()
    {
        if (_done)
        {
            Wait(1000);
            return false;
        }
        int longest;
        using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var stored = BitmapFrame.Create(file, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            longest = Math.Max(stored.PixelWidth, stored.PixelHeight);
        }
        var picture = ImageOrientation.Load(path, Math.Min(longest, LongestSide), ignoreColorProfile: false) ?? throw new SceneFeedException(FeedProblem.Other);
        var pixels = new FormatConvertedBitmap(picture, PixelFormats.Pbgra32, null, 0);
        var frame = Begin(pixels.PixelWidth, pixels.PixelHeight);
        pixels.CopyPixels(new Int32Rect(0, 0, frame.Width, frame.Height), frame.Pixels, frame.Width * 4, 0);
        Publish();
        _done = true;
        return true;
    }

    protected override void Close() { }
}
