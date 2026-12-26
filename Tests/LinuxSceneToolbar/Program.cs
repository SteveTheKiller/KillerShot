using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;

// The Scenes page's toolbar shows words in a wide window and icons in a narrow one. Whichever it shows, each button is as
// wide as what is in it, and none lies over Record scene. It starts the whole built Linux app without a display and opens
// no window. Run it on Linux:
//   dotnet LinuxSceneToolbar.dll <folder with KillerShot.dll> [folder for pictures]
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        string? pictures = args.Length > 1 ? Directory.CreateDirectory(args[1]).FullName : null;
        string home = Directory.CreateTempSubdirectory("kst-bar").FullName;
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
        (window.Width, window.Height) = (1200, 600);
        Run(40);
        Parts.Run(window, "ShowScenes");
        Run(30);
        var bar = (Panel)Parts.Get(window, "SceneBar");
        var actions = (Panel)Parts.Get(window, "SceneActions");

        Check("at first", 1200, words: true);
        Check("made narrow", 640, words: false);
        Check("made wide again", 1200, words: true);
        Check("a little narrower", 1100, words: true);
        Check("narrow once more", 640, words: false);
        // The window changes its size while the album shows.
        Parts.Run(window, "ToggleLibrary");
        window.Width = 1200;
        Run(30);
        Parts.Run(window, "ShowScenes");
        Check("wide after the album", 1200, words: true);

        Directory.Delete(home, true);
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed == 0 ? 0 : 1;

        void Check(string when, double width, bool words)
        {
            window.Width = width;
            Run(40);
            if (pictures != null) window.CaptureRenderedFrame()?.Save(Path.Combine(pictures, when.Replace(' ', '-') + ".png"), new PngBitmapEncoderOptions());
            var buttons = bar.Children.OfType<Button>().Where(b => b.IsVisible).ToArray();
            var sources = buttons.Skip(2).ToArray();
            Say($"{when}: the sources have {(words ? "words" : "icons only")}", sources.Length == 6 && sources.All(b => b.GetVisualDescendants().OfType<StackPanel>().Any() == words));
            foreach (var button in sources)
            {
                var content = (Control)Parts.Need(button.Content);
                // What the content asks for with all the room in the world, beside what it got.
                content.InvalidateMeasure();
                content.Measure(Size.Infinity);
                double needs = content.DesiredSize.Width + button.Padding.Left + button.Padding.Right;
                Say($"{when}: a button is as wide as what is in it ({button.Bounds.Width:0.#}, {needs:0.#})",
                    words ? Math.Abs(button.Bounds.Width - needs) < 1.5 : button.Bounds.Width == button.Width);
            }
            double end = buttons[^1].TranslatePoint(new Point(buttons[^1].Bounds.Width, 0), window)!.Value.X;
            double start = actions.Children.OfType<Button>().First().TranslatePoint(default, window)!.Value.X;
            Say($"{when}: the last one ends before Record scene ({end:0}, {start:0})", end <= start);
            Run(10);
        }
        static void Run(int times) { for (int i = 0; i < times; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Thread.Sleep(10); } }
    }

    private static void Say(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) _failed++;
    }
}
