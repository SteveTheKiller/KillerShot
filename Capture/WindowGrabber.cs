using System.Diagnostics;
using System.Runtime.InteropServices;
using KillerShot.Native;
using KillerShot.Scenes;

namespace KillerShot.Capture;

/// <summary>A window as it was picked for a recording: its own frame, and the area that was picked with
/// it, which is larger when a dialog it has open reached past its edge.</summary>
internal readonly record struct RecordedWindow(IntPtr Handle, Win32.RECT Frame, Win32.RECT Area)
{
    /// <summary>The picked area around the window where the window is now.</summary>
    internal Win32.RECT AreaAt(Win32.RECT frame) => new(
        frame.Left + Area.Left - Frame.Left, frame.Top + Area.Top - Frame.Top,
        frame.Right + Area.Right - Frame.Right, frame.Bottom + Area.Bottom - Frame.Bottom);

    /// <summary>The same window with only <paramref name="shown"/> of its frame to record. A dialog past the
    /// frame's edge keeps its side of the area.</summary>
    internal RecordedWindow Showing(Win32.RECT shown) => new(Handle, shown, new(
        Area.Left < Frame.Left ? Area.Left : shown.Left, Area.Top < Frame.Top ? Area.Top : shown.Top,
        Area.Right > Frame.Right ? Area.Right : shown.Right, Area.Bottom > Frame.Bottom ? Area.Bottom : shown.Bottom));
}

/// <summary>A picture and where its corner is, from the corner of the window's frame.</summary>
internal readonly record struct WindowLayer(SceneFrame Picture, int Left, int Top);

/// <summary>The window being recorded is gone. The video up to then is kept.</summary>
internal sealed class WindowClosedException() : InvalidOperationException(Services.LocaleManager.Loc("Str_Record_WindowClosed"));

/// <summary>One window, live.</summary>
internal interface IWindowSource : IDisposable
{
    /// <summary>The window as it looks now and the dialogs over it, bottom first. A minimized window
    /// keeps its last picture. Empty while there is none yet, and WindowClosedException once the window
    /// is closed. The pictures are good until the next call.</summary>
    IReadOnlyList<WindowLayer> Read();
    /// <summary>The window's frame on the screen, or null while it is not on it.</summary>
    Win32.RECT? Place { get; }
}

/// <summary>
/// Records a window from its own picture instead of the part of the screen it is on, so whatever covers
/// it stays out and the video follows it when it moves. A video keeps the size it started with: a
/// window made smaller sits in the middle of it, and one made larger is scaled down to fit.
/// </summary>
internal sealed class WindowGrabber(IWindowSource source, RecordedWindow window, int width, int height) : IFrameGrabber
{
    private static readonly Scene Fitted = new() { Sources = [new() { Fit = SourceFit.Whole }] };
    private readonly int _left = window.Frame.Left - window.Area.Left, _top = window.Frame.Top - window.Area.Top,
        _right = window.Area.Right - window.Frame.Right, _bottom = window.Area.Bottom - window.Frame.Bottom;
    private SceneFrame? _whole, _scaled;

    /// <summary>A grabber that starts reading the window at once, so a window that is minimized before the
    /// first frame still has a picture.</summary>
    internal static WindowGrabber Start(RecordedWindow window, Win32.RECT video, bool cursor) =>
        new(new WindowSource(window, cursor, Services.CaptureSettings.WindowDialogs), window, video.Width, video.Height);

    public int Width => width;
    public int Height => height;

    /// <summary>The window sent no picture, so the recording shows the part of the screen it was on.</summary>
    internal bool Unreadable { get; private set; }

    /// <summary>What is recorded of the screen: the picked area where the window is now, or null while it
    /// is not on the screen.</summary>
    internal Win32.RECT? Place => Unreadable ? window.Area : source.Place is { } frame ? window.AreaAt(frame) : null;

    /// <summary>This grabber once the window has sent its first picture. Null when it sends none, which
    /// leaves the recorder to the screen.</summary>
    internal WindowGrabber? WhenReady(int milliseconds = 1500)
    {
        for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < milliseconds; Thread.Sleep(5))
            if (source.Read().Count > 0) return this;
        Unreadable = true;
        Dispose();
        return null;
    }

    public bool Grab(byte[] bgra)
    {
        var layers = source.Read();
        if (layers.Count == 0) return false;
        int wide = _left + layers[0].Picture.Width + _right, high = _top + layers[0].Picture.Height + _bottom;
        // MP4 takes even sizes only, so the video can be one line short of the window. Cutting that line
        // keeps the rest sharp.
        if (wide - width <= 1 && high - height <= 1)
        {
            Draw(layers, bgra, width, height, Math.Max(0, (width - wide) / 2) + _left, Math.Max(0, (height - high) / 2) + _top);
            return true;
        }
        if (_whole?.Width != wide || _whole.Height != high) _whole = new SceneFrame(wide, high);
        Draw(layers, _whole.Pixels, wide, high, _left, _top);
        _scaled ??= new SceneFrame(width, height);
        SceneCompositor.Draw(Fitted, _ => _whole, _scaled);
        Buffer.BlockCopy(_scaled.Pixels, 0, bgra, 0, _scaled.Pixels.Length);
        return true;
    }

    private static void Draw(IReadOnlyList<WindowLayer> layers, byte[] bgra, int width, int height, int left, int top)
    {
        var target = MemoryMarshal.Cast<byte, uint>(bgra.AsSpan(0, width * height * 4));
        target.Clear();
        for (int i = 0; i < layers.Count; i++)
        {
            var (picture, x, y) = layers[i];
            var pixels = MemoryMarshal.Cast<byte, uint>(picture.Pixels.AsSpan());
            (x, y) = (x + left, y + top);
            int from = Math.Max(0, -x), length = Math.Min(picture.Width, width - x) - from;
            if (length <= 0) continue;
            for (int row = Math.Max(0, -y); row < Math.Min(picture.Height, height - y); row++)
            {
                var source = pixels.Slice(row * picture.Width + from, length);
                var output = target.Slice((y + row) * width + x + from, length);
                // The colors are already multiplied by how opaque they are, so over black they stay as they are.
                if (i == 0) source.CopyTo(output);
                else
                    for (int p = 0; p < length; p++)
                        output[p] = source[p] >= 0xFF000000 ? source[p] : SceneCompositor.Over(source[p], output[p]);
            }
        }
        FeedPixels.MakeOpaque(bgra.AsSpan(0, width * height * 4));
    }

    public void Dispose() => source.Dispose();
}
