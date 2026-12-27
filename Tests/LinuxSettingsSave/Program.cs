using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.LogicalTree;
using Avalonia.Threading;

// On Linux, every box and list in Capture Settings and Video Settings still has what was picked after the window was closed
// and opened again. It starts the whole built Linux app without a display, on settings of its own, and opens no window.
// Run it on Linux, a second time with "wayland" for the windows a Wayland desktop gets:
//   dotnet LinuxSettingsSave.dll <folder with KillerShot.dll> [wayland]
internal static class Program
{
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        string home = Directory.CreateTempSubdirectory("kst-save").FullName;
        // Before the app reads them: this run's own folders, and no desktop to ask for anything.
        foreach (string name in new[] { "HOME", "XDG_CONFIG_HOME", "XDG_DATA_HOME", "XDG_CACHE_HOME", "XDG_RUNTIME_DIR" })
            Environment.SetEnvironmentVariable(name, Directory.CreateDirectory(Path.Combine(home, name)).FullName);
        Environment.SetEnvironmentVariable("WAYLAND_DISPLAY", null);
        bool wayland = args is [_, "wayland"];
        Environment.SetEnvironmentVariable("XDG_SESSION_TYPE", wayland ? "wayland" : "x11");
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", "unix:path=/nonexistent");
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
        var app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        Type T(string name) => Parts.Need(app.GetType("KillerShot." + name), name);
        UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);

        Parts.RunStatic(app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", (System.Reflection.BindingFlags)60) != null),
            "UseFolder", Directory.CreateDirectory(Path.Combine(home, "settings")).FullName);
        Parts.RunStatic(T("Services.CaptureLibrary"), "UseFolder", Path.Combine(home, "library"));
        foreach (var action in Enum.GetValues(T("Capture.ShortcutAction")))
            Parts.RunStatic(T("Services.CaptureSettings"), "SetShortcutText", action, "");   // nothing to grab
        Parts.SetStatic(T("App"), "Args", new[] { "--theme", "Dark" });
        var configure = typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0);
        var builder = ((AppBuilder)Parts.Need(configure.MakeGenericMethod(T("App")).Invoke(null, null))).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)Parts.GetStatic(app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", (System.Reflection.BindingFlags)60) != null), "Fonts"))
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        builder.SetupWithLifetime(new ClassicDesktopStyleApplicationLifetime());
        var window = (Window)Parts.Get(Parts.Need(Application.Current), "EditorWindow");
        Parts.SetStatic(T("Controls.Anim"), "Enabled", false);   // so a closed window is gone at once

        foreach (var (show, card, boxes, lists) in new[] { ("ShowCaptureSettings", "CaptureCard", 16, 3), ("ShowVideoSettings", "VideoCard", 6, 9) })
        {
            var settings = Open(show, card);
            // Open with has no program here, so it opens its menu and turns itself off again. That is its own rule.
            var shown = settings.GetLogicalDescendants().OfType<Control>().Where(c => c.Name is { Length: > 0 }).ToList();
            var ticks = shown.OfType<CheckBox>().Where(b => b.Name != "OpenWithToggle").ToDictionary(b => Parts.Need(b.Name));
            var picks = shown.OfType<ComboBox>().Where(b => b.ItemCount > 1).ToDictionary(b => Parts.Need(b.Name));
            Say($"{card} has {ticks.Count} boxes and {picks.Count} lists to try", ticks.Count == (show == "ShowCaptureSettings" ? boxes - 1 : boxes) && picks.Count == lists);
            // Wayland's screenshot service leaves the pointer out and has no choice for it. A recording can have it.
            if (ticks.GetValueOrDefault("CursorToggle") is { } pointer) Say("the pointer's box is there only when a picture can have one", pointer.IsVisible == !wayland);
            if (ticks.GetValueOrDefault("VideoCursorToggle") is { } recorded) Say("and always for a recording", recorded.IsVisible);

            var ticked = ticks.ToDictionary(p => p.Key, p => p.Value.IsChecked != true);
            foreach (var (name, box) in ticks) { box.IsChecked = ticked[name]; Run(2); }
            var picked = picks.ToDictionary(p => p.Key, p => p.Value.SelectedIndex == p.Value.ItemCount - 1 ? 0 : p.Value.ItemCount - 1);
            foreach (var (name, list) in picks) { list.SelectedIndex = picked[name]; Run(2); }
            settings.Close();
            Run(10);

            settings = Open(show, card);
            var again = settings.GetLogicalDescendants().OfType<Control>().Where(c => c.Name is { Length: > 0 }).ToLookup(c => Parts.Need(c.Name));
            foreach (var (name, on) in ticked)
                Say($"{name} stays {(on ? "on" : "off")}", ((CheckBox)again[name].First()).IsChecked == on);
            foreach (var (name, index) in picked)
                Say($"{name} keeps choice {index + 1}", ((ComboBox)again[name].First()).SelectedIndex == index);
            settings.Close();
            Run(10);
        }

        Directory.Delete(home, true);
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed == 0 ? 0 : 1;

        Window Open(string show, string card)
        {
            Parts.Run(window, show);
            Run(10);
            return (Window)Parts.Get(Parts.Get(window, card), "Window");
        }
        static void Run(int times) { for (int i = 0; i < times; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Thread.Sleep(10); } }
    }

    private static void Say(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) _failed++;
    }
}
