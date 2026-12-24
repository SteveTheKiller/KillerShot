using System.Diagnostics;
using System.Text;
using Avalonia.Threading;
using KillerShot.Capture;
using KillerShot.Services;

namespace KillerShot.Scenes;

/// <summary>
/// The showing scene as a camera that Teams, Zoom, browsers and other apps can pick, through a
/// v4l2loopback device labeled KillerShot. When there is none, the module is loaded with that label
/// through pkexec, as OBS does for its camera, so it costs nothing at startup for anyone who never
/// turns the camera on. GStreamer writes the pictures to the device as YUY2, which every app reads.
/// Everything here is for the interface thread. The camera has a thread of its own.
/// </summary>
internal sealed class SceneCamera(SceneStudio studio) : IDisposable
{
    private Thread? _thread;
    private volatile bool _stop;
    private string _needsLoopback = "", _needsTool = "", _declined = "";

    internal CameraState State { get; private set; }
    /// <summary>Why the last start failed, or null.</summary>
    internal Exception? Problem { get; private set; }
    /// <summary>Pictures handed to the device since the start. For tests.</summary>
    internal int Sent { get; private set; }
    internal event Action? StateChanged;

    internal void Start()
    {
        if (_thread != null) return;
        Problem = null;
        Sent = 0;
        _stop = false;
        _needsLoopback = LocaleManager.Loc(Needs(loaded: false));
        _needsTool = LocaleManager.Loc(Needs(loaded: true));
        _declined = LocaleManager.Loc("Str_Scene_CameraDeclined");
        // The scene stays live for the camera while the Scenes page is closed.
        studio.Watch(this, true);
        _thread = new Thread(Run) { IsBackground = true, Name = "KillerShot camera" };
        _thread.Start();
        Tell(CameraState.Starting);
    }

    internal void Stop()
    {
        if (_thread == null || _stop) return;
        _stop = true;
        Tell(CameraState.Stopping);
    }

    public void Dispose()
    {
        _stop = true;
        _thread?.Join(3000);
    }

    /// <summary>Only for drawing the page in a self-test, where there is no camera.</summary>
    internal void Pretend(CameraState state) => Tell(state);

    private void Tell(CameraState state)
    {
        State = state;
        StateChanged?.Invoke();
    }

    private void Run()
    {
        Exception? problem = null;
        try
        {
            if ((Device() ?? Load()) is { } device)
            {
                Gst.Require("v4l2sink");
                Send(device);
            }
            // Stopping it before there is a device is no problem to report.
            else if (!_stop) throw new InvalidOperationException(Loaded ? _needsTool : _needsLoopback);
        }
        catch (Exception error) { problem = error; }
        Dispatcher.UIThread.Post(() =>
        {
            _thread = null;
            Problem = problem;
            studio.Watch(this, false);
            Tell(CameraState.Off);
        });
    }

    /// <summary>The loopback device labeled KillerShot, such as /dev/video10, or null.</summary>
    internal static string? Device()
    {
        try
        {
            foreach (var dir in Directory.EnumerateDirectories("/sys/class/video4linux").Order())
            {
                string name = Path.Combine(dir, "name");
                if (File.Exists(name) && WebcamFeed.IsOwn(File.ReadAllText(name).Trim())) return "/dev/" + Path.GetFileName(dir);
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return null;
    }

    private static bool Loaded => Directory.Exists("/sys/module/v4l2loopback");

    /// <summary>What to install when there is no device: the module, or for one that is loaded already, perhaps by OBS, only the
    /// tool that adds a device to it.</summary>
    private static string Needs(bool loaded) => loaded ? "Str_Scene_CameraNeedsTool" : "Str_Scene_CameraNeedsLoopback";

    /// <summary>
    /// Makes the KillerShot device, asking for the password the desktop's polkit agent wants. A loaded
    /// module, perhaps OBS's, gets one more device through v4l2loopback-ctl; without the module or
    /// that tool there is nothing to ask for, and the caller says what to install.
    /// </summary>
    private string? Load()
    {
        bool loaded = Loaded;
        string[] command;
        if (!loaded && Succeeds("modinfo", "v4l2loopback"))
            command = ["modprobe", "v4l2loopback", "exclusive_caps=1", "card_label=" + WebcamFeed.OwnCameraName];
        else if (loaded && Succeeds("v4l2loopback-ctl", "--version"))
            command = ["v4l2loopback-ctl", "add", "-n", WebcamFeed.OwnCameraName, "-x", "1"];
        else return null;

        var start = new ProcessStartInfo("pkexec") { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var part in command) start.ArgumentList.Add(part);
        int exit;
        try
        {
            using var p = Process.Start(start)!;
            var clock = Stopwatch.StartNew();
            while (!p.WaitForExit(200))
            {
                // Long enough to type a password, not so long that a lost prompt holds the camera forever.
                if (!_stop && clock.Elapsed < TimeSpan.FromMinutes(2)) continue;
                // pkexec runs as root, which may keep it from being ended here. The prompt then stays until it is answered.
                try { p.Kill(); }
                catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { }
                return _stop ? null : throw new InvalidOperationException(_declined);
            }
            exit = p.ExitCode;
        }
        catch (System.ComponentModel.Win32Exception) { return null; }
        // 126 is a dismissed prompt and 127 a refusal.
        if (exit is 126 or 127) throw new InvalidOperationException(_declined);
        if (exit != 0) return null;
        // udev makes the node a moment after the module or device appears.
        for (int i = 0; i < 30 && !_stop; i++)
        {
            if (Device() is { } made && File.Exists(made)) return made;
            Thread.Sleep(100);
        }
        return null;
    }

    private static bool Succeeds(string program, string argument)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(program, argument) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true })!;
            p.StandardOutput.ReadToEnd();
            p.StandardError.ReadToEnd();
            return p.WaitForExit(10_000) && p.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    /// <summary>Gives the device a picture 30 times a second until told to stop. A scene where nothing
    /// moves is sent again, because apps show a frozen or black camera when the pictures stop.</summary>
    private void Send(string device)
    {
        var picture = new SceneFrame(SceneStudio.Width, SceneStudio.Height);
        int bytes = picture.Pixels.Length;
        var start = new ProcessStartInfo("gst-launch-1.0") { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var a in new[] { "-q", "fdsrc", "fd=0", $"blocksize={bytes}", "!",
            "rawvideoparse", "format=bgra", $"width={picture.Width}", $"height={picture.Height}", $"framerate={SceneStudio.Rate}/1", "!",
            // A 1080p picture is too much for one core thirty times a second.
            "videoconvert", "n-threads=0", "!", "video/x-raw,format=YUY2", "!", "v4l2sink", $"device={device}", "sync=false" })
            start.ArgumentList.Add(a);
        var log = new StringBuilder();
        Process gst;
        try { gst = Process.Start(start) ?? throw new InvalidOperationException(Gst.Missing); }
        catch (System.ComponentModel.Win32Exception) { throw new InvalidOperationException(Gst.Missing); }
        gst.ErrorDataReceived += (_, e) => { if (e.Data is { Length: > 0 } line) lock (log) log.AppendLine(line); };
        gst.OutputDataReceived += (_, e) => { if (e.Data is { Length: > 0 } line) lock (log) log.AppendLine(line); };
        gst.BeginErrorReadLine();
        gst.BeginOutputReadLine();
        var pipe = gst.StandardInput.BaseStream;
        var clock = Stopwatch.StartNew();
        bool told = false, have = false;
        try
        {
            while (!_stop)
            {
                if (gst.HasExited) throw new InvalidOperationException(Failure(log, gst));
                have |= studio.CopyTo(picture.Pixels);
                if (have)
                {
                    try { pipe.Write(picture.Pixels, 0, bytes); }
                    catch (IOException) { gst.WaitForExit(2000); throw new InvalidOperationException(Failure(log, gst)); }
                    Sent++;
                    if (!told)
                    {
                        told = true;
                        Dispatcher.UIThread.Post(() => { if (!_stop) Tell(CameraState.On); });
                    }
                }
                double now = clock.Elapsed.TotalSeconds, wait = (Math.Floor(now * SceneStudio.Rate) + 1) / SceneStudio.Rate - now;
                Thread.Sleep(Math.Max(1, (int)(wait * 1000)));
            }
        }
        finally
        {
            try { pipe.Close(); } catch (IOException) { }
            if (!gst.WaitForExit(2000)) { try { gst.Kill(); } catch (InvalidOperationException) { } }
            gst.Dispose();
        }
    }

    private static string Failure(StringBuilder log, Process gst)
    {
        string text;
        lock (log) text = log.ToString().Trim();
        // GStreamer's own last error line says what went wrong, such as a device another app holds.
        string? line = text.Split('\n').LastOrDefault(l => l.Contains("ERROR", StringComparison.Ordinal) || l.Contains("error", StringComparison.Ordinal));
        return (line ?? text) is { Length: > 0 } said ? said.Trim() : "GStreamer stopped with code " + (gst.HasExited ? gst.ExitCode : -1) + ".";
    }
}
