using System.Diagnostics;
using System.Text;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using KillerShot.Capture;
using KillerShot.Native;
using KillerShot.Services;

namespace KillerShot.Cli;

/// <summary>
/// Linux's side of the command line. A command that only reads files, settings or the library runs
/// without a desktop, so it works over SSH and from cron; one that needs the screen, the clipboard
/// or the region selector starts on the desktop the way the app does. Neither claims the single
/// instance, so both work beside a running KillerShot.
/// </summary>
public static partial class Program
{
    private const string NoTextLanguage = "Tesseract 5 has no text recognition language";
    private const string DefaultLanguage = "system";

    /// <summary>A Wayland desktop gives its clipboard only to the window the person is using, which
    /// a command never is.</summary>
    private static string? ClipboardRefusal => DesktopSession.IsWayland
        ? "A Wayland desktop gives its clipboard only to the window in use, so the command line cannot copy or paste there." : null;

    private static string? WindowRefusal => DesktopSession.IsWayland
        ? "A Wayland desktop does not show one program's windows to another. Use --mode region or monitor, or all for a capture." : null;

    /// <summary>The person said no in the desktop's own dialog for screenshots or screen sharing.</summary>
    private static bool CancelledOnDesktop(Exception error) => error is PortalCancelledException;

    private const string UsagePrograms = """
          killershot <command> [options]
          ./KillerShot <command> [options]   Unpacked copy, from its folder.

        """;

    private const string UsageNotes = """

        On Linux:
          capture, record, monitors, windows, paste, open, region, --open and --copy need a desktop
          session. Everything else runs without one.
          Under Wayland the desktop may ask before the first capture or recording, and a recording
          covers one screen. The windows command, window captures and the clipboard work under X11 only.
          text reads with Tesseract 5 and its installed languages, named as Tesseract names them,
          such as text.language=eng.


        """;

    /// <summary>The first argument of the background copy that keeps the clipboard (HoldClipboard).</summary>
    internal const string ClipboardHolder = "--hold-clipboard";

    /// <summary>Runs one command and returns its exit code.</summary>
    internal static int RunConsole(string[] args, Func<AppBuilder> desktop)
    {
        // The commands every script tries first answer before anything graphical is loaded.
        if (args.Length == 0 || args[0].ToLowerInvariant() is "help" or "--help" or "-h" or "/?" or "version" or "--version")
        {
            int answer = ExitFailed;
            Start(args, attachConsole: false, code => answer = code);
            return answer;
        }
        try
        {
            App.PendingCli = args;
            if (!NeedsDesktop(args)) return RunWithoutDesktop(args);
            if (!HasDesktop)
            {
                Console.Error.WriteLine($"killershot {args[0]} needs a desktop session, and none is running here.");
                return ExitFailed;
            }
            return desktop().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(OneLine(error.Message));
            return ExitFailed;
        }
    }

    private static bool HasDesktop =>
        Environment.GetEnvironmentVariable("DISPLAY") is { Length: > 0 } || Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 };

    private static bool NeedsDesktop(string[] args)
    {
        bool Says(string option) => args.Any(a => a.Equals(option, StringComparison.OrdinalIgnoreCase) || a.StartsWith(option + "=", StringComparison.OrdinalIgnoreCase));
        return args[0].ToLowerInvariant() switch
        {
            "capture" or "record" or "monitors" or "windows" or ClipboardHolder => true,
            "paste" => Says("--out"),
            "qr" => Says("region"),
            "text" => Says("region") || Says("--copy"),
            "recent" => Says("--copy"),
            _ => false,
        };
    }

    /// <summary>Pictures are decoded, edited and saved by Avalonia's own drawing, which works with
    /// no window system behind it.</summary>
    private static int RunWithoutDesktop(string[] args)
    {
        AppBuilder.Configure<App>().UseStandardRuntimePlatformSubsystem().UseSkia().UseHarfBuzz()
            .UseWindowingSubsystem(() => { }, "None").SetupWithoutStarting();
        int answer = ExitFailed;
        using var done = new CancellationTokenSource();
        Dispatcher.UIThread.Post(() => Start(args, attachConsole: false, code => { answer = code; done.Cancel(); }));
        Dispatcher.UIThread.MainLoop(done.Token);
        return answer;
    }

    private static void OpenConsole(bool attach)
    {
        Out = Console.Out;
        Err = Console.Error;
    }

    private static Win32.RECT VirtualDesktop() => FrozenDesktop.EnumerateMonitors().Select(m => m.Bounds).Aggregate(Win32.RECT.Union);

    private static void StartEditor(string path)
    {
        if (!HasDesktop) throw new CliException("KillerShot's editor needs a desktop session, and none is running here.", ExitFailed);
        StartAlone("--open", path);
    }

    /// <summary>Starts another copy of KillerShot that outlives this command. It gets a session of
    /// its own and none of this command's output, so a script reading that output is not left
    /// waiting for the app to close.</summary>
    private static void StartAlone(params string[] arguments) => StartAlone(arguments, x11: false);

    private static void StartAlone(string[] arguments, bool x11)
    {
        var start = new ProcessStartInfo("/bin/sh") { UseShellExecute = false };
        if (x11)
        {
            start.Environment.Remove("WAYLAND_DISPLAY");
            start.Environment["XDG_SESSION_TYPE"] = "x11";
        }
        // An AppImage's own folder is gone when this command ends, so the other copy starts from the AppImage file.
        string program = LinuxUpdate.AppImage() ?? Environment.ProcessPath!;
        foreach (string part in new[] { "-c", "setsid \"$0\" \"$@\" </dev/null >/dev/null 2>&1 &", program }.Concat(arguments))
            start.ArgumentList.Add(part);
        using var shell = Process.Start(start);
        shell?.WaitForExit();
    }

    // ------------------------------------------------------------------------------------------
    // The clipboard. X11 keeps nothing itself: the program that copied answers every paste, so what
    // a command copies would be gone when the command ends. A copy of KillerShot without a window
    // takes the clipboard instead, and ends when anything else is copied.
    // ------------------------------------------------------------------------------------------

    private const string HeldPicture = "picture.png", HeldText = "text.txt", HeldFile = "file.txt", HeldReady = "ready";

    private static bool CopyImage(BitmapSource image, out string? error) =>
        TryHold(HeldPicture, ImageOutput.EncodePng(image), out error);

    private static void CopyText(string text)
    {
        if (!TryHold(HeldText, Encoding.UTF8.GetBytes(text), out string? error)) throw new CliException(error!, ExitFailed);
    }

    private static bool CopyFileDrop(string path) => TryHold(HeldFile, Encoding.UTF8.GetBytes(path), out _);

    private static bool TryHold(string name, byte[] content, out string? error) =>
        TryHold([(name, content)], x11: false, TimeSpan.FromSeconds(15), out error);

    /// <summary>GNOME under Wayland ignores a clipboard from a program with no window in use, and says nothing. It does
    /// take one from an X11 program at any time, so the copy that keeps it runs as one.</summary>
    internal static bool HoldsForGnome { get; } = DesktopSession.IsWayland && Environment.GetEnvironmentVariable("DISPLAY") is { Length: > 0 }
        && (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "").Split(':').Contains("GNOME", StringComparer.OrdinalIgnoreCase);

    internal static bool TryHoldForGnome(byte[]? picture, string? text, string? file, out string? error)
    {
        var parts = new List<(string, byte[])>();
        if (picture != null) parts.Add((HeldPicture, picture));
        if (text != null) parts.Add((HeldText, Encoding.UTF8.GetBytes(text)));
        if (file != null) parts.Add((HeldFile, Encoding.UTF8.GetBytes(file)));
        return TryHold(parts, x11: true, TimeSpan.FromSeconds(6), out error);
    }

    private static bool TryHold(List<(string Name, byte[] Content)> parts, bool x11, TimeSpan wait, out string? error)
    {
        error = null;
        string folder = Path.Combine(ImageOpenRequests.RuntimeFolder, "clipboard-" + Guid.NewGuid().ToString("N"));
        try
        {
            // The content waits in the person's own 0700 folder, and is deleted once the holder has it.
            ImageOpenRequests.MakePrivateFolder(ImageOpenRequests.RuntimeFolder);
            ImageOpenRequests.MakePrivateFolder(folder);
            foreach (var (name, content) in parts) File.WriteAllBytes(Path.Combine(folder, name), content);
            StartAlone([ClipboardHolder, folder], x11);
            string ready = Path.Combine(folder, HeldReady);
            for (var clock = Stopwatch.StartNew(); clock.Elapsed < wait; Thread.Sleep(20))
                if (File.Exists(ready)) return true;
            error = "the copy of KillerShot that keeps it did not answer";
            return false;
        }
        // Such as a full or read-only runtime folder. The caller reports a failed copy, and the capture itself is fine.
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            error = failure.Message;
            return false;
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>The background copy: takes the clipboard, says so, and ends once another program has it.</summary>
    internal static async Task HoldClipboardAsync(string folder, IClassicDesktopStyleApplicationLifetime life)
    {
        try
        {
            // Whoever asked has given up and taken the content away, so the clipboard stays as it is.
            if (!Directory.Exists(folder)) return;
            string picture = Path.Combine(folder, HeldPicture), text = Path.Combine(folder, HeldText), file = Path.Combine(folder, HeldFile);
            var data = new DataObject();
            if (File.Exists(picture)) data.SetImage(new BitmapSource(new MemoryStream(File.ReadAllBytes(picture))));
            if (File.Exists(text)) data.SetText(File.ReadAllText(text));
            if (File.Exists(file)) data.SetFileDropList([File.ReadAllText(file)]);
            Clipboard.SetDataObject(data, copy: false);
            IntPtr mine = X11.ClipboardOwner();
            if (mine == IntPtr.Zero) return;
            File.WriteAllText(Path.Combine(folder, HeldReady), "");
            while (X11.ClipboardOwner() == mine) await Task.Delay(1000);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
            or System.Runtime.InteropServices.ExternalException) { }
        finally { life.Shutdown(); }
    }
}
