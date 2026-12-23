using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;

// How the main window goes on Linux. Its open menu and tooltip have to be closed while the window is still there: GNOME
// ends the app's connection over one that outlives its window. It starts the whole built Linux app without a display, on
// settings of its own, and opens no window. Run it on Linux, once each way:
//   dotnet LinuxWindowClose.dll <folder with KillerShot.dll> <button or tray>
// "button" closes the window with its X, "tray" exits while the window is hidden.
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static Assembly _app = null!;
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        bool button = args[1] == "button";
        string home = Directory.CreateTempSubdirectory("kst-close").FullName;
        // Before the app reads them: this run's own folders, and no desktop to ask for anything.
        foreach (string name in new[] { "HOME", "XDG_CONFIG_HOME", "XDG_DATA_HOME", "XDG_CACHE_HOME", "XDG_RUNTIME_DIR" })
            Environment.SetEnvironmentVariable(name, Directory.CreateDirectory(Path.Combine(home, name)).FullName);
        Environment.SetEnvironmentVariable("WAYLAND_DISPLAY", null);
        Environment.SetEnvironmentVariable("XDG_SESSION_TYPE", "x11");
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", "unix:path=/nonexistent");
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
        _app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);

        Settings.GetMethod("UseFolder", All)!.Invoke(null, [Directory.CreateDirectory(Path.Combine(home, "settings")).FullName]);
        T("Services.CaptureLibrary").GetMethod("UseFolder", All)!.Invoke(null, [Path.Combine(home, "library")]);
        foreach (var action in Enum.GetValues(T("Capture.ShortcutAction")))
            T("Services.CaptureSettings").GetMethod("SetShortcutText", All)!.Invoke(null, [action, ""]);   // nothing to grab
        var type = T("App");
        type.GetField("Args", All)!.SetValue(null, new[] { "--theme", "Dark" });
        var builder = ((AppBuilder)typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0)
            .MakeGenericMethod(type).Invoke(null, null)!).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)_app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", All) != null).GetProperty("Fonts", All)!.GetValue(null)!)
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        var life = new ClassicDesktopStyleApplicationLifetime();
        builder.SetupWithLifetime(life);

        int exits = 0;
        life.Exit += (_, _) => exits++;
        var window = (Window)type.GetProperty("EditorWindow", All)!.GetValue(Application.Current)!;
        Until(() => window.IsVisible);
        (window.Width, window.Height, window.Position) = (1000, 700, new PixelPoint(60, 40));
        Pump();

        const string place = "60,40,1000,700,0";
        var menu = (ContextMenu)Field("CaptureMenu");
        var tip = (Button)Field("CloseBtn");
        bool closed = false;
        string? kept = null;
        List<bool> asked = [], menus = [], tips = [];   // whether the close was called off; whether the window was still there
        window.Closing += (_, e) => asked.Add(e.Cancel);
        window.Closed += (_, _) => { closed = true; kept = Place(); };
        if (button)
        {
            window.GetType().GetMethod("CaptureBtn_Click", All)!.Invoke(window, [Field("CaptureBtn"), null]);
            Until(() => menu.IsOpen);
            ToolTip.SetIsOpen(tip, true);
            Pump();
            Say("a menu and a tooltip are open", menu.IsOpen && ToolTip.GetIsOpen(tip));
            menu.Closed += (_, _) => menus.Add(window.IsVisible);
            tip.PropertyChanged += (_, e) => { if (e.Property == ToolTip.IsOpenProperty) tips.Add(window.IsVisible); };
            tip.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        else
        {
            window.Hide();
            Pump();
            Say("hiding the window keeps its place", Place() == place);
            window.Position = new PixelPoint(0, 0);   // a hidden window may not know where it was
            type.GetMethod("RequestExit", All)!.Invoke(Application.Current, null);
        }
        Until(() => exits > 0);

        // The app is over here, so what follows was noted on the way.
        Say("the window closes and the app ends, once", closed && exits == 1);
        Say("the window's place is kept", kept == place);
        if (button)
        {
            Say("the menu closes once, before the window", menus is [true]);
            Say("the tooltip closes once, before the window", tips is [true]);
        }
        Say(button ? "the X is called off once for the exit, which closes the window" : "the exit closes the window", asked.SequenceEqual(button ? [true, false] : [false]));
        Console.WriteLine($"     Closing called off: {string.Join(", ", asked)}. Window there as the menu closed: {string.Join(", ", menus)}; as the tooltip did: {string.Join(", ", tips)}. Place: {kept}");
        Directory.Delete(home, true);
        Console.WriteLine(_failed == 0 ? $"PASS {args[1]}" : $"{_failed} FAILED {args[1]}");
        return _failed;

        object Field(string name) => window.GetType().GetField(name, All)!.GetValue(window)!;
        void Until(Func<bool> seen) { for (int i = 0; i < 500 && !seen(); i++) { Thread.Sleep(20); Dispatcher.UIThread.RunJobs(); } }
        void Pump() { for (int i = 0; i < 5; i++) Dispatcher.UIThread.RunJobs(); }
    }

    private static string? Place() => Settings.GetMethod("Get", All, [typeof(string)])!.Invoke(null, ["WindowPlacement"]) as string;
    private static Type T(string name) => _app.GetType("KillerShot." + name, true)!;
    private static Type Settings => _app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", All) != null);

    private static void Say(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) _failed++;
    }
}
