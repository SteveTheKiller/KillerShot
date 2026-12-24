using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Threading;

// How the main window comes back on Linux when the tray, the dock's list or a second launch opens it. It starts the whole
// built Linux app without a display, on settings of its own, and opens no window. Run it on Linux, once each way:
//   dotnet LinuxWindowBack.dll <folder with KillerShot.dll> <x11 or wayland>
internal static class Program
{
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        bool wayland = args[1] == "wayland";
        string home = Directory.CreateTempSubdirectory("kst-back").FullName;
        // Before the app reads them: this run's own folders, and no desktop to ask for anything.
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
        Until(() => window.IsVisible);
        Say($"the app takes this for {args[1]}", (bool)Parts.GetStatic(T("Capture.DesktopSession"), "IsWayland") == wayland);
        int opened = 0;
        window.Opened += (_, _) => opened++;
        // Under X11 a change made to a window that is still minimized writes its old state over what the desktop has just set.
        bool touched = false;
        window.PropertyChanged += (_, e) => touched |= e.Property == Window.TopmostProperty && window.WindowState == WindowState.Minimized;

        // A window without a display keeps its state. An X11 desktop takes it away as the window hides, and one shown again under
        // Wayland starts out Normal.
        window.PropertyChanged += (_, e) => { if (!wayland && e.Property == Visual.IsVisibleProperty && !window.IsVisible) window.WindowState = WindowState.Normal; };
        window.Opened += (_, _) => { if (wayland) window.WindowState = WindowState.Normal; };

        foreach (var before in new[] { WindowState.Maximized, WindowState.Normal })
        {
            window.WindowState = before;
            Pump();
            window.WindowState = WindowState.Minimized;
            Pump();
            Open();
            Until(() => window.WindowState != WindowState.Minimized, 2);
            Say($"minimized while {before}, it comes back {before} (it is {window.WindowState})", window.IsVisible && window.WindowState == before);
            Say("and it isn't put on top while it is still minimized", !touched);
        }

        foreach (string away in new[] { "a capture", "the tray" })
            foreach (var before in new[] { WindowState.Maximized, WindowState.Normal })
            {
                window.WindowState = WindowState.Normal;
                (window.Width, window.Height) = (1000, 1200);   // nearly as tall as the screen
                Pump();
                string place = FormattableString.Invariant($"{window.Position.X},{window.Position.Y},1000,1200,{(before == WindowState.Maximized ? 1 : 0)}");
                window.WindowState = before;
                if (before == WindowState.Maximized) (window.Width, window.Height) = (1920, 1280);   // as the desktop does
                Pump();
                if (away == "a capture")
                {
                    var hidden = (Task<Action?>)Parts.Need(Parts.Run(running, "HideEditorForCapture"));
                    Until(() => hidden.IsCompleted);
                    Say($"{away} hides it", !window.IsVisible);
                    hidden.Result!();
                    Pump();
                }
                else { window.Hide(); Pump(); Open(); }
                Say($"hidden for {away} while {before}, it comes back {before} (it is {window.WindowState})", window.IsVisible && window.WindowState == before);
                Parts.Run(window, "SavePlacement");
                var saved = ((Func<string, string?>)Parts.GetStatic(T("Services.ThemeManager"), "GetSetting"))("WindowPlacement");
                Say($"and it still saves {place} as its place (it saves {saved})", Equals(saved, place));
                if (before == WindowState.Normal) continue;
                // Asked for another size as it appears, an X11 window would be drawn smaller than the desktop makes it.
                if (!wayland) Say($"it asks for no other size meanwhile (it is {window.Width} wide)", window.Width == 1920);
                window.WindowState = WindowState.Normal;
                Pump();
                Say($"no longer maximized, it has that size ({window.Width} by {window.Height})", (window.Width, window.Height) == (1000, 1200));
            }

        // Wayland has no request for an app to raise its own window and never says that one was minimized. One shown afresh comes up.
        window.WindowState = WindowState.Maximized;
        foreach (bool inFront in new[] { true, false })
        {
            window.Hide();
            window.ShowActivated = inFront;
            window.Show();
            Pump();
            opened = 0;
            Say($"the window {(inFront ? "is" : "isn't")} in front", window.IsActive == inFront);
            Open();
            int again = wayland && !inFront ? 1 : 0;
            Say($"opened then, it is shown afresh {again} times ({opened}) and stays maximized", opened == again && window.IsVisible && window.WindowState == WindowState.Maximized);
        }

        Directory.Delete(home, true);
        Console.WriteLine(_failed == 0 ? $"PASS {args[1]}" : $"{_failed} FAILED {args[1]}");
        return _failed;

        void Open() { Parts.Run(running, "ShowEditor"); Pump(); }
        // The app's own loop, a piece at a time. RunJobs alone runs no timers.
        void Until(Func<bool> seen, int seconds = 10) { for (int i = 0; i < seconds * 20 && !seen(); i++) Dispatcher.UIThread.MainLoop(new CancellationTokenSource(50).Token); }
        void Pump() { for (int i = 0; i < 5; i++) Dispatcher.UIThread.RunJobs(); }
    }

    private static void Say(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) _failed++;
    }
}
