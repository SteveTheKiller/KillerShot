using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tmds.DBus.Protocol;

// "Close to system tray" on Linux. Where the desktop shows tray icons, closing the window leaves KillerShot running and it comes
// back as it was, also when the tray goes away. Elsewhere closing quits, and App Settings doesn't offer the box. It starts the
// whole built Linux app without a display, on settings and a session bus of its own, and opens no window. Run it on Linux with
// dbus-daemon installed, once each way:
//   dotnet LinuxCloseToTray.dll <folder with KillerShot.dll> <tray, off, logout, term, edits, edits-session, none or start>
// "tray" has a desktop with a tray, "off" has one too but the box isn't ticked, "logout" ends the session and "term"
// does it with SIGTERM, "edits" and "edits-session" do the same with an edit nobody saved, "none" has no tray,
// and "start" has none either and starts KillerShot out of sight, as at sign-in.
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static int _failed;

    [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "kill")]
    private static extern int Kill(int process, int signal);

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
        if (way is "edits" or "edits-session")
        {
            string file = Path.Combine(home, "picture.png");
            new Avalonia.Media.Imaging.WriteableBitmap(new PixelSize(40, 30), new Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Opaque)
                .Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            Say("a picture opens", Parts.Run(running, "OpenImage", file) is true);
            object document = Parts.Get(running, "Document");
            var crop = Parts.Need(document.GetType().GetMethod("Crop", All), "Crop");
            crop.Invoke(document, [Activator.CreateInstance(crop.GetParameters()[0].ParameterType, 0, 0, 20, 15)]);
            PressX();
            Until(() => !window.IsVisible, 5);
            Say("it's in the tray with an edit nobody saved", !window.IsVisible && (bool)Parts.Get(document, "Dirty"));

            string discard = (string)Parts.Need(Parts.RunStatic(T("Services.LocaleManager"), "Loc", "Str_Rec_Cancel"));
            Say("the end of the session asks first", Ends(b => b.Name == "CancelButton"));
            Wait(1);
            Say("Cancel keeps KillerShot and the edit", exits == 0 && !closed && (bool)Parts.Get(document, "Dirty") && Question() == null);
            Say("the next one asks again", Ends(b => Equals(b.Content, discard)));
        }
        else if (way == "term") Kill(Environment.ProcessId, 15);
        else if (way == "logout") life.TryShutdown();
        else PressX();
        Until(() => exits > 0, 10);
        Say(way switch { "logout" or "term" => "a logout ends KillerShot instead of hiding it", "edits" or "edits-session" => "and once it's answered KillerShot ends", "tray" => "without the tray the X quits", "off" => "the X quits with the box off", _ => "the X quits on a desktop without a tray" }, exits == 1 && closed);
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
        // Most desktops end a session with SIGTERM, and one with an X session manager asks the toolkit.
        // The question has a loop of its own, so a timer looks for it and presses the button.
        bool Ends(Func<Button, bool> which)
        {
            bool? asked = null;
            var look = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            look.Tick += (_, _) =>
            {
                if (Question()?.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsVisible && which(b)) is not { } button) return;
                look.Stop();
                asked = exits == 0 && window.IsVisible;
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            };
            look.Start();
            if (way == "edits") Kill(Environment.ProcessId, 15);
            else Say("the session waits", !life.TryShutdown());
            Until(() => asked != null, 15);
            look.Stop();
            return asked == true;
        }
        Window? Question() => life.Windows.FirstOrDefault(w => w.GetType().Name == "ConfirmDialog" && w.IsVisible);
        void PressX() => ((Button)Parts.Get(window, "CloseBtn")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Wait(double seconds) => Until(() => false, seconds);
        // The app's own loop, a piece at a time. RunJobs alone runs no timers.
        bool Until(Func<bool> seen, double seconds)
        {
            for (var clock = Stopwatch.StartNew(); clock.Elapsed.TotalSeconds < seconds;)
            {
                if (exits > 0) return seen();   // its loop is over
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
