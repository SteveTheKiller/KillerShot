using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

// Starting KillerShot while another copy runs hands the request over and quits. When the running copy doesn't answer within
// ten seconds, the person is told, as on Windows. Here a held lock stands in for a running copy that hangs. It starts the
// built Linux app without a display, on folders of its own, and opens no window on a screen. Run it on Linux:
//   dotnet LinuxSecondStart.dll <folder with KillerShot.dll>
internal static class Program
{
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        string home = Directory.CreateTempSubdirectory("kst-second").FullName;
        foreach (string name in new[] { "HOME", "XDG_CONFIG_HOME", "XDG_DATA_HOME", "XDG_CACHE_HOME", "XDG_RUNTIME_DIR" })
            Environment.SetEnvironmentVariable(name, Directory.CreateDirectory(Path.Combine(home, name)).FullName);
        Environment.SetEnvironmentVariable("WAYLAND_DISPLAY", null);
        Environment.SetEnvironmentVariable("XDG_SESSION_TYPE", "x11");
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", "unix:path=/nonexistent");
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
        var app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        Type T(string name) => Parts.Need(app.GetType(name), name);
        UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);

        string local = Directory.CreateDirectory((string)Parts.GetStatic(T("KillerShot.App"), "LocalFolder")).FullName;
        using var running = new FileStream(Path.Combine(local, "running.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        Parts.SetStatic(T("KillerShot.App"), "Args", Array.Empty<string>());
        var configure = typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0);
        var builder = ((AppBuilder)Parts.Need(configure.MakeGenericMethod(T("KillerShot.App")).Invoke(null, null))).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)Parts.GetStatic(app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", (System.Reflection.BindingFlags)60) != null), "Fonts"))
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        var life = new ClassicDesktopStyleApplicationLifetime();
        int? ended = null;
        life.Exit += (_, e) => ended = e.ApplicationExitCode;

        string said = "";
        int shown = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        // The message holds the program up until it is answered, so a timer reads it and presses OK.
        var look = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        look.Tick += (_, _) =>
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            if (life.Windows.FirstOrDefault(w => w.IsVisible) is not { } message) return;
            look.Stop();
            shown++;
            said = string.Join(" | ", message.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text is { Length: > 0 }).Select(t => t.Text));
            Say("the message is KillerShot's own dialog", message.GetType().Name == "ConfirmDialog");
            message.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "OkButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        builder.SetupWithLifetime(life);
        look.Start();
        while (ended == null && clock.Elapsed < TimeSpan.FromSeconds(30)) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }

        string Loc(string key) => (string)Parts.Need(Parts.RunStatic(T("KillerShot.Services.LocaleManager"), "Loc", key));
        Say($"it says that the running KillerShot didn't answer ({said})", shown == 1 && said.Contains(Loc("Str_Tray_NotAnsweringTitle")) && said.Contains(Loc("Str_Tray_NotAnswering")));
        Say($"and then quits with an error code ({ended?.ToString() ?? "still running"})", ended == 1);
        Say("nothing is left in the queue for later", !Directory.EnumerateFiles(Path.Combine(local, "OpenRequests")).Any());

        Directory.Delete(home, true);
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed == 0 ? 0 : 1;
    }

    private static void Say(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) _failed++;
    }
}
