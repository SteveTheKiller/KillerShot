using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using KillerShot.Native;
using KillerShot.Services;

namespace KillerShot.Cli;

/// <summary>Windows' side of the command line: the console, the clipboard and the programs it
/// starts. Linux/Platform/Cli.Linux.cs is the other one.</summary>
public static partial class Program
{
    private const string NoTextLanguage = "Windows has no text recognition language";
    private const string DefaultLanguage = "windows";

    /// <summary>Why this desktop cannot use the clipboard or another program's windows from the
    /// command line, or null when it can. Windows always can.</summary>
    private static string? ClipboardRefusal => null;
    private static string? WindowRefusal => null;

    /// <summary>The person said no in a permission dialog of the desktop's own. Windows has none.</summary>
    private static bool CancelledOnDesktop(Exception error) => false;

    private const string UsagePrograms = """
          killershot <command> [options]
          .\killershot <command> [options]   Portable copy, from its folder.
          KillerShot.exe --cli <command> [options]
          KillerShot.Cli.exe <command> [options]

        """;

    private const string UsageNotes = "";

    /// <summary>Entry for KillerShot.Cli.exe. The command runs inside a KillerShot application
    /// object, so the region selector and the window picker look the way they do in the app.</summary>
    public static int RunConsole(string[] args)
    {
        App.PendingCli = args;
        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }

    private static void StartEditor(string path)
    {
        string exe = Environment.ProcessPath is { } self && Path.GetFileName(self).Equals(AppInfo.ExeName, StringComparison.OrdinalIgnoreCase)
            ? self
            : Path.Combine(AppContext.BaseDirectory, AppInfo.ExeName);
        if (!File.Exists(exe)) throw new CliException("KillerShot.exe was not found beside the command line tool.", ExitFailed);
        var start = new ProcessStartInfo(exe) { UseShellExecute = false };
        start.ArgumentList.Add("--open");
        start.ArgumentList.Add(path);
        using var _ = Process.Start(start);
    }

    private static bool CopyImage(System.Windows.Media.Imaging.BitmapSource image, out string? error) => ImageOutput.TryCopy(image, out error);

    private static void CopyText(string text) => Clipboard.SetText(text);

    private static bool CopyFileDrop(string path)
    {
        for (int i = 0; i < 10; i++)
        {
            try
            {
                Clipboard.SetFileDropList(new System.Collections.Specialized.StringCollection { path });
                return true;
            }
            catch { Thread.Sleep(50); }
        }
        return false;
    }

    private static Win32.RECT VirtualDesktop()
    {
        int x = Win32.GetSystemMetrics(Win32.SM_XVIRTUALSCREEN), y = Win32.GetSystemMetrics(Win32.SM_YVIRTUALSCREEN);
        return new Win32.RECT(x, y, x + Win32.GetSystemMetrics(Win32.SM_CXVIRTUALSCREEN), y + Win32.GetSystemMetrics(Win32.SM_CYVIRTUALSCREEN));
    }

    /// <summary>Connects stdout and stderr. A redirected handle is kept as it is, because
    /// attaching first would swap a pipe for the console and lose the output. Started from a
    /// console without redirection, the GUI build attaches to that console so the text shows.</summary>
    private static void OpenConsole(bool attach)
    {
        try
        {
            if (attach && !IsRedirected(Win32.STD_OUTPUT_HANDLE) && !IsRedirected(Win32.STD_ERROR_HANDLE))
                Win32.AttachConsole(Win32.ATTACH_PARENT_PROCESS);
            var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
            var error = new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true };
            Console.SetOut(output);
            Console.SetError(error);
            Out = output;
            Err = error;
        }
        catch
        {
            Out = TextWriter.Null;
            Err = TextWriter.Null;
        }
    }

    private static bool IsRedirected(int which)
    {
        IntPtr handle = Win32.GetStdHandle(which);
        return handle != IntPtr.Zero && handle != new IntPtr(-1) && Win32.GetFileType(handle) != Win32.FILE_TYPE_CHAR;
    }
}
