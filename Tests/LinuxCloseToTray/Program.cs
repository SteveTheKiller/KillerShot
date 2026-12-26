using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Tmds.DBus.Protocol;

// "Close to system tray" on Linux. Where the desktop shows tray icons, closing the window leaves KillerShot running and it comes
// back as it was, also when the tray goes away. Elsewhere closing quits, and App Settings doesn't offer the box. It starts the
// whole built Linux app without a display, on settings and a session bus of its own, and opens no window. Run it on Linux with
// dbus-daemon installed, once each way:
//   dotnet LinuxCloseToTray.dll <folder with KillerShot.dll> <tray, off, logout, none or start>
// "tray" has a desktop with a tray, "off" has one too but the box isn't ticked, "logout" ends the session, "none" has no tray,
// and "start" has none either and starts KillerShot out of sight, as at sign-in.
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static int _failed;

    private static int Main(string[] args)
    {
        string home = Directory.CreateTempSubdirectory("kst-tray").FullName;
        using var daemon = Parts.Need(Process.Start(new ProcessStartInfo("dbus-daemon", "--session --nofork --print-address=1 --address=unix:tmpdir=/tmp") { RedirectStandardOutput = true }), "dbus-daemon");
        try { return Run(Path.GetFullPath(args[0]), args[1], home, Parts.Need(daemon.StandardOutput.ReadLine(), "the address of dbus-daemon")); }
        finally { daemon.Kill(); Directory.Delete(home, true); }
    }

    private static int Run(string folder, string way, string home, string address)
    {
        foreach (string name in new[] { "HOME", "XDG_CONFIG_HOME", "XDG_DATA_HOME", "XDG_CACHE_HOME", "XDG_RUNTIME_DIR" })
            Environment.SetEnvironmentVariable(name, Directory.CreateDirectory(Path.Combine(home, name)).FullName);
        Environment.SetEnvironmentVariable("WAYLAND_DISPLAY", null);
        Environment.SetEnvironmentVariable("XDG_SESSION_TYPE", "x11");
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", address);
        // The desktop's tray is known by the name of its watcher.
        var tray = new DBusConnection(address);
        Task.Run(async () =>
        {
            await tray.ConnectAsync();
            if (way is not ("none" or "start")) await tray.RequestNameAsync("org.kde.StatusNotifierWatcher", RequestNameOptions.None);
        }).GetAwaiter().GetResult();

        AssemblyLoadContext.Default.Resolving += (context, name) =>
            File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
        var app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        Type T(string name) => Parts.Need(app.GetType("KillerShot." + name), name);
        UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);
        var settings = app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", All) != null);
        Parts.RunStatic(settings, "UseFolder", Directory.CreateDirectory(Path.Combine(home, "settings")).FullName);
        Parts.RunStatic(T("Services.CaptureLibrary"), "UseFolder", Path.Combine(home, "library"));
        foreach (var action in Enum.GetValues(T("Capture.ShortcutAction"))) Parts.RunStatic(T("Services.CaptureSettings"), "SetShortcutText", action, "");   // nothing to grab
        var type = T("App");
        if (way == "off") Parts.SetStatic(type, "CloseToTray", false);
        Parts.SetStatic(type, "Args", way == "start" ? new[] { "--theme", "Dark", "--tray" } : new[] { "--theme", "Dark" });
        var configure = typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0);
        var builder = ((AppBuilder)Parts.Need(configure.MakeGenericMethod(type).Invoke(null, null))).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)Parts.GetStatic(app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", All) != null), "Fonts"))
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        var life = new ClassicDesktopStyleApplicationLifetime();
        builder.SetupWithLifetime(life);
        object running = Parts.Need(Application.Current);

        int exits = 0;
        bool closed = false;
        life.Exit += (_, _) => exits++;
        if (way == "start")
        {
            var editor = Parts.Need(type.GetProperty("EditorWindow", All), "EditorWindow");
            Say("it starts out of sight", !Until(() => editor.GetValue(running) is Window { IsVisible: true }, 3));
            Say("without a tray its window comes up", Until(() => editor.GetValue(running) is Window { IsVisible: true }, 45));
            if (_failed > 0) return _failed;
        }
        var window = (Window)Parts.Get(running, "EditorWindow");
        window.Closed += (_, _) => closed = true;
        Until(() => window.IsVisible, 10);
        Wait(1);   // the desktop's answer about its tray

        bool none = way is "none" or "start";
        Say(none ? "App Settings doesn't offer the box" : "App Settings offers the box", Offered() == (none ? (false, false) : (true, true)));
        if (way == "tray")
        {
            var menu = (ContextMenu)Parts.Get(window, "CaptureMenu");
            Parts.Run(window, "CaptureBtn_Click", Parts.Get(window, "CaptureBtn"), null);
            Until(() => menu.IsOpen, 5);
            bool open = menu.IsOpen;
            PressX();
            Until(() => !window.IsVisible, 5);
            Say("the X puts the window away and closes its menu", !window.IsVisible && open && !menu.IsOpen);
            Wait(1);
            Say("KillerShot runs on", exits == 0 && !closed);
            Parts.Run(running, "ShowEditor");
            Until(() => window.IsVisible, 5);
            Say("Open brings the same window back", window.IsVisible && ReferenceEquals(Parts.Get(running, "EditorWindow"), window));
            Say("and it shows its content", Until(() => ((Control)Parts.Get(window, "RootGrid")).Opacity == 1, 5));

            // App Settings is open beside the window, and nobody has to close it first.
            Parts.Run(window, "ShowAppSettings");
            Wait(0.3);
            var beside = (Window)Parts.Get(window, "TestAppSettingsWindow");
            PressX();
            Say("App Settings goes with the window", Until(() => !window.IsVisible && !beside.IsVisible, 5) && exits == 0);
            Parts.Run(running, "ShowEditor");
            Say("and comes back with it", Until(() => window.IsVisible && beside.IsVisible, 5));
            beside.Close();
            Wait(0.3);

            // A dialog that waits for an answer keeps the window: put away, it would never be answered.
            var asking = new Window();
            _ = asking.ShowDialog(window);
            Wait(0.5);
            window.Close();
            Wait(1);
            Say("a window with an open question stays", window.IsVisible && asking.IsVisible && exits == 0);
            asking.Close();

            PressX();
            Until(() => !window.IsVisible, 5);
            Wait(0.5);
            tray.Dispose();
            Say("when the tray goes away, the window comes back", !window.IsVisible && Until(() => window.IsVisible, 12));
            Say("and App Settings doesn't offer the box any more", Offered() == (false, false));
        }
        if (way == "logout") life.TryShutdown(); else PressX();
        Until(() => exits > 0, 10);
        Say(way switch { "logout" => "a logout ends KillerShot instead of hiding it", "tray" => "without the tray the X quits", "off" => "the X quits with the box off", _ => "the X quits on a desktop without a tray" }, exits == 1 && closed);
        Console.WriteLine(_failed == 0 ? $"PASS {way}" : $"{_failed} FAILED {way}");
        return _failed;

        // Whether App Settings shows the box, and the sentence under it.
        (bool Box, bool Note) Offered()
        {
            Parts.Run(window, "ShowAppSettings");
            Wait(0.3);
            var dialog = (Window)Parts.Get(window, "TestAppSettingsWindow");
            var box = (Control)Parts.Get(dialog, "CloseToTrayBox");
            var all = ((Panel)Parts.Need(box.Parent)).Children;
            var shown = (box.IsVisible, all[all.IndexOf(box) + 1].IsVisible);
            dialog.Close();
            Wait(0.3);
            return shown;
        }
        void PressX() => ((Button)Parts.Get(window, "CloseBtn")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Wait(double seconds) => Until(() => false, seconds);
        // The app's own loop, a piece at a time. RunJobs alone runs no timers.
        bool Until(Func<bool> seen, double seconds)
        {
            for (var clock = Stopwatch.StartNew(); clock.Elapsed.TotalSeconds < seconds;)
            {
                Dispatcher.UIThread.MainLoop(new CancellationTokenSource(20).Token);
                if (seen()) return true;
            }
            return false;
        }
    }

    private static void Say(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) _failed++;
    }
}
