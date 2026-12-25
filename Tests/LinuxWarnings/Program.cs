using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Tmds.DBus.Protocol;

// KillerShot's warnings on a Linux desktop without notifications: they come in a small window of its own, one at a time, and
// what only informs stays quiet. Where the desktop shows notifications, there is no such window. It starts the whole built
// Linux app without a display, on settings and a session bus of its own, saves a picture of the window, and opens none. Run it
// on Linux with dbus-daemon installed:
//   dotnet LinuxWarnings.dll <folder with KillerShot.dll> <picture folder>
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static int _failed;

    private static int Main(string[] args)
    {
        string home = Directory.CreateTempSubdirectory("kst-warnings").FullName;
        using var daemon = Parts.Need(Process.Start(new ProcessStartInfo("dbus-daemon", "--session --nofork --print-address=1 --address=unix:tmpdir=/tmp") { RedirectStandardOutput = true }), "dbus-daemon");
        try { return Run(Path.GetFullPath(args[0]), Directory.CreateDirectory(args[1]).FullName, home, Parts.Need(daemon.StandardOutput.ReadLine(), "the address of dbus-daemon")); }
        finally { daemon.Kill(); Directory.Delete(home, true); }
    }

    private static int Run(string folder, string pictures, string home, string address)
    {
        foreach (string name in new[] { "HOME", "XDG_CONFIG_HOME", "XDG_DATA_HOME", "XDG_CACHE_HOME", "XDG_RUNTIME_DIR" })
            Environment.SetEnvironmentVariable(name, Directory.CreateDirectory(Path.Combine(home, name)).FullName);
        Environment.SetEnvironmentVariable("WAYLAND_DISPLAY", null);
        Environment.SetEnvironmentVariable("XDG_SESSION_TYPE", "x11");
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", address);
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
        var app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        Type T(string name) => app.GetType("KillerShot." + name, true)!;
        UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);
        Parts.RunStatic(app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", All) != null), "UseFolder", Directory.CreateDirectory(Path.Combine(home, "settings")).FullName);
        Parts.RunStatic(T("Services.CaptureLibrary"), "UseFolder", Path.Combine(home, "library"));
        foreach (var action in Enum.GetValues(T("Capture.ShortcutAction")))
            Parts.RunStatic(T("Services.CaptureSettings"), "SetShortcutText", action, "");   // nothing to grab
        Parts.SetStatic(T("App"), "Args", new[] { "--theme", "Dark" });
        var builder = ((AppBuilder)typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0)
            .MakeGenericMethod(T("App")).Invoke(null, null)!).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)Parts.GetStatic(app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", All) != null), "Fonts"))
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        var life = new ClassicDesktopStyleApplicationLifetime();
        builder.SetupWithLifetime(life);
        object running = Parts.Need(Application.Current), tray = Parts.Get(running, "Tray");
        var editor = (Window)Parts.Get(running, "EditorWindow");
        Until(() => editor.IsVisible, 10);
        var show = Parts.Need(tray.GetType().GetMethod("ShowInfo", All, [typeof(string), typeof(string)]));
        void Warn(string title, string text) => Parts.Run(tray, "ShowWarning", title, text);

        // Nothing on this bus shows notifications.
        show.Invoke(tray, ["Saved", "picture.png"]);
        Until(() => Windows().Length > 0, 1.5);
        Say("what only informs opens no window", Windows().Length == 0);
        Warn("Capture failed", "The desktop refused the picture.");
        Say("a warning comes in KillerShot's own window", Until(() => Shown() == "Capture failed / The desktop refused the picture.", 5));
        Say("the editor works on beside it", editor.IsEnabled && !Windows()[0].IsDialog && Windows()[0].Owner == editor);
        Until(() => false, 0.5);
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(3);
        Windows()[0].CaptureRenderedFrame()!.Save(Path.Combine(pictures, "warning.png"), new PngBitmapEncoderOptions());
        Warn("Not saved", "The disk is full.");
        Say("the next one takes its place", Until(() => Shown() == "Not saved / The disk is full.", 5) && Windows().Length == 1);
        ((Button)Parts.Get(Windows()[0], "OkButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Say("OK closes it", Until(() => Windows().Length == 0, 5));

        // With the editor in the tray there is no window to belong to.
        editor.Hide();
        Warn("Capture failed", "Again.");
        Say("it comes with the editor out of sight too", Until(() => Shown() == "Capture failed / Again.", 5) && Windows()[0].Owner == null);
        Windows()[0].Close();
        Until(() => Windows().Length == 0, 5);

        // A desktop that shows notifications.
        using var bus = new DBusConnection(address);
        var desktop = new Desktop();
        Task.Run(async () =>
        {
            await bus.ConnectAsync();
            bus.AddMethodHandler(desktop);
            await bus.RequestNameAsync("org.freedesktop.Notifications", RequestNameOptions.None);
        }).GetAwaiter().GetResult();
        Warn("Not saved", "The disk is full.");
        Say("the desktop's notification gets the warning", Until(() => desktop.Shown == "Not saved / The disk is full.", 5));
        Until(() => Windows().Length > 0, 1.5);
        Say("and no window comes with it", Windows().Length == 0);

        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed;

        Window[] Windows() => [.. life.Windows.Where(w => w.GetType().Name == "ConfirmDialog" && w.IsVisible)];
        string? Shown() => Windows().FirstOrDefault() is { } window
            ? ((TextBlock)Parts.Get(window, "HeadingText")).Text + " / " + ((TextBlock)Parts.Get(window, "DetailText")).Text : null;
        // The app's own loop, a piece at a time. RunJobs alone runs no timers.
        static bool Until(Func<bool> seen, double seconds)
        {
            for (var clock = Stopwatch.StartNew(); clock.Elapsed.TotalSeconds < seconds;)
            {
                Dispatcher.UIThread.MainLoop(new CancellationTokenSource(20).Token);
                if (seen()) return true;
            }
            return false;
        }
    }

    /// <summary>A desktop's notification service, which notes the last one it was given.</summary>
    private sealed class Desktop : IPathMethodHandler
    {
        internal volatile string? Shown;
        public string Path => "/org/freedesktop/Notifications";
        public bool HandlesChildPaths => false;

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            if (context.Request.MemberAsString == "GetCapabilities")
            {
                using var can = context.CreateReplyWriter("as");
                can.WriteArray(new[] { "body" });
                context.Reply(can.CreateMessage());
                return default;
            }
            if (context.Request.MemberAsString != "Notify") { context.ReplyUnknownMethodError(); return default; }
            var asked = context.Request.GetBodyReader();
            asked.ReadString();
            asked.ReadUInt32();
            asked.ReadString();
            Shown = asked.ReadString() + " / " + asked.ReadString();
            using var reply = context.CreateReplyWriter("u");
            reply.WriteUInt32(7);
            context.Reply(reply.CreateMessage());
            return default;
        }
    }

    private static void Say(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) _failed++;
    }
}
