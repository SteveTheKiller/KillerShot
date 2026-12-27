using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using KillerShot.Capture;
using KillerShot.Native;

namespace KillerShot.Video;

/// <summary>
/// The windows around a live capture on Linux: an accent frame just outside the captured rectangle and
/// a small control card beside it. No Linux desktop can keep a window out of a capture, so the frame is
/// four thin strips outside the rectangle, which also leaves clicks inside it to the program beneath.
/// Wayland lets no program place a window, so there the frame is left out and the desktop puts the card.
/// </summary>
internal static class CaptureChromeWindows
{
    public const int FramePx = 3;

    /// <summary>Whether the card can end up in the recording: on Wayland the desktop puts it anywhere.</summary>
    public static bool BarIsRecorded => DesktopSession.IsWayland;

    /// <summary>The frame's top strip; it opens and closes the other three with it.</summary>
    public static Window Frame(Win32.RECT rect)
    {
        var top = Strip();
        if (DesktopSession.IsWayland)
        {
            top.Opened += (_, _) => top.Hide();
            return top;
        }
        var others = new[] { Strip(), Strip(), Strip() };
        Others.Add(top, others);
        top.Tag = rect;
        top.Opened += (_, _) => { foreach (var s in others) s.Show(); PlaceFrame(top, PlacedAt(top) ?? rect); };
        top.Closed += (_, _) => { foreach (var s in others) s.Close(); };
        return top;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Window, Window[]> Others = [];

    /// <summary>The rectangle a frame or bar was last put beside, which moves with a recorded window.</summary>
    private static Win32.RECT? PlacedAt(Window window) => window.Tag as Win32.RECT?;

    internal static void ShowFrame(Window frame, bool shown)
    {
        if (!Others.TryGetValue(frame, out var others)) return;   // Wayland shows none
        foreach (var strip in others.Prepend(frame))
        {
            if (!shown) { strip.Hide(); continue; }
            // A window manager forgets that a hidden window stays on top, and reads it again as the window
            // appears.
            strip.Topmost = false;
            strip.Topmost = true;
            strip.Show();
        }
    }

    private static Window Strip()
    {
        var strip = new Window
        {
            WindowStyle = WindowStyle.None, ShowInTaskbar = false, Topmost = true, ShowActivated = false,
            ResizeMode = ResizeMode.NoResize, Width = 10, Height = 10, Title = "KillerShot",
        };
        strip.SetResourceReference(Window.BackgroundProperty, "AccentFillBrush");
        return strip;
    }

    /// <summary>Puts the strips just outside <paramref name="r"/>, in physical pixels.</summary>
    internal static void PlaceFrame(Window top, Win32.RECT r)
    {
        if (!Others.TryGetValue(top, out var others)) return;
        top.Tag = r;
        int p = FramePx;
        Set(top, r.Left - p, r.Top - p, r.Width + p * 2, p);
        Set(others[0], r.Left - p, r.Bottom, r.Width + p * 2, p);
        Set(others[1], r.Left - p, r.Top, p, r.Height);
        Set(others[2], r.Right, r.Top, p, r.Height);
    }

    private static void Set(Window w, int x, int y, int width, int height)
    {
        var h = new WindowInteropHelper(w).Handle;
        if (h != IntPtr.Zero) Win32.SetWindowPos(h, Win32.HWND_TOPMOST, x, y, width, height, Win32.SWP_NOACTIVATE);
    }

    /// <summary>A themed card window for the controls, placed next to <paramref name="rect"/> once it has its size.</summary>
    public static Window Bar(UIElement content, Win32.RECT rect)
    {
        var card = new Border { BorderThickness = new Thickness(1), Child = content };
        card.SetResourceReference(Border.CornerRadiusProperty, "PanelCornerRadius");
        card.SetResourceReference(Border.BackgroundProperty, "OverlayWindowBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "OverlayEdgeBrush");
        var bar = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            ShowInTaskbar = false, Topmost = true, ShowActivated = false, ResizeMode = ResizeMode.NoResize,
            SizeToContent = SizeToContent.WidthAndHeight, Content = card, Title = "KillerShot",
        };
        bar.SetResourceReference(Window.FontFamilyProperty, "UiFont");
        // An X server with no compositor draws no transparency, so rounded corners would show the
        // window's own corners behind them; the card goes square there.
        bar.Opened += (_, _) =>
        {
            if (bar.ActualTransparencyLevel == Avalonia.Controls.WindowTransparencyLevel.None)
            {
                card.CornerRadius = new CornerRadius(0);
                bar.SetResourceReference(Window.BackgroundProperty, "OverlayWindowBrush");
            }
        };
        if (!DesktopSession.IsWayland) bar.Loaded += (_, _) => Place(bar, PlacedAt(bar) ?? rect);
        return bar;
    }

    /// <summary>A window to look at, near the bottom of a monitor, never activated. Wayland puts it where it likes.</summary>
    public static Window Notice(UIElement content, Win32.RECT monitor)
    {
        var notice = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            ShowInTaskbar = false, Topmost = true, ShowActivated = false, ResizeMode = ResizeMode.NoResize, Focusable = false,
            SizeToContent = SizeToContent.WidthAndHeight, Content = content, Title = "KillerShot",
        };
        if (!DesktopSession.IsWayland) notice.Loaded += (_, _) =>
        {
            var h = new WindowInteropHelper(notice).Handle;
            if (h == IntPtr.Zero) return;
            Win32.GetWindowRect(h, out var at);
            Win32.SetWindowPos(h, Win32.HWND_TOPMOST, monitor.Left + (monitor.Width - at.Width) / 2, monitor.Bottom - at.Height - monitor.Height * 9 / 100,
                0, 0, Win32.SWP_NOACTIVATE | 0x0001 /* SWP_NOSIZE */);
        };
        return notice;
    }

    public static Button Button(string text, Action click)
    {
        var b = new Button { Content = text, Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(4, 0, 0, 0), Focusable = false };
        b.SetResourceReference(FrameworkElement.StyleProperty, "OutlineButton");
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>Below the rectangle when there is room on its monitor, above it otherwise, and
    /// inside its bottom edge for a full-screen rectangle.</summary>
    public static void Place(Window bar, Win32.RECT rect)
    {
        bar.Tag = rect;
        var h = new WindowInteropHelper(bar).Handle;
        if (h == IntPtr.Zero) return;
        Win32.GetWindowRect(h, out var wr);
        int bw = wr.Width, bh = wr.Height;
        var mon = FrozenDesktop.EnumerateMonitors()
            .FirstOrDefault(m => m.Bounds.Contains(new Win32.POINT { X = rect.Left + rect.Width / 2, Y = rect.Top + rect.Height / 2 }))?.Bounds
            ?? rect;
        int x = Math.Clamp(rect.Left + (rect.Width - bw) / 2, mon.Left, Math.Max(mon.Left, mon.Right - bw));
        int y = rect.Bottom + FramePx + 8;
        if (y + bh > mon.Bottom) y = rect.Top - FramePx - 8 - bh;
        if (y < mon.Top) y = mon.Bottom - bh - 24;
        Win32.SetWindowPos(h, Win32.HWND_TOPMOST, x, y, 0, 0, Win32.SWP_NOACTIVATE | 0x0001 /* SWP_NOSIZE */);
    }
}

/// <summary>
/// GStreamer encodes on Linux, the way Media Foundation does on Windows: gst-launch-1.0 reads raw BGRA
/// frames on its standard input at a constant frame rate and sound from a named pipe, and writes H.264
/// and AAC into the MP4. A frame that arrives late is repeated and one that arrives early is dropped,
/// so the file keeps the recording's real time.
/// </summary>
internal sealed class Mp4Encoder : IVideoSink
{
    public const int MaxSide = 4096;
    public const int MaxMacroblocks = 36_864;

    private readonly string _path;
    private readonly double _bitsPerPixel;
    private readonly int _audioBitrate;
    private Process? _gst;
    private Stream? _video;
    private FileStream? _audio;
    private string? _fifo;
    private Task? _audioOpen;
    private int _fps, _frameBytes;
    private long _written, _audioFrames;
    private byte[]? _last;
    private readonly StringBuilder _log = new();
    private volatile Exception? _error;

    public Mp4Encoder(string path, double bitsPerPixel, int audioBitrate = 0, Func<Task>? transcodeFactory = null)
    {
        _path = path;
        _bitsPerPixel = bitsPerPixel;
        _audioBitrate = audioBitrate;
    }

    public int OutputWidth { get; private set; }
    public int OutputHeight { get; private set; }
    public int Dropped { get; private set; }
    public Exception? Error => _error;

    public Task StartAsync(int width, int height, int fps)
    {
        _fps = Math.Max(1, fps);
        _frameBytes = checked(width * height * 4);
        var (outW, outH) = OutputSize(width, height);
        OutputWidth = outW; OutputHeight = outH;
        int kbps = Math.Clamp((int)(_bitsPerPixel * outW * outH * _fps / 1000), 300, 60_000);
        var args = new List<string> { "-q", "-e", "fdsrc", "fd=0", $"blocksize={_frameBytes}", "!",
            "rawvideoparse", "format=bgra", $"width={width}", $"height={height}", $"framerate={_fps}/1", "!",
            "videoconvert", "!", "videoscale", "!", $"video/x-raw,format=I420,width={outW},height={outH}", "!" };
        args.AddRange(Gst.H264(kbps));
        args.AddRange(["!", "queue", "!", "mp4mux", "name=mux", "faststart=true", "!", "filesink", $"location={_path}"]);
        if (_audioBitrate > 0)
        {
            _fifo = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"killershot-{Environment.ProcessId}-{Guid.NewGuid():N}.pcm");
            if (mkfifo(_fifo, 0x180) != 0) throw new IOException("Could not make the sound pipe for the recording.");
            args.AddRange(["filesrc", $"location={_fifo}", "!", "rawaudioparse", "format=pcm", "pcm-format=s16le",
                $"sample-rate={AudioCapture.Rate}", $"num-channels={AudioCapture.Channels}", "!", "audioconvert", "!"]);
            args.AddRange(Aac(_audioBitrate));
            args.AddRange(["!", "aacparse", "!", "queue", "!", "mux."]);
        }
        var start = Gst.Launch();
        start.RedirectStandardInput = start.RedirectStandardError = start.RedirectStandardOutput = true;
        foreach (var a in args) start.ArgumentList.Add(a);
        try { _gst = Process.Start(start); }
        catch (System.ComponentModel.Win32Exception) { throw new InvalidOperationException(Gst.Missing); }
        if (_gst == null) throw new InvalidOperationException(Gst.Missing);
        _gst.ErrorDataReceived += (_, e) => { if (e.Data is { Length: > 0 } line) lock (_log) _log.AppendLine(line); };
        _gst.OutputDataReceived += (_, e) => { if (e.Data is { Length: > 0 } line) lock (_log) _log.AppendLine(line); };
        _gst.BeginErrorReadLine();
        _gst.BeginOutputReadLine();
        _video = _gst.StandardInput.BaseStream;
        // Opening a named pipe for writing waits for its reader, so it opens beside the video.
        if (_fifo != null)
        {
            _audioOpen = Task.Run(() => _audio = new FileStream(_fifo, FileMode.Open, FileAccess.Write, FileShare.ReadWrite, 1 << 16));
            _ = _gst.WaitForExitAsync().ContinueWith(_ => ReleaseAudio(), TaskScheduler.Default);
        }
        return Task.CompletedTask;
    }

    // GStreamer can quit without ever opening the sound pipe, and the open for writing would wait for good.
    // Opening both ends at once never waits, and it lets the other open through.
    private void ReleaseAudio()
    {
        if (_audioOpen is not { IsCompleted: false } open) return;
        try
        {
            using var both = new FileStream(_fifo!, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
            open.Wait(TimeSpan.FromSeconds(5));
        }
        catch (Exception error) when (error is IOException or AggregateException) { }
    }

    // What is still buffered can't go to a GStreamer that has quit.
    private void CloseAudio()
    {
        try { _audio?.Dispose(); } catch (IOException error) { _error ??= Failed(error); }
    }

    public void AddFrame(byte[] bgra, TimeSpan timestamp)
    {
        if (_video == null || _error != null) return;
        long due = (long)Math.Round(timestamp.TotalSeconds * _fps) + 1;
        if (due <= _written) { Dropped++; return; }
        try
        {
            // A late frame keeps time by repeating the one before it.
            while (_written < due - 1 && _last != null) { _video.Write(_last, 0, _frameBytes); _written++; }
            _video.Write(bgra, 0, _frameBytes);
            _written++;
            _last ??= new byte[_frameBytes];
            Buffer.BlockCopy(bgra, 0, _last, 0, _frameBytes);
        }
        catch (IOException error) { _error = Failed(error); }
    }

    public void AddAudio(byte[] pcm, TimeSpan timestamp)
    {
        if (_fifo == null || _error != null) return;
        try
        {
            _audioOpen?.Wait(TimeSpan.FromSeconds(10));
            if (_audio == null) return;
            long at = (long)(timestamp.TotalSeconds * AudioCapture.Rate);
            if (at > _audioFrames)
            {
                _audio.Write(new byte[(at - _audioFrames) * AudioCapture.Channels * 2]);
                _audioFrames = at;
            }
            _audio.Write(pcm);
            _audioFrames += pcm.Length / (AudioCapture.Channels * 2);
        }
        catch (IOException error) { _error = Failed(error); }
    }

    public async Task FinishAsync(TimeSpan duration)
    {
        if (_gst == null) return;
        try
        {
            long due = (long)Math.Round(duration.TotalSeconds * _fps);
            while (_written < due && _last != null) { _video!.Write(_last, 0, _frameBytes); _written++; }
            _video?.Flush();
        }
        catch (IOException error) { _error ??= Failed(error); }
        _video?.Dispose();
        if (_audioOpen != null)
        {
            try { await _audioOpen.WaitAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(false); }
            catch (TimeoutException) { await Task.Run(ReleaseAudio).ConfigureAwait(false); }
            catch (IOException error) { _error ??= Failed(error); }
            // An MP4 with an empty sound track can't be played, so a recording that got no sound has a moment of silence.
            if (_audioFrames == 0) AddAudio(new byte[AudioCapture.Rate / 10 * AudioCapture.Channels * 2], TimeSpan.Zero);
            CloseAudio();
        }
        await _gst.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60)).ConfigureAwait(false);
        if (_gst.ExitCode != 0) _error ??= Failed(null);
        if (_error != null) throw _error;
    }

    private InvalidOperationException Failed(Exception? inner)
    {
        string detail;
        lock (_log) detail = _log.ToString().Trim();
        return new InvalidOperationException(Services.LocaleManager.Loc("Str_Gst_Failed") + (detail.Length > 0 ? " " + detail : ""), inner);
    }

    private static string[] Aac(int bitrate)
    {
        if (Gst.Has("avenc_aac")) return ["avenc_aac", $"bitrate={bitrate}"];
        if (Gst.Has("fdkaacenc")) return ["fdkaacenc", $"bitrate={bitrate}"];
        if (Gst.Has("voaacenc")) return ["voaacenc", $"bitrate={bitrate}"];
        throw new InvalidOperationException(Gst.Needs("gstreamer1.0-libav (AAC)"));
    }

    public void Dispose()
    {
        try { if (_gst is { HasExited: false }) _gst.Kill(); } catch (InvalidOperationException) { }
        ReleaseAudio();
        _gst?.Dispose();
        CloseAudio();
        if (_fifo != null) try { File.Delete(_fifo); } catch (IOException) { }
    }

    [DllImport("libc", SetLastError = true)] private static extern int mkfifo(string path, uint mode);

    // The same sizing as the Windows encoder's, so the size the recording settings show is the size the file has.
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
