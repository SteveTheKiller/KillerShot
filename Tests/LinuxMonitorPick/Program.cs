using System.Diagnostics;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

// Which monitor a Monitor capture from a key or the tray takes on Linux. Wayland doesn't say where the pointer is, so with more
// than one monitor a click on the picture of the desktop picks it. Under X11, and with one monitor, it is taken at once. It
// starts the whole built Linux app without a display, on settings of its own, hands it a made-up desktop of two monitors, saves
// a picture of the overlay, and opens no window. Run it on Linux, once each way:
//   dotnet LinuxMonitorPick.dll <folder with KillerShot.dll> <wayland or x11> <picture folder>
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private const int Wide = 1920, High = 1080, SmallWide = 1280, SmallHigh = 1024;   // the right monitor is the smaller one
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        bool wayland = args[1] == "wayland";
        string home = Directory.CreateTempSubdirectory("kst-pick").FullName, pictures = Directory.CreateDirectory(args[2]).FullName;
        foreach (string name in new[] { "HOME", "XDG_CONFIG_HOME", "XDG_DATA_HOME", "XDG_CACHE_HOME", "XDG_RUNTIME_DIR" })
            Environment.SetEnvironmentVariable(name, Directory.CreateDirectory(Path.Combine(home, name)).FullName);
        Environment.SetEnvironmentVariable("WAYLAND_DISPLAY", wayland ? "wayland-none" : null);
        Environment.SetEnvironmentVariable("XDG_SESSION_TYPE", args[1]);
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", "unix:path=/nonexistent");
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
        object running = Parts.Need(Application.Current), capture = Parts.Get(running, "Capture");
        var monitor = Enum.Parse(T("Capture.ShortcutAction"), "Monitor");
        Until(() => ((Window)Parts.Get(running, "EditorWindow")).IsVisible, 10);

        Freeze(2);
        if (wayland)
        {
            Say("a click on the right monitor takes that one", Pick(overlay => Click(overlay, 1000, 300)) == "right 1280x1024");
            Say("a click on the left monitor takes that one", Pick(overlay => Click(overlay, 300, 300)) == "left 1920x1080");
            Say("Right and Enter take the right monitor", Pick(overlay => { overlay.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None); overlay.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None); }) == "right 1280x1024");
            Say("Escape takes nothing", Pick(overlay => overlay.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None)) == "nothing");
            Freeze(1);
        }
        Say(wayland ? "with one monitor there is nothing to pick" : "X11 knows where the pointer is, so there is nothing to pick", Pick(null) == "left 1920x1080");

        Directory.Delete(home, true);
        Console.WriteLine(_failed == 0 ? $"PASS {args[1]}" : $"{_failed} FAILED {args[1]}");
        return _failed;

        // Starts a Monitor capture as a key does, answers its overlay, and says what was taken.
        string Pick(Action<Window>? answer)
        {
            var before = capture.GetType().GetProperty("Last", All)!.GetValue(capture);
            var taking = (Task)Parts.Need(Parts.Run(capture, "StartFromShortcut", monitor, IntPtr.Zero));
            Until(() => taking.IsCompleted || Overlays().Length > 0, 5);
            var overlays = Overlays();
            if (answer == null ? overlays.Length > 0 : overlays.Length != 1) { foreach (var open in overlays) open.Close(); Until(() => taking.IsCompleted, 5); return $"{overlays.Length} overlays"; }
            if (answer != null)
            {
                (overlays[0].Width, overlays[0].Height) = (1280, 720);   // the desktop makes it as large as one monitor
                Until(() => overlays[0].Bounds.Width == 1280, 2);
                overlays[0].MouseMove(new Point(300, 300));   // over the left monitor
                Until(() => false, 0.3);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(3);
                overlays[0].CaptureRenderedFrame()!.Save(Path.Combine(pictures, "monitor-pick.png"), new PngBitmapEncoderOptions());
                answer(overlays[0]);
            }
            Until(() => taking.IsCompleted, 10);
            var last = (Bitmap?)capture.GetType().GetProperty("Last", All)!.GetValue(capture);
            if (last == null || ReferenceEquals(last, before)) return "nothing";
            return $"{(Blue(last) ? "left" : "right")} {last.PixelSize.Width}x{last.PixelSize.Height}";
        }

        Window[] Overlays() => [.. life.Windows.Where(w => w.GetType().Name == "RegionOverlay" && w.IsVisible)];
        static void Click(Window overlay, double x, double y)
        {
            overlay.MouseMove(new Point(x, y));
            overlay.MouseDown(new Point(x, y), MouseButton.Left);
            overlay.MouseUp(new Point(x, y), MouseButton.Left);
        }

        // A desktop of one or two monitors: the left one blue, the right one red, and black where there is no monitor.
        void Freeze(int monitors)
        {
            Type rect = Parts.Need(app.GetType("KillerShot.Native.Win32+RECT")), bounds = T("Capture.MonitorBounds"), desktop = T("Capture.FrozenDesktop");
            object Rect(int left, int top, int right, int bottom) => Activator.CreateInstance(rect, left, top, right, bottom)!;
            int width = monitors == 2 ? Wide + SmallWide : Wide;
            var pixels = new byte[width * High * 4];
            for (int y = 0; y < High; y++)
                for (int x = 0; x < width; x++)
                {
                    int at = (y * width + x) * 4;
                    if (x < Wide) pixels[at] = 200; else if (y < SmallHigh) pixels[at + 2] = 200;
                    pixels[at + 3] = 255;
                }
            var list = Array.CreateInstance(bounds, monitors);
            list.SetValue(Activator.CreateInstance(bounds, (IntPtr)1, Rect(0, 0, Wide, High), true), 0);
            if (monitors == 2) list.SetValue(Activator.CreateInstance(bounds, (IntPtr)2, Rect(Wide, 0, width, SmallHigh), false), 1);
            object frozen = Activator.CreateInstance(desktop, All, null, [Rect(0, 0, width, High), pixels, list, Array.CreateInstance(T("Capture.WindowBounds"), 0), null, true], null)!;
            var kind = typeof(Func<,>).MakeGenericType(typeof(bool), desktop);
            Parts.Set(capture, "Freeze", Expression.Lambda(kind, Expression.Constant(frozen, desktop), Expression.Parameter(typeof(bool))).Compile());
        }

        static unsafe bool Blue(Bitmap picture)
        {
            var pixel = stackalloc byte[4];
            picture.CopyPixels(new PixelRect(picture.PixelSize.Width / 2, picture.PixelSize.Height / 2, 1, 1), (IntPtr)pixel, 4, 4);
            return pixel[0] > pixel[2];
        }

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

    private static void Say(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) _failed++;
    }
}
