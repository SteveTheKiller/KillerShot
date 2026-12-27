using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

// Keep captures in the album manager asks before a new limit deletes captures. It says how many go, Enter answers Cancel,
// and a limit that deletes nothing asks nothing. It starts the whole built Linux app without a display, on settings of
// its own, and opens no window. Run it on Linux:
//   dotnet LinuxKeepCaptures.dll <folder with KillerShot.dll> [folder for pictures]
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        string? pictures = args.Length > 1 ? Directory.CreateDirectory(args[1]).FullName : null;
        string home = Directory.CreateTempSubdirectory("kst-keep").FullName;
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

        Parts.RunStatic(app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", All) != null),
            "UseFolder", Directory.CreateDirectory(Path.Combine(home, "settings")).FullName);
        var library = T("Services.CaptureLibrary");
        Parts.RunStatic(library, "UseFolder", Path.Combine(home, "library"));
        foreach (var action in Enum.GetValues(T("Capture.ShortcutAction")))
            Parts.RunStatic(T("Services.CaptureSettings"), "SetShortcutText", action, "");   // nothing to grab
        Parts.SetStatic(T("App"), "Args", new[] { "--theme", "Dark" });
        var builder = ((AppBuilder)typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0)
            .MakeGenericMethod(T("App")).Invoke(null, null)!).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)Parts.GetStatic(app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", All) != null), "Fonts"))
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        builder.SetupWithLifetime(new ClassicDesktopStyleApplicationLifetime());
        var window = (Window)Parts.Get(Parts.Need(Application.Current), "EditorWindow");
        Wait(600);

        // Two captures from 40 days ago and one from now.
        string file = Path.Combine(home, "one.png");
        using (var drawn = new RenderTargetBitmap(new PixelSize(40, 30))) drawn.Save(file, new PngBitmapEncoderOptions());
        foreach (int days in new[] { 41, 40, 0 })
            Parts.RunStatic(library, "AddNow", new Bitmap(file), DateTime.Now.AddDays(-days), "region", "Keep test", null);
        int Count() => (int)Parts.GetStatic(library, "Count");
        string Keep() => (string)Parts.GetStatic(library, "Keep");
        Say($"there are three captures and no limit ({Count()}, {Keep()})", Count() == 3 && Keep() == "all");

        Parts.Run(window, "TestUseModelessAlbums");
        Parts.Run(window, "TestShowAlbums");
        Wait(500);
        var choices = (ComboBox)Parts.Get(window, "LibraryKeepCombo");
        var save = (Button)Parts.Get(window, "LibraryKeepSaveBtn");
        string asked = "";
        void Save(string keep, Action<Window> answer)
        {
            asked = "nothing asked";
            choices.SelectedIndex = Array.FindIndex(choices.Items.ToArray(), item => Equals(((Control)item!).Tag, keep));
            Wait(100);
            var albums = (Window)Parts.Get(window, "TestAlbumsDialog");
            using (DispatcherTimer.Run(() =>
            {
                var prompt = albums.OwnedWindows.Concat(window.OwnedWindows).FirstOrDefault(w => w.GetType().Name == "ConfirmDialog");
                if (prompt == null) return true;
                asked = $"{((TextBlock)Parts.Get(prompt, "HeadingText")).Text} {((TextBlock)Parts.Get(prompt, "DetailText")).Text}";
                answer(prompt);
                return false;
            }, TimeSpan.FromMilliseconds(200)))
            {
                save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Wait(600);
            }
        }
        void Press(Window prompt, string button) => ((Button)Parts.Get(prompt, button)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        Save("days:30", prompt =>
        {
            Wait(400);
            if (pictures != null) prompt.CaptureRenderedFrame()?.Save(Path.Combine(pictures, "keep-captures.png"), new PngBitmapEncoderOptions());
            prompt.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            if (prompt.IsVisible) prompt.Close();
        });
        window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
        Say($"a limit that deletes captures asks first and says how many ({asked})", asked == "Delete older captures? Captures that will be deleted: 2. They can't be brought back.");
        Say($"Enter keeps the captures and the old limit ({Count()}, {Keep()})", Count() == 3 && Keep() == "all");
        Say("and the choice can still be saved", save.IsEnabled);

        Save("days:30", prompt => Press(prompt, "OkButton"));
        Say($"Delete deletes them and sets the limit ({Count()}, {Keep()})", Count() == 1 && Keep() == "days:30" && !save.IsEnabled);

        Save("count:100", prompt => Press(prompt, "CancelButton"));
        Say($"a limit that deletes nothing asks nothing ({asked}, {Keep()})", asked == "nothing asked" && Count() == 1 && Keep() == "count:100");
        Save("all", prompt => Press(prompt, "CancelButton"));
        Say($"and neither does no limit ({asked}, {Keep()})", asked == "nothing asked" && Count() == 1 && Keep() == "all");

        // A limit by number, which the list only offers from 100 up.
        Parts.RunStatic(library, "AddNow", new Bitmap(file), DateTime.Now.AddDays(-3), "region", "Older", null);
        int beyond = (int)Parts.RunStatic(library, "CountBeyond", "count:1")!;
        Parts.SetStatic(library, "Keep", "count:1");
        Wait(600);
        Say($"a limit by number deletes as many as it counted ({beyond}, {Count()} left)", beyond == 1 && Count() == 1);

        Console.WriteLine(_failed == 0 ? "PASS": $"{_failed} FAILED");
        Console.Out.Flush();
        Environment.Exit(_failed);
        return _failed;
    }

    /// <summary>The app's own loop for a while.</summary>
    private static void Wait(int milliseconds)
    {
        var frame = new DispatcherFrame();
        using var draw = DispatcherTimer.Run(() => { AvaloniaHeadlessPlatform.ForceRenderTimerTick(); return true; }, TimeSpan.FromMilliseconds(16));
        DispatcherTimer.RunOnce(() => frame.Continue = false, TimeSpan.FromMilliseconds(milliseconds));
        Dispatcher.UIThread.PushFrame(frame);
    }

    private static void Say(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) _failed++;
    }
}
