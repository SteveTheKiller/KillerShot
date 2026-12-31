using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;

// An album with a password, in the whole built Linux app without a display. The first run gives the album its password, the
// second one starts with it locked: the password can be typed right away, without a click. A tooltip that is open closes when a
// card opens over the window. It runs on settings of its own and opens no window. Run it on Linux:
//   dotnet LinuxLockedAlbum.dll <folder with KillerShot.dll>
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private const string Password = "a test password";
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        if (args.Length == 1)
        {
            string both = Directory.CreateTempSubdirectory("kst-locked").FullName;
            foreach (string run in new[] { "first", "second" })
            {
                var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
                foreach (string part in new[] { typeof(Program).Assembly.Location, folder, both, run }) start.ArgumentList.Add(part);
                using var one = Process.Start(start)!;
                one.WaitForExit();
                _failed += one.ExitCode;
            }
            Directory.Delete(both, true);
            Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
            return _failed;
        }
        bool first = args[2] == "first";
        string home = args[1];
        // Before the app reads them: this run's own folders, and no desktop to ask for anything, a keyring included.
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

        var settings = app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", All) != null);
        Parts.RunStatic(settings, "UseFolder", Directory.CreateDirectory(Path.Combine(home, "settings")).FullName);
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
        if (!window.IsVisible) window.Show();   // on the headless platform, which has no screen
        window.Activate();
        Wait(2000);

        if (first)
        {
            var rail = (Control)Parts.Get(window, "ThemeButton");
            foreach (string card in new[] { "ToggleShortcutsOverlay", "ShowAboutOverlay" })
            {
                ToolTip.SetIsOpen(rail, true);
                Wait(100);
                bool there = ToolTip.GetIsOpen(rail);
                Parts.Run(window, card);
                Wait(100);
                Say($"an open tooltip closes with {card}", there && !ToolTip.GetIsOpen(rail));
                ToolTip.SetIsOpen(rail, false);
                window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                Wait(600);
            }
            Parts.Run(window, "ApplyLibraryPassword", Password);
            Wait(2500);
            Say("the album has a password", (bool)Parts.GetStatic(library, "IsEncrypted"));
        }
        else
        {
            var page = (Control)Parts.Get(window, "Library");
            var field = (TextBox)Parts.Get(page, "UnlockBox");
            Say("the album is locked after a start", field.IsEffectivelyVisible);
            Say($"and its password field has the keyboard ({window.FocusManager?.GetFocusedElement()?.GetType().Name})", field.IsFocused);
            window.KeyTextInput(Password);
            Wait(100);
            Say("what is typed lands in it", field.Text == Password);
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Wait(3000);
            Say($"Enter opens the album ({((TextBlock)Parts.Get(page, "UnlockError")).IsVisible}, {field.Text?.Length ?? 0} letters left)", !field.IsEffectivelyVisible);
        }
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
