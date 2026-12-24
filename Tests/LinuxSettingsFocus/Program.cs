using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

// A settings window that closes leaves the keyboard with the text box somebody is typing in, in the main window. It starts the
// whole built Linux app without a display, on settings of its own, and opens no window. Run it on Linux:
//   dotnet LinuxSettingsFocus.dll <folder with KillerShot.dll>
internal static class Program
{
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        string home = Directory.CreateTempSubdirectory("kst-focus").FullName;
        // Before the app reads them: this run's own folders, and no desktop to ask for anything.
        foreach (string name in new[] { "HOME", "XDG_CONFIG_HOME", "XDG_DATA_HOME", "XDG_CACHE_HOME", "XDG_RUNTIME_DIR" })
            Environment.SetEnvironmentVariable(name, Directory.CreateDirectory(Path.Combine(home, name)).FullName);
        Environment.SetEnvironmentVariable("WAYLAND_DISPLAY", null);
        Environment.SetEnvironmentVariable("XDG_SESSION_TYPE", "x11");
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", "unix:path=/nonexistent");
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
        var app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        Type T(string name) => app.GetType("KillerShot." + name, true)!;
        UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);

        Parts.RunStatic(app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", (System.Reflection.BindingFlags)60) != null),
            "UseFolder", Directory.CreateDirectory(Path.Combine(home, "settings")).FullName);
        Parts.RunStatic(T("Services.CaptureLibrary"), "UseFolder", Path.Combine(home, "library"));
        foreach (var action in Enum.GetValues(T("Capture.ShortcutAction")))
            Parts.RunStatic(T("Services.CaptureSettings"), "SetShortcutText", action, "");   // nothing to grab
        Parts.SetStatic(T("App"), "Args", new[] { "--theme", "Dark" });
        var builder = ((AppBuilder)typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0)
            .MakeGenericMethod(T("App")).Invoke(null, null)!).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)Parts.GetStatic(app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", (System.Reflection.BindingFlags)60) != null), "Fonts"))
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        builder.SetupWithLifetime(new ClassicDesktopStyleApplicationLifetime());

        var running = Parts.Need(Application.Current);
        var window = (Window)Parts.Get(running, "EditorWindow");
        var search = (TextBox)Parts.Get(window, "SearchBox");
        foreach (string which in new[] { "App Settings", "Capture Settings", "Video Settings" })
        {
            Window settings = Open(which);
            window.Activate();
            Run();
            Parts.Run(Parts.Get(window, "Library"), "FocusSearch");
            Run();
            search.Text = "";
            var at = search.TranslatePoint(new Point(40, search.Bounds.Height / 2), window) ?? throw new InvalidOperationException("the search box has no place");
            window.MouseMove(at);
            window.MouseDown(at, MouseButton.Left);
            window.MouseUp(at, MouseButton.Left);
            window.KeyTextInput("some");
            Say($"{which} is open, and typing goes to the search box ({search.Text})", settings.IsVisible && search.IsFocused && search.Text == "some");
            settings.Close();
            Run();
            window.KeyTextInput(" words");
            Say($"{which} closes, and what is typed next goes there too ({search.Text})", !settings.IsVisible && search.IsFocused && search.Text == "some words");
        }

        Directory.Delete(home, true);
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed;

        Window Open(string which)
        {
            if (which == "App Settings") Parts.Run(window, "ShowAppSettings");
            else Parts.Run(window, "OpenSettingsWindow", Parts.Get(window, which == "Capture Settings" ? "CaptureCard" : "VideoCard"));
            Run();
            return which == "App Settings" ? (Window)Parts.Get(window, "_appSettings")
                : (Window)Parts.Get(Parts.Get(window, which == "Capture Settings" ? "CaptureCard" : "VideoCard"), "Window");
        }
        void Run() { for (int i = 0; i < 20; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Thread.Sleep(20); } }
    }

    private static void Say(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) _failed++;
    }
}
