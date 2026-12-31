using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;

// The shortcuts every Killer app has in common, pressed in the whole built Linux app: what each does over the album, the files and
// the scenes, that the keys they replaced do nothing, and that a key somebody gave to a capture stays theirs. It starts the app
// without a display, takes no picture, opens no web page and no window. Run it on Linux:
//   dotnet LinuxSharedKeys.dll <folder with KillerShot.dll>
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static int _failed;

    private static void Say(string what, bool ok, string detail = "")
    {
        Console.WriteLine((ok ? "PASS: " : "FAIL: ") + what + (detail.Length > 0 ? ": " + detail : ""));
        if (!ok) _failed++;
    }

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        string home = Directory.CreateTempSubdirectory("kst-keys").FullName;
        // Before the app reads them: this run's own folders, and no desktop to ask for anything.
        foreach (string name in new[] { "HOME", "XDG_CONFIG_HOME", "XDG_DATA_HOME", "XDG_CACHE_HOME", "XDG_RUNTIME_DIR" })
            Environment.SetEnvironmentVariable(name, Directory.CreateDirectory(Path.Combine(home, name)).FullName);
        Environment.SetEnvironmentVariable("WAYLAND_DISPLAY", null);
        Environment.SetEnvironmentVariable("DISPLAY", null);
        Environment.SetEnvironmentVariable("XDG_SESSION_TYPE", "x11");
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", "unix:path=/nonexistent");
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
        var app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        Type T(string name) => Parts.Need(app.GetType("KillerShot." + name), name);
        UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);

        Type settings = app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", All) != null), actions = T("Capture.ShortcutAction");
        Parts.RunStatic(settings, "UseFolder", Directory.CreateDirectory(Path.Combine(home, "settings")).FullName);
        Parts.RunStatic(T("Services.CaptureLibrary"), "UseFolder", Path.Combine(home, "library"));
        // An update from 2.0.x: what it had stays, whether it was stored or not.
        var before = new Dictionary<string, string>
        {
            ["LastMode"] = "Print Screen", ["Window"] = "Alt+Print Screen", ["Monitor"] = "Ctrl+Print Screen", ["AllMonitors"] = "Shift+Print Screen",
            ["Video"] = "Ctrl+Shift+Print Screen", ["RepeatRegion"] = "Ctrl+Alt+Print Screen", ["Interval"] = "", ["ScenePicture"] = "Pause",
        };
        string? Has(string action) => (string?)Parts.RunStatic(T("Services.CaptureSettings"), "ShortcutText", Enum.Parse(actions, action));
        void Give(string action, string keys) => Parts.RunStatic(settings, "Set", "Shortcut." + action, keys);
        Say("with no capture key stored, the ones of 2.0.2 are there", before.All(b => Has(b.Key) == b.Value));
        foreach (var (action, keys) in before) Give(action, keys);
        Say("the ones of 2.0.2 written in the settings stay", before.All(b => Has(b.Key) == b.Value));

        // A web page would open in somebody's browser.
        var pages = new List<string>();
        Parts.SetStatic(T("Services.WebLink"), "Opener", (Action<string>)pages.Add);
        Parts.SetStatic(T("App"), "Args", new[] { "--theme", "Dark" });
        var configure = typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0);
        var builder = ((AppBuilder)Parts.Need(configure.MakeGenericMethod(T("App")).Invoke(null, null))).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)Parts.GetStatic(app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", All) != null), "Fonts"))
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        var lifetime = new ClassicDesktopStyleApplicationLifetime();
        builder.SetupWithLifetime(lifetime);
        object running = Parts.Need(Application.Current);
        var window = (Window)Parts.Get(running, "EditorWindow");
        (window.Width, window.Height) = (1200, 600);
        window.Activate();
        Run(40);

        var asked = new List<object?>();
        Parts.Set(window, "TestCaptureStarts", (Action<object?>)asked.Add);
        const RawInputModifiers ctrl = RawInputModifiers.Control, shift = RawInputModifiers.Shift, alt = RawInputModifiers.Alt;
        void Press(Key key, PhysicalKey place, RawInputModifiers held)
        {
            window.KeyPress(key, held, place, null);
            if (Leaving()) return;   // the window may be gone
            window.KeyRelease(key, held, place, null);
            Run(6);
        }
        ContextMenu Menu(string name) => (ContextMenu)Parts.Get(window, name);
        bool Opened(string name) { bool open = Menu(name).IsOpen; Menu(name).Close(); Run(6); return open; }
        bool Leaving() => (bool)Parts.Get(running, "IsExiting");
        object library = Parts.Get(window, "Library");

        foreach (var (place, go) in new (string, Action)[]
        {
            ("the album", () => Parts.Run(library, "SetView", "shelves")), ("the files", () => Parts.Run(library, "SetView", "files")), ("the scenes", () => Parts.Run(window, "ShowScenes")),
        })
        {
            go(); Run(60);
            asked.Clear(); pages.Clear();
            Press(Key.K, PhysicalKey.K, alt | shift);
            Say($"over {place} Alt+Shift+K opens the theme menu", Opened("ThemeMenu"));
            Press(Key.J, PhysicalKey.J, alt | shift);
            Say($"over {place} Alt+Shift+J opens the language menu", Opened("LangMenu"));
            Press(Key.Q, PhysicalKey.Q, alt | shift);
            Say($"over {place} Alt+Shift+Q reads a QR code", asked is [{ } mode] && mode.ToString() == "Qr", string.Join(", ", asked));
            Press(Key.F12, PhysicalKey.F12, shift);
            Say($"over {place} Shift+F12 opens the release notes", pages is [{ } page] && page.Contains("releases") && !((Control)Parts.Get(window, "AboutOverlay")).IsVisible, string.Join(", ", pages));
            Press(Key.T, PhysicalKey.T, alt | shift); bool theme = Opened("ThemeMenu");
            Press(Key.L, PhysicalKey.L, alt | shift); bool language = Opened("LangMenu");
            Press(Key.X, PhysicalKey.X, ctrl | shift);
            Say($"over {place} the keys they replaced do nothing", !theme && !language && !Leaving() && asked.Count == 1 && pages.Count == 1);
        }

        // Somebody's own capture keys, while the desktop doesn't have them for KillerShot.
        var mine = new Dictionary<string, string> { ["Window"] = "Ctrl+Q", ["Monitor"] = "Alt+Shift+Q", ["AllMonitors"] = "Alt+Shift+K", ["Video"] = "Alt+Shift+J", ["RepeatRegion"] = "Shift+F12" };
        foreach (var (action, keys) in mine) Give(action, keys);
        Parts.Run(window, "OnKeysChanged");
        asked.Clear(); pages.Clear();
        Press(Key.Q, PhysicalKey.Q, ctrl);
        Say("Ctrl+Q as somebody's capture key doesn't exit", !Leaving());
        Press(Key.Q, PhysicalKey.Q, alt | shift);
        Press(Key.K, PhysicalKey.K, alt | shift); bool themed = Opened("ThemeMenu");
        Press(Key.J, PhysicalKey.J, alt | shift); bool spoken = Opened("LangMenu");
        Press(Key.F12, PhysicalKey.F12, shift);
        Say("and the other new keys do nothing either when they are somebody's", asked.Count == 0 && pages.Count == 0 && !themed && !spoken);
        Say("their keys are stored as they were", mine.All(m => Has(m.Key) == m.Value));
        string Tip(string name) => ToolTip.GetTip((Control)Parts.Get(window, name)) as string ?? "";
        Say("the theme and language buttons name no key then", !Tip("ThemeButton").Contains("Alt+") && !Tip("LangButton").Contains("Alt+") && Tip("ThemeButton").Length > 0, Tip("ThemeButton") + ", " + Tip("LangButton"));
        foreach (var (action, keys) in before) Give(action, keys);
        Parts.Run(window, "OnKeysChanged");
        Say("and they name theirs again", Tip("ThemeButton").Contains("Alt+Shift+K") && Tip("LangButton").Contains("Alt+Shift+J"), Tip("ThemeButton") + ", " + Tip("LangButton"));
        Say("a screen reader hears the buttons' names without their keys", new[] { "ThemeButton", "LangButton" }.All(n => AutomationProperties.GetName((Control)Parts.Get(window, n)) is { Length: > 0 } said && !said.Contains("Alt")));

        Press(Key.Q, PhysicalKey.Q, ctrl);
        for (int i = 0; i < 100 && !Leaving(); i++) Run(2);
        Say("Ctrl+Q exits", Leaving());
        Console.WriteLine(_failed == 0 ? "ALL PASS" : _failed + " FAILED");
        Environment.Exit(_failed);
        return _failed;

        static void Run(int times)
        {
            for (int i = 0; i < times; i++)
            {
                var frame = new DispatcherFrame();
                using var _ = new Timer(_ => Dispatcher.UIThread.Post(() => frame.Continue = false, DispatcherPriority.Background), null, 10, Timeout.Infinite);
                Dispatcher.UIThread.PushFrame(frame);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            }
        }
    }
}
