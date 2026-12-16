using System.Windows;
using System.Windows.Controls;
using KillerShot.Capture;
using KillerShot.Native;

namespace KillerShot.Video;

// Linux stand-ins for the recording chrome's windows and the MP4 encoder. The capture slice
// replaces both; until then a recording says so instead of writing an empty file.

internal static class CaptureChromeWindows
{
    public static Window Frame(Win32.RECT rect) => throw new PlatformNotSupportedException(CaptureBackends.NotYet);
    internal static void PlaceFrame(Window frame, Win32.RECT rect) { }
    public static Window Bar(UIElement content, Win32.RECT rect) => throw new PlatformNotSupportedException(CaptureBackends.NotYet);
    public static Button Button(string text, Action click) => throw new PlatformNotSupportedException(CaptureBackends.NotYet);
    public static void Place(Window bar, Win32.RECT rect) { }
}

internal sealed class Mp4Encoder : IVideoSink
{
    public const int MaxSide = 4096;
    public const int MaxMacroblocks = 36_864;

    public Mp4Encoder(string path, double bitsPerPixel, int audioBitrate = 0, Func<Task>? transcodeFactory = null) =>
        throw new PlatformNotSupportedException("Recording is not in the Linux app yet.");

    public Task StartAsync(int width, int height, int fps) => Task.CompletedTask;
    public void AddFrame(byte[] bgra, TimeSpan timestamp) { }
    public Task FinishAsync(TimeSpan duration) => Task.CompletedTask;
    public void Dispose() { }

    // The same sizing as the Windows encoder's, so the size the recording settings show is the size a Linux encoder will make.
    public static (int W, int H) OutputSize(int width, int height)
    {
        var (w, h) = EvenSize(width, height);
        double scale = Math.Min(1.0, Math.Min((double)MaxSide / w, (double)MaxSide / h));
        scale = Math.Min(scale, Math.Sqrt(MaxMacroblocks * 256.0 / ((double)w * h)));
        while (true)
        {
            var (ow, oh) = scale >= 1.0 ? (w, h) : EvenSize((int)(w * scale), (int)(h * scale));
            if (Fits(ow, oh)) return (ow, oh);
            scale = Math.Min(scale, 1.0) * 0.995;
        }
    }

    private static bool Fits(int w, int h) =>
        w <= MaxSide && h <= MaxSide && ((w + 15) / 16) * ((h + 15) / 16) <= MaxMacroblocks;

    public static (int W, int H) EvenSize(int w, int h) => (Math.Max(2, w & ~1), Math.Max(2, h & ~1));
}
