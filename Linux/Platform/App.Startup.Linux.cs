using System.IO;
using System.Net.Sockets;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using KillerShot.Services;
using KillerShot.Shell;

namespace KillerShot;

/// <summary>
/// How the Linux app claims its single instance and hears from a second launch, as App.xaml.cs does
/// on Windows. The claim is the same named mutex. Windows wakes the running copy with a named event,
/// which Linux does not have, so the running copy listens on a datagram socket in the person's
/// runtime folder and a second launch leaves its request in the same queue and nudges that socket.
/// The capture commands (--capture and --record) go the same way, which is what a desktop's own
/// keyboard settings run for Print Screen when KillerShot cannot take the key itself.
/// </summary>
public partial class App
{
    private const string WakeName = "KillerShot-Wake";
    private const string CommandPrefix = "cmd:";
    private static readonly ImageOpenRequests OpenRequests = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "KillerShot", "OpenRequests"));

    private Mutex? _instance;
    private Socket? _wake;

    /// <summary>The remote command a launch asks for: --capture [window|monitor|all], or --record.</summary>
    internal static string? CommandArgument(string[] args)
    {
        if (args.Contains("--record")) return "record";
        int i = Array.IndexOf(args, "--capture");
        if (i < 0) return null;
        return (i + 1 < args.Length ? args[i + 1] : null) switch
        {
            "window" => "capture-window",
            "monitor" => "capture-monitor",
            "all" => "capture-all",
            _ => "capture",
        };
    }

    /// <summary>The picture after --open, as a full path or a library reference, or null.</summary>
    private static string? OpenArgument(string[] args)
    {
        int i = Array.IndexOf(args, "--open");
        if (i < 0 || i + 1 >= args.Length || string.IsNullOrWhiteSpace(args[i + 1])) return null;
        if (IsLibraryReference(args[i + 1])) return args[i + 1].Trim();
        try { return Path.GetFullPath(args[i + 1]); } catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException) { return null; }
    }

    /// <summary>Claims the single instance. False when another copy is running: this launch's request
    /// goes to it and this copy quits once it confirms.</summary>
    private bool ClaimInstance(string[] args)
    {
        _instance = new Mutex(true, @"Local\KillerShot-SingleInstance", out bool first);
        if (first) return true;
        _instance.Dispose();
        _instance = null;
        string request = CommandArgument(args) is { } command ? CommandPrefix + command : OpenArgument(args) ?? "";
        _ = DeliverToRunningAsync(request);
        return false;
    }

    private async Task DeliverToRunningAsync(string request)
    {
        int code = 0;
        try { await OpenRequests.SendAsync(request, WakeName, TimeSpan.FromSeconds(10)); }
        catch (Exception error)
        {
            code = 1;
            Console.Error.WriteLine(error.Message);
        }
        (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown(code);
    }

    /// <summary>Listens for second launches. Each datagram is a nudge to read the request queue.</summary>
    private void ListenForWake()
    {
        string path = ImageOpenRequests.WakeSocketPath(WakeName);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            // This copy holds the single-instance mutex, so a socket left here belongs to a copy that is gone.
            File.Delete(path);
            _wake = new Socket(AddressFamily.Unix, SocketType.Dgram, ProtocolType.Unspecified);
            _wake.Bind(new UnixDomainSocketEndPoint(path));
        }
        catch (Exception error) when (error is IOException or SocketException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning("Second launches cannot reach this copy: {0}", error.Message);
            return;
        }
        var socket = _wake;
        new Thread(() =>
        {
            var buffer = new byte[16];
            while (true)
            {
                try { socket.Receive(buffer); }
                catch (Exception error) when (error is SocketException or ObjectDisposedException) { return; }
                Dispatcher.UIThread.Post(OpenRequested);
            }
        }) { IsBackground = true, Name = "Second launches" }.Start();
    }

    /// <summary>Runs what second launches asked for: a command, a picture to open, or just the editor.</summary>
    private void OpenRequested()
    {
        try
        {
            OpenRequests.Drain(request =>
            {
                if (request.StartsWith(CommandPrefix, StringComparison.Ordinal)) { RunRemoteCommand(request[CommandPrefix.Length..]); return; }
                if (request.Length > 0) OpenImage(request);
                ShowEditor();
            });
            if (!OpenRequests.IsDraining && OpenRequests.HasPending) Dispatcher.UIThread.Post(OpenRequested, DispatcherPriority.Background);
        }
        catch (Exception error) { Tray?.ShowWarning(LocaleManager.Loc("Str_Tray_FailedTitle"), error.Message); }
    }

    /// <summary>The tray, capture and recording controllers, wired as App.xaml.cs wires them.</summary>
    private void StartControllers(bool demo)
    {
        Tray = new TrayHost();
        CaptureLibrary.WriteFailed += error => Dispatcher.UIThread.Post(() =>
            Tray?.ShowWarning(LocaleManager.Loc("Str_Tray_SaveFailedTitle"), error));
        Capture = new CaptureController(Tray) { HideEditor = HideEditorForCapture };
        Capture.Captured += OnCaptured;
        Capture.ReviewRequested += OnReviewRequested;
        Video = new VideoController(Tray);
        Tray.RecordRequested += () => Video.Toggle();
        Tray.OpenEditorRequested += ShowEditor;
        Tray.BalloonClicked += ShowEditor;
        if (!demo) Tray.Start();
    }

    private void ReleaseInstance()
    {
        _wake?.Dispose();
        try { File.Delete(ImageOpenRequests.WakeSocketPath(WakeName)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        try { _instance?.ReleaseMutex(); } catch (ApplicationException) { }
        _instance?.Dispose();
    }
}
