using System.Diagnostics;
using System.Runtime.InteropServices;
using KillerShot.Native;
using KillerShot.Services;
using Microsoft.Win32.SafeHandles;
using Tmds.DBus.Protocol;

namespace KillerShot.Capture;

/// <summary>
/// A recording's frames on Wayland, which lets no program read the screen itself. The ScreenCast portal
/// (org.freedesktop.portal.ScreenCast) asks the person to share a screen, the first time only: its
/// restore token is kept, so later recordings start without the dialog. The portal hands back a
/// PipeWire stream, and GStreamer's pipewiresrc reads it in a child process that writes BGRA frames of
/// the recorded rectangle to a pipe. A reader thread keeps the newest one, because the desktop only
/// sends a frame when something on the screen changes; Grab copies it for each tick of the recording.
/// </summary>
internal sealed class ScreenCastStream : IDisposable
{
    private const string Interface = "org.freedesktop.portal.ScreenCast";
    private const string TokenKey = "ScreenCastRestoreToken";
    private readonly DBusConnection _bus;
    private readonly SafeFileHandle _remote;
    private readonly Task _over;
    private readonly Process _gst;
    private readonly Thread _reader;
    private readonly object _gate = new();
    private readonly byte[] _latest;
    private bool _have;
    private volatile bool _closed;

    public int Width { get; }
    public int Height { get; }

    /// <param name="over">Done once the desktop has closed the sharing session.</param>
    /// <param name="crop">What to record, in the pixels of the desktop's picture.</param>
    /// <param name="place">Where the shared screen or window lies in that picture.</param>
    private ScreenCastStream(DBusConnection bus, SafeFileHandle remote, Task over, uint node, Win32.RECT crop, Win32.RECT place)
    {
        _over = over;
        _bus = bus;
        _remote = remote;
        // The encoder was sized from the same rectangle, so the frames match it exactly.
        Width = crop.Width;
        Height = crop.Height;
        _latest = new byte[Width * Height * 4];
        int left = Math.Clamp(crop.Left - place.Left, 0, place.Width), top = Math.Clamp(crop.Top - place.Top, 0, place.Height);
        int right = Math.Clamp(place.Width - left - Width, 0, place.Width), bottom = Math.Clamp(place.Height - top - Height, 0, place.Height);
        int fd = (int)remote.DangerousGetHandle();
        Inheritable(fd);
        var start = Gst.Launch();
        start.RedirectStandardInput = start.RedirectStandardOutput = start.RedirectStandardError = true;
        foreach (var arg in new[]
        {
            "-q", "pipewiresrc", $"fd={fd}", $"path={node}", "always-copy=true", "!", "videoconvert", "!",
            // The portal gives a size in Wayland's layout and the frames come in the screen's own pixels, so
            // they are brought to the picture's size before the cut. They already have it on most desktops.
            "videoscale", "add-borders=false", "!", $"video/x-raw,width={place.Width},height={place.Height},pixel-aspect-ratio=1/1", "!",
            "videocrop", $"left={left}", $"top={top}", $"right={right}", $"bottom={bottom}", "!",
            "videoscale", "!", "videoconvert", "!", $"video/x-raw,format=BGRA,width={Width},height={Height}", "!", "fdsink", "fd=1", "sync=false",
            // Nothing is ever written to its input. If KillerShot is killed that pipe closes, typefind fails on the
            // empty stream, and the program ends instead of staying behind with the screen.
            "fdsrc", "fd=0", "!", "typefind",
        }) start.ArgumentList.Add(arg);
        _gst = Process.Start(start) ?? throw new InvalidOperationException(Gst.Missing);
        _gst.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) Console.Error.WriteLine("KillerShot: pipewiresrc: " + e.Data); };
        _gst.BeginErrorReadLine();
        _reader = new Thread(ReadFrames) { IsBackground = true, Name = "KillerShot screencast" };
        _reader.Start();
    }

    /// <summary>Asks the portal for the screen <paramref name="rect"/> is on and starts reading it.
    /// Throws InvalidOperationException with a sentence for the person when sharing is refused or
    /// GStreamer cannot read PipeWire, and WrongScreenException when the shared screen is another one.</summary>
    public static ScreenCastStream Open(Win32.RECT rect, bool cursor)
    {
        // With one screen there is nothing to tell apart. With more, each keeps its own permission, because
        // the desktop gives back the screen that was shared before without asking again.
        var screens = FrozenDesktop.LastMonitors;
        if (screens.Count < 2) return OpenAsync(rect, cursor, 1, TokenKey).GetAwaiter().GetResult()!;
        Win32.RECT? on = screens.FirstOrDefault(m => Holds(m.Bounds, rect))?.Bounds;
        string key = TokenKey + (on is { } at ? $".{at.Left},{at.Top},{at.Width},{at.Height}" : ".all");
        if (OpenAsync(rect, cursor, 1, key, on, check: true).GetAwaiter().GetResult() is { } stream) return stream;
        if (on == null) throw new WrongScreenException("A Wayland desktop shares one screen at a time, so a recording can't cover more than one.");
        // The permission that was kept brought the wrong screen back, or the person chose it. Ask once more.
        return OpenAsync(rect, cursor, 1, key, on, check: true).GetAwaiter().GetResult()
            ?? throw new WrongScreenException("The screen you shared isn't the one to record. Choose the screen the picked area is on.");
    }

    /// <summary>Whether a screen holds all of an area, give or take the rounding a scaled screen brings.</summary>
    internal static bool Holds(Win32.RECT screen, Win32.RECT area) => area.Left >= screen.Left - 4 && area.Top >= screen.Top - 4
        && area.Right <= screen.Right + 4 && area.Bottom <= screen.Bottom + 4;

    /// <summary>Asks the portal for one window, which the person picks in the desktop's own dialog the
    /// first time. Its restore token is kept under <paramref name="tokenKey"/>, so the same window comes
    /// back later without the dialog. Read it with GrabWindow.</summary>
    public static ScreenCastStream OpenWindow(string tokenKey, bool cursor) => OpenAsync(null, cursor, 2, tokenKey).GetAwaiter().GetResult()!;

    /// <summary>The desktop stopped sending: the window closed, or sharing was ended from the desktop.</summary>
    public bool Ended => _closed || _over.IsCompleted || _gst.HasExited;

    /// <param name="on">The screen the area is on, for a desktop that does not say where the shared one is.</param>
    /// <param name="check">Whether to look that the shared screen holds the area. When it does not, the answer is null and its permission is forgotten.</param>
    private static async Task<ScreenCastStream?> OpenAsync(Win32.RECT? area, bool cursor, uint types, string tokenKey, Win32.RECT? on = null, bool check = false)
    {
        Gst.Require("pipewiresrc");
        var bus = await Portal.ConnectAsync().ConfigureAwait(false);
        try
        {
            string token = Portal.Token();
            var created = await Portal.RequestAsync(bus, token, CreateSession(bus, token), TimeSpan.FromSeconds(30)).ConfigureAwait(false);
            string session = created.TryGetValue("session_handle", out var h) ? Portal.Text(h) ?? "" : "";
            if (session.Length == 0) throw new InvalidOperationException("The desktop opened no screen sharing session.");
            // Stopping from the desktop's own sharing button closes the session and leaves pipewiresrc running.
            var over = new TaskCompletionSource();
            await bus.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Path = session, Interface = "org.freedesktop.portal.Session", Member = "Closed" },
                static (_, _) => true, (Exception? _, bool _, object? _, object? _) => over.TrySetResult(), null, null, false, ObserverFlags.None).ConfigureAwait(false);
            token = Portal.Token();
            await Portal.RequestAsync(bus, token, SelectSources(bus, session, token, cursor, types, tokenKey), TimeSpan.FromSeconds(30)).ConfigureAwait(false);
            token = Portal.Token();
            // The sharing dialog waits on the person, the first time.
            var started = await Portal.RequestAsync(bus, token, Start(bus, session, token), TimeSpan.FromMinutes(5)).ConfigureAwait(false);
            var (node, w, hgt, position) = FirstStream(started);
            bool told = position != null && w > 0 && hgt > 0;
            var (x, y) = position ?? (0, 0);
            if (check && (told ? !Holds(FrozenDesktop.InPicture(new Win32.RECT(x, y, x + w, y + hgt)), area!.Value) : on == null))
            {
                Settings.Set(tokenKey, "");
                bus.Dispose();   // closing the connection closes the portal session
                return null;
            }
            // A permission for a screen nobody named is not kept: it could bring the wrong one back for good.
            if ((told || !check) && started.TryGetValue("restore_token", out var keep) && Portal.Text(keep) is { Length: > 0 } restore)
                Settings.Set(tokenKey, restore);
            var remote = await bus.CallMethodAsync(OpenRemote(bus, session),
                static (m, _) => m.GetBodyReader().ReadHandle<SafeFileHandle>()!, null).ConfigureAwait(false);
            bool sized = w > 0 && hgt > 0;
            if (area is { } only && check && !told && on is { } screen)
                return new ScreenCastStream(bus, remote, over.Task, node, only, screen);
            if (area is { } rect)
                return new ScreenCastStream(bus, remote, over.Task, node, rect, sized ? FrozenDesktop.InPicture(new Win32.RECT(x, y, x + w, y + hgt))
                    : new Win32.RECT(0, 0, Math.Max(rect.Right, 2), Math.Max(rect.Bottom, 2)));
            // GNOME sends a window in a picture as big as its screen, clear around the window, and the size
            // is the screen's. GrabWindow finds the window in it. KDE sends the window alone.
            if (!sized) { remote.Dispose(); throw new InvalidOperationException("The desktop shared a window without its size."); }
            var place = FrozenDesktop.InPicture(new Win32.RECT(0, 0, w, hgt));
            var whole = new Win32.RECT(0, 0, place.Width, place.Height);
            return new ScreenCastStream(bus, remote, over.Task, node, whole, whole);
        }
        catch { bus.Dispose(); throw; }
    }

    /// <summary>The shared stream, its size, and its place when the desktop gives one.</summary>
    private static (uint Node, int W, int H, (int X, int Y)? Place) FirstStream(Dictionary<string, VariantValue> results)
    {
        if (!results.TryGetValue("streams", out var streams) || streams.Type != VariantValueType.Array || streams.Count == 0)
            throw new InvalidOperationException("The desktop shared no screen.");
        var first = streams.GetItem(0);
        uint node = first.GetItem(0).GetUInt32();
        int w = 0, h = 0;
        (int, int)? place = null;
        var props = first.GetItem(1);
        for (int i = 0; i < props.Count; i++)
        {
            var entry = props.GetDictionaryEntry(i);
            var v = entry.Value;
            if (v.Type != VariantValueType.Struct || v.Count < 2) continue;
            switch (entry.Key.GetString())
            {
                case "size": w = v.GetItem(0).GetInt32(); h = v.GetItem(1).GetInt32(); break;
                case "position": place = (v.GetItem(0).GetInt32(), v.GetItem(1).GetInt32()); break;
            }
        }
        return (node, w, h, place);
    }

    private void ReadFrames()
    {
        var stream = _gst.StandardOutput.BaseStream;
        var frame = new byte[_latest.Length];
        try
        {
            while (!_closed)
            {
                int got = 0;
                while (got < frame.Length)
                {
                    int n = stream.Read(frame, got, frame.Length - got);
                    if (n <= 0) return;
                    got += n;
                }
                lock (_gate) { Buffer.BlockCopy(frame, 0, _latest, 0, frame.Length); _have = true; }
            }
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException) { }
    }

    /// <summary>Copies the newest frame; false until the desktop has sent one, and once it has stopped
    /// sending, so a recording ends there instead of going on with a still picture.</summary>
    public bool Grab(byte[] bgra)
    {
        lock (_gate)
        {
            if (!_have || Ended) return false;
            if (bgra.Length == _latest.Length) Buffer.BlockCopy(_latest, 0, bgra, 0, _latest.Length);
            return true;
        }
    }

    /// <summary>Copies the window out of the newest frame, into a buffer <paramref name="begin"/> gives for
    /// its width and height, which change when the window is resized. False while there is none.</summary>
    public bool GrabWindow(Func<int, int, byte[]> begin)
    {
        lock (_gate)
        {
            if (!_have || Ended) return false;
            var window = WindowIn(_latest, Width, Height);
            if (window.IsEmpty) return false;
            var bgra = begin(window.Width, window.Height);
            int row = window.Width * 4;
            for (int y = 0; y < window.Height; y++)
                Buffer.BlockCopy(_latest, ((window.Top + y) * Width + window.Left) * 4, bgra, y * row, row);
            return true;
        }
    }

    /// <summary>Where the window lies in a frame that is clear around it. Its shadow is in the frame too, but
    /// is never as solid as a title bar or text, so the first look is for solid pixels. A see-through background,
    /// such as a terminal's, is as faint as a shadow, and is told from one in <see cref="WithBackground"/>.</summary>
    internal static Win32.RECT WindowIn(byte[] bgra, int width, int height)
    {
        const byte Solid = 160, Any = 1;
        var found = Bounds(Solid);
        return found.IsEmpty ? Bounds(Any) : WithBackground(bgra, width, height, found);

        Win32.RECT Bounds(byte least)
        {
            bool Seen(int x, int y) => bgra[(y * width + x) * 4 + 3] >= least;
            bool RowHas(int y) { for (int x = 0; x < width; x++) if (Seen(x, y)) return true; return false; }
            int top = 0, bottom = height;
            while (top < bottom && !RowHas(top)) top++;
            while (bottom > top && !RowHas(bottom - 1)) bottom--;
            if (top == bottom) return new Win32.RECT(0, 0, 0, 0);
            int left = width, right = 0;
            for (int y = top; y < bottom; y++)
            {
                for (int x = 0; x < left; x++) if (Seen(x, y)) { left = x; break; }
                for (int x = width - 1; x >= right; x--) if (Seen(x, y)) { right = x + 1; break; }
            }
            return new Win32.RECT(left, top, right, bottom);
        }
    }

    /// <summary>Grows the solid part of a window over its see-through background. The background is equally faint
    /// from line to line, where a shadow fades, so only a run of equal lines counts as one. Without such a run the
    /// window has no see-through background and stays as it was found.</summary>
    private static Win32.RECT WithBackground(byte[] bgra, int width, int height, Win32.RECT solid)
    {
        const int Run = 8, Faintest = 32, Samples = 64;
        int left = solid.Left, top = solid.Top, right = solid.Right, bottom = solid.Bottom;
        Span<int> counts = stackalloc int[256];

        int background = -1;
        for (int side = 0; side < 4 && background < 0; side++)
        {
            int first = Outside(side, 0, counts), n = 1;
            if (first < Faintest) continue;
            while (n < Run && Outside(side, n, counts) == first) n++;
            if (n == Run) background = first;
        }
        if (background < 0) return solid;

        for (bool grew = true; grew;)
        {
            grew = false;
            for (int side = 0; side < 4; side++)
            {
                int n = 0;
                while (Outside(side, n, counts) == background) n++;
                // Some windows end in a brighter line of their own.
                if (Outside(side, n, counts) > background && Outside(side, n + 1, counts) < background) n++;
                if (n == 0) continue;
                grew = true;
                if (side == 0) top -= n; else if (side == 1) bottom += n; else if (side == 2) left -= n; else right += n;
            }
        }
        return new Win32.RECT(left, top, right, bottom);

        // How solid most of a line is, n lines out from one side of the window so far; -1 if no one value fills
        // over half of it or the frame ends there.
        int Outside(int side, int n, Span<int> seen)
        {
            bool row = side < 2;
            int at = side switch { 0 => top - 1 - n, 1 => bottom + n, 2 => left - 1 - n, _ => right + n };
            if (at < 0 || at >= (row ? height : width)) return -1;
            int from = row ? left : top, length = (row ? right : bottom) - from, take = Math.Min(length, Samples);
            seen.Clear();
            for (int i = 0; i < take; i++)
            {
                int along = from + (int)((long)i * length / take);
                int alpha = bgra[(row ? at * width + along : along * width + at) * 4 + 3];
                if (++seen[alpha] * 2 > take) return alpha;
            }
            return -1;
        }
    }

    public void Dispose()
    {
        _closed = true;
        try { if (!_gst.HasExited) _gst.Kill(); } catch (InvalidOperationException) { }
        _gst.Dispose();
        _remote.Dispose();
        _bus.Dispose();   // closing the connection closes the portal session
    }

    private static MessageBuffer CreateSession(DBusConnection bus, string token)
    {
        var w = bus.GetMessageWriter();
        try
        {
            w.WriteMethodCallHeader(Portal.Bus, Portal.Path, Interface, "CreateSession", "a{sv}", MessageFlags.None);
            var d = w.WriteDictionaryStart();
            w.WriteDictionaryEntryStart(); w.WriteString("handle_token"); w.WriteVariantString(token);
            w.WriteDictionaryEntryStart(); w.WriteString("session_handle_token"); w.WriteVariantString(Portal.Token());
            w.WriteDictionaryEnd(d);
            return w.CreateMessage();
        }
        finally { w.Dispose(); }
    }

    private static MessageBuffer SelectSources(DBusConnection bus, string session, string token, bool cursor, uint types, string tokenKey)
    {
        var w = bus.GetMessageWriter();
        try
        {
            w.WriteMethodCallHeader(Portal.Bus, Portal.Path, Interface, "SelectSources", "oa{sv}", MessageFlags.None);
            w.WriteObjectPath(session);
            var d = w.WriteDictionaryStart();
            w.WriteDictionaryEntryStart(); w.WriteString("handle_token"); w.WriteVariantString(token);
            w.WriteDictionaryEntryStart(); w.WriteString("types"); w.WriteVariantUInt32(types);        // 1 a monitor, 2 a window
            w.WriteDictionaryEntryStart(); w.WriteString("multiple"); w.WriteVariantBool(false);
            w.WriteDictionaryEntryStart(); w.WriteString("cursor_mode"); w.WriteVariantUInt32(cursor ? 2u : 1u);   // drawn into the frames, or hidden
            w.WriteDictionaryEntryStart(); w.WriteString("persist_mode"); w.WriteVariantUInt32(2);     // until revoked
            if (Settings.Get(tokenKey) is { Length: > 0 } restore)
            {
                w.WriteDictionaryEntryStart(); w.WriteString("restore_token"); w.WriteVariantString(restore);
            }
            w.WriteDictionaryEnd(d);
            return w.CreateMessage();
        }
        finally { w.Dispose(); }
    }

    private static MessageBuffer Start(DBusConnection bus, string session, string token)
    {
        var w = bus.GetMessageWriter();
        try
        {
            w.WriteMethodCallHeader(Portal.Bus, Portal.Path, Interface, "Start", "osa{sv}", MessageFlags.None);
            w.WriteObjectPath(session);
            w.WriteString("");
            var d = w.WriteDictionaryStart();
            w.WriteDictionaryEntryStart(); w.WriteString("handle_token"); w.WriteVariantString(token);
            w.WriteDictionaryEnd(d);
            return w.CreateMessage();
        }
        finally { w.Dispose(); }
    }

    private static MessageBuffer OpenRemote(DBusConnection bus, string session)
    {
        var w = bus.GetMessageWriter();
        try
        {
            w.WriteMethodCallHeader(Portal.Bus, Portal.Path, Interface, "OpenPipeWireRemote", "oa{sv}", MessageFlags.None);
            w.WriteObjectPath(session);
            w.WriteDictionaryEnd(w.WriteDictionaryStart());
            return w.CreateMessage();
        }
        finally { w.Dispose(); }
    }

    // The portal's PipeWire socket arrives close-on-exec; the GStreamer child needs it open.
    [DllImport("libc", SetLastError = true)] private static extern int fcntl(int fd, int cmd, int arg);
    private static void Inheritable(int fd)
    {
        const int F_GETFD = 1, F_SETFD = 2, FD_CLOEXEC = 1;
        int flags = fcntl(fd, F_GETFD, 0);
        if (flags >= 0) fcntl(fd, F_SETFD, flags & ~FD_CLOEXEC);
    }
}

/// <summary>The person shared another screen than the one to record, or the area needs more than one.</summary>
internal sealed class WrongScreenException(string message) : InvalidOperationException(message);

/// <summary>Finds GStreamer's command and elements, and names the package when one is missing.</summary>
internal static class Gst
{
    public const string Missing = "Recording on Linux needs GStreamer. Install gstreamer1.0-tools and gstreamer1.0-plugins-good.";

    /// <summary>Starts gst-launch-1.0 in a session of its own. A terminal's Ctrl+C goes to every program in its group, and
    /// the encoder must not stop before KillerShot has written the last frames and closed its input. setsid becomes the
    /// program it starts, so the process is gst-launch itself.</summary>
    public static ProcessStartInfo Launch() => new("setsid") { UseShellExecute = false, ArgumentList = { "gst-launch-1.0" } };
    // When to look for a part again. One that is there stays there; one that is missing can be installed while KillerShot runs.
    private static readonly Dictionary<string, long> Found = new();
    private static readonly Dictionary<string, long> Missed = new();

    public static bool Has(string element)
    {
        lock (Found)
        {
            if (Found.ContainsKey(element)) return true;
            if (Missed.TryGetValue(element, out long at) && Environment.TickCount64 - at < 5000) return false;
            bool have;
            try
            {
                using var p = Process.Start(new ProcessStartInfo("gst-inspect-1.0", element) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false });
                p!.StandardOutput.ReadToEnd();
                p.WaitForExit(10_000);
                have = p.ExitCode == 0;
            }
            catch (System.ComponentModel.Win32Exception) { have = false; }
            (have ? Found : Missed)[element] = Environment.TickCount64;
            return have;
        }
    }

    public static void Require(string element)
    {
        if (!Has(element)) throw new InvalidOperationException(element == "pipewiresrc"
            ? "Recording on Wayland needs GStreamer's PipeWire plugin. Install gstreamer1.0-pipewire."
            : Missing);
    }

    /// <summary>The first H.264 encoder this system has, with its settings for a target bitrate in kbit/s, and the parser
    /// after it. The parser is in another package than x264, which works without it. The other encoders need it.</summary>
    public static string[] H264(int kbps)
    {
        bool parser = Has("h264parse");
        string[] parse = parser ? ["!", "h264parse"] : [];
        if (Has("x264enc")) return ["x264enc", $"bitrate={kbps}", "speed-preset=veryfast", "key-int-max=120", .. parse];
        if (parser && Has("openh264enc")) return ["openh264enc", $"bitrate={kbps * 1000}", "complexity=low", .. parse];
        if (parser && Has("vah264enc")) return ["vah264enc", $"bitrate={kbps}", .. parse];
        if (parser && Has("vaapih264enc")) return ["vaapih264enc", $"bitrate={kbps}", .. parse];
        throw new InvalidOperationException("Recording an MP4 on Linux needs an H.264 encoder for GStreamer. Install gstreamer1.0-plugins-ugly, which has x264.");
    }
}
