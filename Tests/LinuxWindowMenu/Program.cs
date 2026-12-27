using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

// On Linux, a right-click on the title bar and Alt+Space open the window menu and its tiles act on the window, and the mouse's
// Back and Forward buttons walk the folders. After Size and Move the arrow keys size and move the window. It starts the whole built Linux app without a display and opens no window.
// Run it on Linux:
//   dotnet LinuxWindowMenu.dll <folder with KillerShot.dll>
internal static class Program
{
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        string home = Directory.CreateTempSubdirectory("kst-menu").FullName;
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

        Parts.RunStatic(app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", (System.Reflection.BindingFlags)60) != null),
            "UseFolder", Directory.CreateDirectory(Path.Combine(home, "settings")).FullName);
        Parts.RunStatic(T("KillerShot.Services.CaptureLibrary"), "UseFolder", Path.Combine(home, "library"));
        foreach (var action in Enum.GetValues(T("KillerShot.Capture.ShortcutAction")))
            Parts.RunStatic(T("KillerShot.Services.CaptureSettings"), "SetShortcutText", action, "");   // nothing to grab
        Parts.SetStatic(T("KillerShot.App"), "Args", new[] { "--theme", "Dark" });
        var configure = typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0);
        var builder = ((AppBuilder)Parts.Need(configure.MakeGenericMethod(T("KillerShot.App")).Invoke(null, null))).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)Parts.GetStatic(app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", (System.Reflection.BindingFlags)60) != null), "Fonts"))
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        builder.SetupWithLifetime(new ClassicDesktopStyleApplicationLifetime());
        var window = (Window)Parts.Get(Parts.Need(Application.Current), "EditorWindow");
        Run(40);
        string Loc(string key) => (string)Parts.Need(Parts.RunStatic(T("KillerShot.Services.LocaleManager"), "Loc", key));

        // An empty part of the title bar, past the name and the search.
        var bar = window.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "TitleBarGrid");
        var at = bar.TranslatePoint(new Point(bar.Bounds.Width * 0.6, bar.Bounds.Height / 2), window) ?? throw new InvalidOperationException("the title bar has no place");
        window.MouseDown(at, MouseButton.Right);
        window.MouseUp(at, MouseButton.Right);
        Run(10);
        Say($"a right-click on the title bar opens the window menu ({string.Join(", ", Names())})", Open().Length == 1 && Names().Contains(Loc("Str_Sys_Maximize")) && Names().Contains(Loc("Str_Sys_Close")));
        Press(Loc("Str_Sys_Maximize"));
        Say("Maximize fills the screen", window.WindowState == WindowState.Maximized);
        Say("and the menu is gone", Open().Length == 0);

        window.KeyPress(Key.Space, RawInputModifiers.Alt, PhysicalKey.Space, " ");
        window.KeyRelease(Key.Space, RawInputModifiers.Alt, PhysicalKey.Space, " ");
        Run(10);
        Say($"Alt+Space opens it too ({string.Join(", ", Names())})", Open().Length == 1 && Names().Contains(Loc("Str_Sys_Restore")));
        Say("with the keyboard on its first tile that applies", Open().SelectMany(m => m.GetVisualDescendants()).OfType<Button>().FirstOrDefault(b => b.IsEnabled)?.IsFocused == true);
        Press(Loc("Str_Sys_Restore"));
        Say("Restore gives the window its size back", window.WindowState == WindowState.Normal);

        // Size and Move with the arrow keys, as on Windows. Enter keeps it and Esc puts the window back.
        var (size, place) = (window.ClientSize, window.Position);
        Choose("Str_Sys_Size");
        Tap(Key.Right, PhysicalKey.ArrowRight);
        Tap(Key.Down, PhysicalKey.ArrowDown);
        Tap(Key.Down, PhysicalKey.ArrowDown, RawInputModifiers.Control);
        Say($"after Size the arrow keys size the window, by one pixel with Ctrl ({size} to {window.ClientSize})", window.ClientSize == new Size(size.Width + 10, size.Height + 11));
        Tap(Key.Escape, PhysicalKey.Escape);
        Say($"and Esc puts its size back ({window.ClientSize})", window.ClientSize == size);
        Choose("Str_Sys_Move");
        Tap(Key.Right, PhysicalKey.ArrowRight);
        Tap(Key.Enter, PhysicalKey.Enter);
        Tap(Key.Right, PhysicalKey.ArrowRight);
        Say($"after Move they move it until Enter ({place} to {window.Position})", window.Position == place.WithX(place.X + 10));

        // The mouse's side buttons in Files.
        string first = Directory.CreateDirectory(Path.Combine(home, "first")).FullName, second = Directory.CreateDirectory(Path.Combine(first, "second")).FullName;
        object library = Parts.Get(window, "Library");
        Wait((Task)Parts.Need(Parts.Run(Parts.Get(library, "FileBrowser"), "NewTab", first)));
        object files = Parts.Get(library, "Files");
        Wait((Task)Parts.Need(Parts.Run(files, "NavigateTo", second)));
        string Here() => (string)Parts.Get(Parts.Get(files, "Navigation"), "CurrentFolder");
        Say($"Files is in the second folder ({Path.GetFileName(Here())})", Here() == second);
        var middle = new Point(window.Bounds.Width * 0.6, window.Bounds.Height / 2);
        Side(MouseButton.XButton1);
        Say($"the mouse's Back button goes back ({Path.GetFileName(Here())})", Here() == first);
        Side(MouseButton.XButton2);
        Say($"and its Forward button goes forward ({Path.GetFileName(Here())})", Here() == second);

        Directory.Delete(home, true);
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed == 0 ? 0 : 1;

        ContextMenu[] Open() => ((IEnumerable<ContextMenu>)Parts.GetStatic(T("KillerFamily.Compat.ContextMenu"), "OpenNow")).ToArray();
        IEnumerable<(Button Tile, string Name)> Tiles() => Open().SelectMany(m => m.GetVisualDescendants()).OfType<Button>()
            .Select(b => (b, b.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").FirstOrDefault(t => t.Length > 1) ?? ""));
        string[] Names() => Tiles().Select(t => t.Name).ToArray();
        void Press(string name)
        {
            if (Tiles().FirstOrDefault(t => t.Name == name).Tile is { } tile) tile.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Run(30);
        }
        void Tap(Key key, PhysicalKey physical, RawInputModifiers held = RawInputModifiers.None)
        {
            window.KeyPress(key, held, physical, null);
            window.KeyRelease(key, held, physical, null);
            Run(10);
        }
        void Choose(string tile)
        {
            Tap(Key.Space, PhysicalKey.Space, RawInputModifiers.Alt);
            Press(Loc(tile));
        }
        void Side(MouseButton button)
        {
            window.MouseMove(middle);
            window.MouseDown(middle, button);
            window.MouseUp(middle, button);
            Run(30);
        }
        static void Wait(Task task) { for (int i = 0; i < 300 && !task.IsCompleted; i++) Run(1); Run(10); }
        static void Run(int times) { for (int i = 0; i < times; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Thread.Sleep(10); } }
    }

    private static void Say(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) _failed++;
    }
}
