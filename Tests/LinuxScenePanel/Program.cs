using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;

// The Scenes panel's settings scroll above the shutter release, on one and the same surface. So no shadow draws a line across
// the panel there, and the settings themselves fade out while more of them lies past an edge. 98SE has neither. It starts the
// whole built Linux app without a display and opens no window. Run it on Linux:
//   dotnet LinuxScenePanel.dll <folder with KillerShot.dll> [folder for pictures]
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        string? pictures = args.Length > 1 ? Directory.CreateDirectory(args[1]).FullName : null;
        string home = Directory.CreateTempSubdirectory("kst-panel").FullName;
        // Before the app reads them: this run's own folders, and no desktop to ask for anything.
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

        Parts.RunStatic(app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", All) != null),
            "UseFolder", Directory.CreateDirectory(Path.Combine(home, "settings")).FullName);
        Parts.RunStatic(T("KillerShot.Services.CaptureLibrary"), "UseFolder", Path.Combine(home, "library"));
        foreach (var action in Enum.GetValues(T("KillerShot.Capture.ShortcutAction")))
            Parts.RunStatic(T("KillerShot.Services.CaptureSettings"), "SetShortcutText", action, "");   // nothing to grab
        Parts.SetStatic(T("KillerShot.App"), "Args", new[] { "--theme", "Dark" });
        var configure = typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0);
        var builder = ((AppBuilder)Parts.Need(configure.MakeGenericMethod(T("KillerShot.App")).Invoke(null, null))).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)Parts.GetStatic(app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", All) != null), "Fonts"))
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        builder.SetupWithLifetime(new ClassicDesktopStyleApplicationLifetime());
        var window = (Window)Parts.Get(Parts.Need(Application.Current), "EditorWindow");
        (window.Width, window.Height) = (1200, 620);
        Run(40);
        Parts.Run(window, "ShowScenes");
        // A webcam's settings are the longest. A screen in the scene would need a display.
        var studio = Parts.Get(window, "Studio");
        var set = Parts.Get(studio, "Set");
        var layout = Enum.Parse(T("KillerShot.Scenes.SceneLayout"), "WebcamOnly");
        Parts.Run(set, "Add", Parts.Run(window, "CreateScene", layout, "Scene"));
        Parts.Run(studio, "Edited");
        var page = Parts.Get(window, "_scenesPage");
        var sources = (System.Collections.IEnumerable)Parts.Get(Parts.Get(set, "Current"), "Sources");
        Parts.Run(page, "Select", Parts.Get(sources.Cast<object>().Last(), "Id"));
        Run(60);

        var manager = T("KillerShot.Services.ThemeManager");
        var apply = manager.GetMethods(All).First(m => m.Name == "Apply" && m.GetParameters() is [{ ParameterType.Name: "Theme" }, ..]);
        foreach (string theme in new[] { "Dark", "Light", "TrashPolka", "SE98" })
        {
            var parameters = apply.GetParameters();
            apply.Invoke(null, [Enum.Parse(parameters[0].ParameterType, theme), .. parameters.Skip(1).Select(p => p.DefaultValue)]);
            Run(60);
            Check(theme);
        }

        Directory.Delete(home, true);
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed == 0 ? 0 : 1;

        void Check(string theme)
        {
            var plate = (Control)Parts.Get(page, "Plate");
            var scroll = ((Panel)Parts.Need(plate.Parent)).Children.OfType<ScrollViewer>().Single();
            double most = scroll.Extent.Height - scroll.Viewport.Height;
            Say($"{theme}: there is enough to scroll ({most:0})", most >= 60);
            foreach (var (name, at) in new[] { ("top", 0.0), ("middle", most / 2), ("end", most) })
            {
                scroll.Offset = new Vector(0, at);
                Run(30);
                using var frame = Parts.Need(window.CaptureRenderedFrame());
                if (pictures != null) frame.Save(Path.Combine(pictures, $"{theme}-{name}.png"), new PngBitmapEncoderOptions());
                var edge = scroll.TranslatePoint(new Point(0, scroll.Bounds.Height), window)!.Value;
                double above = Light(frame, edge.X + 3, edge.Y - 9), below = Light(frame, edge.X + 3, edge.Y + 1);
                Say($"{theme}, {name}: the panel is as light above the release as beside it ({above:0.0}, {below:0.0})", Math.Abs(above - below) <= 4);
                var viewport = scroll.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ScrollContentPresenter>().First();
                var stops = (viewport.OpacityMask as Avalonia.Media.IGradientBrush)?.GradientStops;
                bool top = stops is { Count: > 0 } && stops[0].Color.A == 0, bottom = stops is { Count: > 0 } && stops[^1].Color.A == 0;
                bool fades = theme != "SE98";
                Say($"{theme}, {name}: it fades only where more lies past the edge", top == (fades && name != "top") && bottom == (fades && name != "end"));
            }
        }
        static void Run(int times) { for (int i = 0; i < times; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Thread.Sleep(10); } }
    }

    /// <summary>How light a strip of 9 by 8 is, left of the settings and the plate, whose margins are 14.</summary>
    private static double Light(Bitmap frame, double x, double y)
    {
        const int wide = 9, high = 8;
        var pixels = new byte[wide * high * 4];
        var hold = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try { frame.CopyPixels(new PixelRect((int)x, (int)y, wide, high), hold.AddrOfPinnedObject(), pixels.Length, wide * 4); }
        finally { hold.Free(); }
        return pixels.Where((_, i) => i % 4 != 3).Average(p => (double)p);
    }

    private static void Say(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) _failed++;
    }
}
