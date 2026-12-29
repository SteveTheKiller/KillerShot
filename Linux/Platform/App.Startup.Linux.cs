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
/// on Windows. The claim is a locked file beside the request queue rather than Windows' named mutex,
/// which a native Linux build keeps inside its own process. The system lets go of the lock when the
/// copy ends, crashed or not. Windows wakes the running copy with a named event,
/// which Linux does not have, so the running copy listens on a datagram socket in the person's
/// runtime folder and a second launch leaves its request in the same queue and nudges that socket.
/// The capture commands (--capture and --record) go the same way, which is what a desktop's own
/// keyboard settings run for Print Screen when KillerShot cannot take the key itself.
/// </summary>
public partial class App
{
    private const string WakeName = "KillerShot-Wake";
    private const string CommandPrefix = "cmd:";
    private static readonly string LocalFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "KillerShot");
    private static readonly ImageOpenRequests OpenRequests = new(Path.Combine(LocalFolder, "OpenRequests"));

    private FileStream? _instance;
    private Socket? _wake;

    private const string MenuPrefix = "menu:";

    /// <summary>The remote command a launch asks for: --capture [window|monitor|all|repeat|interval|scene], or --record.
    /// The dock's right-click list puts --from-menu in front.</summary>
    internal static string? CommandArgument(string[] args)
    {
        string menu = args.Contains("--from-menu") ? MenuPrefix : "";
        if (args.Contains("--record")) return menu + "record";
        int i = Array.IndexOf(args, "--capture");
        if (i < 0) return null;
        return menu + (i + 1 < args.Length ? args[i + 1] : null) switch
        {
            "window" => "capture-window",
            "monitor" => "capture-monitor",
            "all" => "capture-all",
            "repeat" => "capture-repeat",
            "interval" => "capture-interval",
            "scene" => "capture-scene",
            _ => "capture",
        };
    }

    private void RunLaunchCommand(string command)
    {
        if (command.StartsWith(MenuPrefix, StringComparison.Ordinal)) Tray?.RequestFromMenu(command[MenuPrefix.Length..]);
        else RunRemoteCommand(command);
    }

    /// <summary>
    /// The commands a desktop's keyboard settings run for each shortcut, shown in Settings on Wayland:
    /// the installed killershot command when the package put one on the path, otherwise this copy as
    /// it was started.
    /// </summary>
    internal static IReadOnlyList<(KillerShot.Capture.ShortcutAction Action, string Command)> ShortcutCommands()
    {
        string launch = LaunchCommandLine();
        return
        [
            (KillerShot.Capture.ShortcutAction.LastMode, launch + " --capture"),
            (KillerShot.Capture.ShortcutAction.Monitor, launch + " --capture monitor"),
            (KillerShot.Capture.ShortcutAction.AllMonitors, launch + " --capture all"),
            (KillerShot.Capture.ShortcutAction.RepeatRegion, launch + " --capture repeat"),
            (KillerShot.Capture.ShortcutAction.Interval, launch + " --capture interval"),
            (KillerShot.Capture.ShortcutAction.ScenePicture, launch + " --capture scene"),
            (KillerShot.Capture.ShortcutAction.Video, launch + " --record"),
        ];
    }

    /// <summary>The command that starts this copy of KillerShot, as a shell and a desktop's own shortcuts read
    /// it, for Settings and its desktop file.</summary>
    internal static string LaunchCommandLine()
    {
        // A path of plain characters needs no quotes. Inside quotes these four still mean something.
        static string Quote(string path) => path.All(c => char.IsLetterOrDigit(c) || "/._-+,:@%".Contains(c)) ? path
            : "\"" + string.Concat(path.Select(c => c is '\\' or '"' or '`' or '$' ? "\\" + c : c.ToString())) + "\"";
        // An AppImage runs from a folder that is gone when it ends, so the command is the AppImage file.
        if (LinuxUpdate.AppImage() is { } image) return Quote(image);
        foreach (string folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries))
            if (File.Exists(Path.Combine(folder, "killershot"))) return "killershot";
        string process = Environment.ProcessPath ?? "dotnet";
        // Run through the shared runtime, the command is the runtime and this app's own file.
        return Path.GetFileNameWithoutExtension(process) == "dotnet"
            ? Quote(process) + " " + Quote(Path.Combine(AppContext.BaseDirectory, typeof(App).Assembly.GetName().Name + ".dll"))
            : Quote(process);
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
        try
        {
            Directory.CreateDirectory(LocalFolder);
            _instance = new FileStream(Path.Combine(LocalFolder, "running.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            return true;
        }
        // Held by the running copy. A folder that cannot be written at all is a problem for the library too, so it
        // runs and shows that instead of quietly handing over to a copy that is not there.
        catch (UnauthorizedAccessException) { return true; }
        catch (IOException) { }
        string request = CommandArgument(args) is { } command ? CommandPrefix + command : OpenArgument(args) ?? "";
        _ = DeliverToRunningAsync(request);
        return false;
    }

    /// <summary>Hands one command to the running KillerShot for the command line, and returns whether it was recording.
    /// Throws InvalidOperationException when none is listening.</summary>
    internal static async Task<string?> SendCommandAsync(string command)
    {
        try
        {
            // Connecting asks whether anyone listens without waking them; a crashed copy's socket refuses.
            using var socket = new Socket(AddressFamily.Unix, SocketType.Dgram, ProtocolType.Unspecified);
            socket.Connect(new UnixDomainSocketEndPoint(ImageOpenRequests.WakeSocketPath(WakeName)));
        }
        catch (SocketException) { throw new InvalidOperationException("KillerShot is not running."); }
        return await OpenRequests.SendAsync(CommandPrefix + command, WakeName, TimeSpan.FromSeconds(10));
    }

    private async Task DeliverToRunningAsync(string request)
    {
        int code = 0;
        try { await OpenRequests.SendAsync(request, WakeName, TimeSpan.FromSeconds(10)); }
        catch (Exception error)
        {
            code = 1;
            Console.Error.WriteLine(error.Message);
            InitializeKit();
            bool silent = error is TimeoutException;
            new KillerShot.Controls.ConfirmDialog(LocaleManager.Loc(silent ? "Str_Tray_NotAnsweringTitle" : "Str_Tray_FailedTitle"),
                silent ? LocaleManager.Loc("Str_Tray_NotAnswering") : error.Message,
                LocaleManager.Loc("Str_Btn_OK"), LocaleManager.Loc("Str_Btn_Cancel")).ShowDialog();
        }
        (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown(code);
    }

    /// <summary>Listens for second launches. Each datagram is a nudge to read the request queue.</summary>
    private void ListenForWake()
    {
        string path = ImageOpenRequests.WakeSocketPath(WakeName);
        try
        {
            ImageOpenRequests.MakePrivateFolder(Path.GetDirectoryName(path)!);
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
                if (request.StartsWith(CommandPrefix, StringComparison.Ordinal)) { RunLaunchCommand(request[CommandPrefix.Length..]); return; }
                if (request.Length > 0) OpenImage(request);
                ShowEditor();
            }, RecordingState);
            if (!OpenRequests.IsDraining && OpenRequests.HasPending) Dispatcher.UIThread.Post(OpenRequested, DispatcherPriority.Background);
        }
        catch (Exception error) { Tray?.ShowWarning(LocaleManager.Loc("Str_Tray_FailedTitle"), error.Message); }
    }

    /// <summary>The tray, capture and recording controllers, wired as App.xaml.cs wires them.</summary>
    private void StartControllers(bool demo)
    {
        Tray = new TrayHost();
        CrashLog.Warn = message => Dispatcher.UIThread.Post(() => Tray?.ShowWarning(AppInfo.DisplayName, message));
        CaptureLibrary.WriteFailed += error => Dispatcher.UIThread.Post(() =>
            Tray?.ShowWarning(LocaleManager.Loc("Str_Tray_SaveFailedTitle"), error));
        Capture = new CaptureController(Tray) { HideEditor = HideEditorForCapture };
        Capture.Captured += OnCaptured;
        Capture.ReviewRequested += OnReviewRequested;
        Video = new VideoController(Tray);
        Tray.RecordRequested += () => Video.Toggle();
        Video.StateChanged += Tray.Relocalize;   // Stop, Pause and Discard follow the recording
        Tray.OpenEditorRequested += ShowEditor;
        Tray.BalloonClicked += ShowEditor;
        if (!demo)
        {
            Tray.Start();
            DesktopTray.Watch();
            DesktopTray.Gone += ComeIntoSight;
            // Start when I sign in: the entry follows an AppImage or a folder that was moved.
            KillerFamily.Deployment.StartupRegistration.Refresh(AppInfo.DisplayName, KillerShot.Features.About.AboutController.StartArgument);
        }
        System.Printing.LocalPrintServer.Warm();   // the printers, asked for in the background before Print needs them
    }

    /// <summary>There is no tray to open KillerShot from. One that is out of sight shows its window, or quits when it was
    /// only started for a capture and nothing came of it.</summary>
    private async void ComeIntoSight()
    {
        // A capture brings the window back itself, and a recording has its own bar.
        while (Capture?.IsBusy == true || Video?.IsRecording == true) await Task.Delay(1000);
        if (DesktopTray.Available || IsExiting || _editor?.IsVisible == true) return;
        if (_editor == null && CommandArgument(Args) != null && Capture?.IntervalRunning != true) RequestExit();
        else ShowEditor();
    }

    /// <summary>Only this account can open the decrypted copies, and those an earlier run left behind go. For the copy that
    /// runs, because a command and a second launch must not delete what it still uses.</summary>
    private static void TidyDecryptedCopies()
    {
        try { ImageOpenRequests.MakePrivateFolder(VideoCaptures.PlaybackFolder); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        ImageDrag.Initialize();
    }

    /// <summary>What quitting ends, saves and deletes, as in App.xaml.cs. Only the copy that runs gets here: a command and a
    /// second launch quit without it, and must not delete a clip the running copy is playing.</summary>
    private void ReleaseOnExit(bool demo)
    {
        // One that fails must not keep the others from running.
        static void Try(Action release)
        {
            try { release(); }
            catch (Exception error) { System.Diagnostics.Trace.WriteLine($"KillerShot: quitting: {error.Message}"); }
        }
        Try(() => _camera?.Dispose());
        Try(() => _studio?.Dispose());
        Try(ImageDrag.Cleanup);
        Try(VideoCaptures.WipePlayback);
        if (demo) return;   // the instance and its socket belong to the real KillerShot
        _wake?.Dispose();
        try { File.Delete(ImageOpenRequests.WakeSocketPath(WakeName)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        _instance?.Dispose();
    }
}
