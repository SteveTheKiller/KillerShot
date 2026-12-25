using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using KillerShot.Capture;

namespace KillerShot.Scenes;

/// <summary>
/// A webcam on Linux: a video4linux capture device. Its formats come straight from the driver, the
/// best is picked as on Windows, and GStreamer reads it and hands back BGRA pictures on a pipe.
/// </summary>
internal sealed unsafe class WebcamFeed(string target) : SceneFeed
{
    /// <summary>What KillerShot's own camera is called. Offering it here would feed it its own picture.</summary>
    internal const string OwnCameraName = "KillerShot";

    private const int ReadOnly = 0, NonBlocking = 0x800;
    private const uint QueryCap = 0x80685600, EnumFormat = 0xC0405602, EnumSizes = 0xC02C564A, EnumIntervals = 0xC034564B;
    // The controls, from videodev2.h and v4l2-controls.h.
    private const int ReadWrite = 2, ManualMode = 1;
    private const uint QueryControl = 0xC0445624, QueryMenu = 0xC02C5625, GetControl = 0xC008561B, SetControl = 0xC008561C;
    private const uint ExposureMode = 0x009A0901, ExposureTime = 0x009A0902, Disabled = 0x1, ReadOnlyControl = 0x4;
    private const uint CaptureCap = 0x1, DeviceCaps = 0x80000000, Discrete = 1, CaptureType = 1;
    private const uint Yuyv = 0x56595559, Mjpeg = 0x47504A4D, Nv12 = 0x3231564E;

    [DllImport("libc", SetLastError = true)] private static extern int open(string path, int flags);
    [DllImport("libc")] private static extern int close(int fd);
    [DllImport("libc", SetLastError = true)] private static extern int ioctl(int fd, nuint request, void* data);

    private Process? _gst;
    private Stream? _pipe;
    private int _width, _height, _automatic;
    private string _node = "";
    private readonly StringBuilder _log = new();

    internal static bool IsOwn(string name) =>
        name == OwnCameraName || name.StartsWith(OwnCameraName + " (", StringComparison.Ordinal);

    /// <summary>The webcams on this PC, without KillerShot's own camera.</summary>
    internal static IReadOnlyList<Webcam> Available()
    {
        var list = new List<Webcam>();
        try
        {
            foreach (var dir in Directory.EnumerateDirectories("/sys/class/video4linux").Order(StringComparer.Ordinal))
            {
                string node = "/dev/" + Path.GetFileName(dir);
                string name = Read(Path.Combine(dir, "name")) ?? node;
                // A webcam often lists a second node for its metadata; index 0 is the picture.
                if ((Read(Path.Combine(dir, "index")) ?? "0") != "0" || IsOwn(name) || !Captures(node)) continue;
                list.Add(new Webcam(name, Stable(node)));
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return list;
    }

    private static string? Read(string path)
    {
        try { return File.Exists(path) ? File.ReadAllText(path).Trim() : null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    /// <summary>The device's by-id link, which stays the same when cameras are plugged in another
    /// order, or the node itself when it has none.</summary>
    private static string Stable(string node)
    {
        try
        {
            if (Directory.Exists("/dev/v4l/by-id"))
                foreach (var link in Directory.EnumerateFiles("/dev/v4l/by-id").Order(StringComparer.Ordinal))
                    if (new FileInfo(link).ResolveLinkTarget(true)?.FullName == node) return link;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return node;
    }

    /// <summary>Whether the device gives pictures now. A loopback device only does while something writes to it.</summary>
    private static bool Captures(string node)
    {
        int fd = open(node, ReadOnly | NonBlocking);
        if (fd < 0) return false;
        try
        {
            var cap = stackalloc byte[104];
            if (ioctl(fd, QueryCap, cap) != 0) return false;
            uint all = *(uint*)(cap + 84), device = *(uint*)(cap + 88);
            return (((all & DeviceCaps) != 0 ? device : all) & CaptureCap) != 0;
        }
        finally { close(fd); }
    }

    /// <summary>Each format, size and rate the driver lists, with its fourcc.</summary>
    private static List<(WebcamFormat Format, uint FourCc, uint Num, uint Den)> Formats(string node)
    {
        var list = new List<(WebcamFormat, uint, uint, uint)>();
        int fd = open(node, ReadOnly | NonBlocking);
        if (fd < 0) return list;
        try
        {
            var fmt = stackalloc byte[64];
            var size = stackalloc byte[44];
            var rate = stackalloc byte[52];
            for (uint f = 0; f < 64; f++)
            {
                new Span<byte>(fmt, 64).Clear();
                *(uint*)fmt = f;
                *(uint*)(fmt + 4) = CaptureType;
                if (ioctl(fd, EnumFormat, fmt) != 0) break;
                uint fourcc = *(uint*)(fmt + 44);
                if (fourcc is not (Yuyv or Mjpeg or Nv12)) continue;
                for (uint s = 0; s < 64; s++)
                {
                    new Span<byte>(size, 44).Clear();
                    *(uint*)size = s;
                    *(uint*)(size + 4) = fourcc;
                    if (ioctl(fd, EnumSizes, size) != 0 || *(uint*)(size + 8) != Discrete) break;
                    uint w = *(uint*)(size + 12), h = *(uint*)(size + 16);
                    for (uint r = 0; r < 32; r++)
                    {
                        new Span<byte>(rate, 52).Clear();
                        *(uint*)rate = r;
                        *(uint*)(rate + 4) = fourcc;
                        *(uint*)(rate + 8) = w;
                        *(uint*)(rate + 12) = h;
                        if (ioctl(fd, EnumIntervals, rate) != 0 || *(uint*)(rate + 16) != Discrete) break;
                        uint num = *(uint*)(rate + 20), den = *(uint*)(rate + 24);
                        if (num > 0 && den > 0) list.Add((new WebcamFormat((int)w, (int)h, den / (double)num, fourcc == Mjpeg), fourcc, num, den));
                    }
                }
            }
        }
        finally { close(fd); }
        return list;
    }

    protected override void Open()
    {
        string node = target.Length > 0 ? target : Available().FirstOrDefault()?.Target ?? throw new SceneFeedException(FeedProblem.Missing);
        if (!File.Exists(node)) throw new SceneFeedException(FeedProblem.Missing);
        _node = node;
        Gst.Require("v4l2src");
        var formats = Formats(node);
        int best = WebcamFormat.Best(formats.Select(f => f.Format).ToList());
        if (best < 0) throw new SceneFeedException(FeedProblem.Other);
        var (format, fourcc, num, den) = formats[best];
        _width = format.Width;
        _height = format.Height;
        string caps = fourcc switch
        {
            Mjpeg => $"image/jpeg,width={_width},height={_height},framerate={den}/{num}",
            Nv12 => $"video/x-raw,format=NV12,width={_width},height={_height},framerate={den}/{num}",
            _ => $"video/x-raw,format=YUY2,width={_width},height={_height},framerate={den}/{num}",
        };
        var args = new List<string> { "-q", "v4l2src", $"device={node}", "!", caps, "!" };
        if (fourcc == Mjpeg) args.AddRange(["jpegdec", "!"]);
        args.AddRange(["videoconvert", "n-threads=0", "!", $"video/x-raw,format=BGRA,width={_width},height={_height}", "!", "fdsink", "fd=1", "sync=false"]);
        var start = new ProcessStartInfo("gst-launch-1.0") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) start.ArgumentList.Add(a);
        lock (_log) _log.Clear();
        try { _gst = Process.Start(start); }
        catch (System.ComponentModel.Win32Exception) { throw new InvalidOperationException(Gst.Missing); }
        if (_gst == null) throw new InvalidOperationException(Gst.Missing);
        _gst.ErrorDataReceived += (_, e) => { if (e.Data is { Length: > 0 } line) lock (_log) _log.AppendLine(line); };
        _gst.BeginErrorReadLine();
        _pipe = _gst.StandardOutput.BaseStream;
    }

    /// <summary>A control's lowest, highest and usual value, or null when the webcam doesn't have it.</summary>
    private static (int Least, int Most, int Usual)? Control(int fd, uint id)
    {
        var query = stackalloc byte[68];
        new Span<byte>(query, 68).Clear();
        *(uint*)query = id;
        if (ioctl(fd, QueryControl, query) != 0 || (*(uint*)(query + 56) & (Disabled | ReadOnlyControl)) != 0) return null;
        return (*(int*)(query + 40), *(int*)(query + 44), *(int*)(query + 52));
    }

    private static bool Offers(int fd, int mode)
    {
        var item = stackalloc byte[44];
        new Span<byte>(item, 44).Clear();
        *(uint*)item = ExposureMode;
        *(uint*)(item + 4) = (uint)mode;
        return ioctl(fd, QueryMenu, item) == 0;
    }

    private static bool Put(int fd, uint id, int value)
    {
        var control = stackalloc int[2] { (int)id, value };
        return ioctl(fd, SetControl, control) == 0;
    }

    protected override CameraExposure? ReadExposure()
    {
        int fd = open(_node, ReadWrite | NonBlocking);
        if (fd < 0) return null;
        try
        {
            if (Control(fd, ExposureMode) is not { } modes || Control(fd, ExposureTime) is not { } time || time.Most <= time.Least || !Offers(fd, ManualMode)) return null;
            // Most webcams call automatic "aperture priority", because their aperture can't change.
            var now = stackalloc int[2] { (int)ExposureMode, 0 };
            int found = ioctl(fd, GetControl, now) == 0 ? now[1] : ManualMode;
            foreach (int mode in new[] { found, modes.Usual, 3, 0 })
                if (mode != ManualMode && Offers(fd, mode))
                {
                    _automatic = mode;
                    return CameraExposure.FromTenths(time.Least, time.Most, time.Usual);
                }
            return null;
        }
        finally { close(fd); }
    }

    protected override void SetExposure(double? value)
    {
        int fd = open(_node, ReadWrite | NonBlocking);
        if (fd < 0) return;
        try
        {
            // The time can only be set once the webcam no longer picks it itself.
            if (value is not { } fix) Put(fd, ExposureMode, _automatic);
            else if (Put(fd, ExposureMode, ManualMode)) Put(fd, ExposureTime, CameraExposure.ToTenths(fix));
        }
        finally { close(fd); }
    }

    protected override bool Read()
    {
        var frame = Begin(_width, _height);
        var pixels = frame.Pixels;
        int got = 0;
        while (got < pixels.Length)
        {
            int n = _pipe!.Read(pixels, got, pixels.Length - got);
            if (n <= 0) throw Ended();
            got += n;
        }
        FeedPixels.MakeOpaque(pixels);
        Publish();
        return true;
    }

    /// <summary>Why GStreamer stopped, as the page puts it: another app has the camera, it is not
    /// allowed, or it went away.</summary>
    private SceneFeedException Ended()
    {
        _gst?.WaitForExit(1000);
        string text;
        lock (_log) text = _log.ToString();
        return new SceneFeedException(
            text.Contains("busy", StringComparison.OrdinalIgnoreCase) ? FeedProblem.InUse
            : text.Contains("Permission denied", StringComparison.OrdinalIgnoreCase) ? FeedProblem.Blocked
            : text.Contains("No such", StringComparison.OrdinalIgnoreCase) || text.Contains("does not exist", StringComparison.OrdinalIgnoreCase) ? FeedProblem.Missing
            : FeedProblem.Other);
    }

    protected override void ForceClose() => Kill();

    protected override void Close() => Kill();

    private void Kill()
    {
        var gst = Interlocked.Exchange(ref _gst, null);
        if (gst == null) return;
        try { if (!gst.HasExited) gst.Kill(); } catch (InvalidOperationException) { }
        gst.WaitForExit(2000);
        gst.Dispose();
        _pipe = null;
    }
}
