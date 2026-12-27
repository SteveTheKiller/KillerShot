using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;

// On Linux, KillerShot sets up at its start and clears away at its end what the Windows app does in App.xaml.cs: the menu shortcuts
// setting, the sign-in entry, the icons in menus, the text boxes' card, the yellow ink of Light, the tray icon, the scenes'
// last change and the decrypted copies. It starts the whole built Linux app without a display, on settings of its own, and opens no window.
// Run it on Linux:
//   dotnet LinuxStartup.dll <folder with KillerShot.dll>
internal static class Program
{
    private static int _failed;

    private static int Main(string[] args)
    {
        if (OperatingSystem.IsWindows()) return 2;
        string folder = Path.GetFullPath(args[0]);
        string home = Directory.CreateTempSubdirectory("kst-start").FullName;
        // Before the app reads them: this run's own folders, and no desktop to ask for anything.
        foreach (string name in new[] { "HOME", "XDG_CONFIG_HOME", "XDG_DATA_HOME", "XDG_CACHE_HOME", "XDG_RUNTIME_DIR", "TMPDIR" })
            Environment.SetEnvironmentVariable(name, Directory.CreateDirectory(Path.Combine(home, name)).FullName);
        Environment.SetEnvironmentVariable("WAYLAND_DISPLAY", null);
        Environment.SetEnvironmentVariable("XDG_SESSION_TYPE", "x11");
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", "unix:path=/nonexistent");
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
        var app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        Type T(string name) => Parts.Need(app.GetType(name), name);
        UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);

        var saved = app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", (System.Reflection.BindingFlags)60) != null);
        string settings = Directory.CreateDirectory(Path.Combine(home, "settings")).FullName;
        Parts.RunStatic(saved, "UseFolder", settings);
        Parts.RunStatic(T("KillerShot.Services.CaptureLibrary"), "UseFolder", Path.Combine(home, "library"));
        foreach (var action in Enum.GetValues(T("KillerShot.Capture.ShortcutAction")))
            Parts.RunStatic(T("KillerShot.Services.CaptureSettings"), "SetShortcutText", action, "");   // nothing to grab
        // What an earlier run left: no shortcuts in menus, and a sign-in entry from before the program was moved.
        Parts.RunStatic(saved, "Set", "ShowShortcutsInMenus", "0");
        string entry = Path.Combine(home, "XDG_CONFIG_HOME", "autostart", "killershot.desktop");
        Directory.CreateDirectory(Parts.Need(Path.GetDirectoryName(entry)));
        File.WriteAllText(entry, "[Desktop Entry]\nType=Application\nName=KillerShot\nExec=\"/gone/KillerShot\" --tray\nIcon=killershot\nTerminal=false\n");

        // Pictures from the album that an earlier version left where everybody on the computer can read them.
        const UnixFileMode everybody = (UnixFileMode)0b111_101_101, owner = (UnixFileMode)0b111_000_000;
        string shared = Path.Combine(home, "TMPDIR", "KillerShot-Drag"), copies = Path.Combine(home, "XDG_DATA_HOME", "KillerShot");
        string aged = Left(shared, 48), recent = Left(shared, 1), crashed = Left(Path.Combine(copies, "Drag"), 48);
        Directory.CreateDirectory(Path.Combine(copies, "Playback"));
        foreach (string each in new[] { shared, Path.Combine(copies, "Drag"), Path.Combine(copies, "Playback") }) File.SetUnixFileMode(each, everybody);

        Parts.SetStatic(T("KillerShot.App"), "Args", new[] { "--theme", "Light", "--accent", "Yellow" });
        var configure = typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0);
        var builder = ((AppBuilder)Parts.Need(configure.MakeGenericMethod(T("KillerShot.App")).Invoke(null, null))).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)Parts.GetStatic(app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", (System.Reflection.BindingFlags)60) != null), "Fonts"))
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        var life = new ClassicDesktopStyleApplicationLifetime();
        builder.SetupWithLifetime(life);
        var running = Parts.Need(Application.Current);
        var window = (Window)Parts.Get(running, "EditorWindow");
        Run(20);

        // Decrypted copies are for this account only, and old ones go.
        Say("a picture dragged out two days ago is gone from the temp folder", !Directory.Exists(aged));
        Say("one from an hour ago is still there, for this account only", File.Exists(recent + "/KillerShot 2026-01-02 030405.png") && File.GetUnixFileMode(shared) == owner);
        Say("a copy left by a crash is gone", !Directory.Exists(crashed));
        Say("only this account can open the folder of the decrypted recordings", File.GetUnixFileMode(Path.Combine(copies, "Playback")) == owner);
        object picture = Parts.Need(Activator.CreateInstance(T("System.Windows.Media.Imaging.WriteableBitmap"), 4, 4, 96.0, 96.0,
            Parts.GetStatic(T("System.Windows.Media.PixelFormats"), "Bgra32"), null));
        string sent = (string)Parts.Need(Parts.RunStatic(T("KillerShot.Services.ImageDrag"), "ExportFile", picture));
        Say($"a picture sent to another program is in KillerShot's own folder ({Path.GetRelativePath(home, sent)})", sent.StartsWith(copies + "/Drag/") && File.Exists(sent));
        Say("which only this account can open", File.GetUnixFileMode(Path.Combine(copies, "Drag")) == owner);
        foreach (string old in Directory.GetFiles(Parts.Need(Path.GetDirectoryName(sent)))) File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-2));
        Directory.SetLastWriteTimeUtc(Parts.Need(Path.GetDirectoryName(sent)), DateTime.UtcNow.AddDays(-2));
        Parts.RunStatic(T("KillerShot.Services.ImageDrag"), "ReclaimAbandoned");
        Say("and it stays while KillerShot runs, however long that is", File.Exists(sent));

        // The menu shortcuts setting is read, and a new choice is saved.
        object hints = Parts.GetStatic(T("KillerFamily.Layout.ShortcutHints"), "Current");
        Say("menus start without shortcuts, as saved", !(bool)Parts.Get(hints, "Enabled"));
        Parts.Set(hints, "Enabled", true);
        Say("showing them again is saved", (string?)Parts.RunStatic(saved, "Get", "ShowShortcutsInMenus") == "1");

        // The sign-in entry starts this copy, and one that was switched off or never made is left alone.
        string exec = File.ReadLines(entry).Single(line => line.StartsWith("Exec="));
        Say($"signing in starts this copy ({exec})", exec == $"Exec=\"{Environment.ProcessPath}\" --tray");
        var registration = T("KillerFamily.Deployment.StartupRegistration");
        string off = File.ReadAllText(entry).Replace(Parts.Need(Environment.ProcessPath), "/gone/KillerShot") + "Hidden=true\n";
        File.WriteAllText(entry, off);
        Parts.RunStatic(registration, "Refresh", "KillerShot", "--tray");
        Say("an entry the desktop switched off is left alone", File.ReadAllText(entry) == off);
        File.Delete(entry);
        Parts.RunStatic(registration, "Refresh", "KillerShot", "--tray");
        Say("no entry is made for someone who has none", !File.Exists(entry));

        // Yellow is ink in Light: it fills things and no words are written in it.
        var ink = (Avalonia.Media.ISolidColorBrush)Parts.Need(running.FindResource("AccentFillBrush"));
        var words = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text is { Length: > 0 }).ToList();
        int yellow = words.Count(t => t.Foreground is Avalonia.Media.ISolidColorBrush b && b.Color == ink.Color);
        Say($"no words in Light are written in the yellow ink ({yellow} of {words.Count}, ink {ink.Color})", words.Count > 0 && yellow == 0 && ink.Color == Avalonia.Media.Color.Parse("#FFE81A"));

        // A plain menu's row gets the icon of its command.
        string Loc(string key) => (string)Parts.Need(Parts.RunStatic(T("KillerShot.Services.LocaleManager"), "Loc", key));
        var menu = (ContextMenu)Parts.Need(Activator.CreateInstance(T("KillerFamily.Compat.ContextMenu")));
        var row = (MenuItem)Parts.Need(Activator.CreateInstance(T("KillerFamily.Compat.MenuItem")));
        row.Header = Loc("Str_Img_Resize");
        menu.Items.Add(row);
        menu.Open(window);
        Run(5);
        Say("a menu row for Resize has its icon", row.Icon != null);
        menu.Close();
        Run(5);

        // The first right-click in a text box opens the card, in the library's search and in a box of a dialog.
        Parts.Run(window, "ToggleSearchBar");
        Run(40);
        Card(window, Parts.Need(window.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(b => b.Name == "SearchBox")), "the library's search");
        Parts.Run(window, "ShowCaptureSettings");
        Run(10);
        var dialog = (Window)Parts.Get(Parts.Get(window, "CaptureCard"), "Window");
        dialog.GetVisualDescendants().OfType<RadioButton>().Single(b => b.Tag is "CsPageOutput").IsChecked = true;
        Run(40);
        Card(dialog, Parts.Need(dialog.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(b => b.Name == "FileNamePatternBox")), "the file name in Capture Settings");
        dialog.Close();
        Run(5);

        // The tray icon says that a recording runs, and a click on it stops that instead of opening the window.
        object tray = Parts.Get(running, "Tray");
        var icon = Parts.Need(TrayIcon.GetIcons(running))[0];
        int opened = 0, stopped = 0;
        Parts.Set(tray, "OpenEditorRequested", () => { opened++; });
        Parts.Set(tray, "RecordRequested", () => { stopped++; });
        void Click() => ((EventHandler)Parts.Get(icon, "Clicked")).Invoke(icon, EventArgs.Empty);
        object last = Enum.Parse(T("KillerShot.Capture.ShortcutAction"), "LastMode");
        Parts.RunStatic(T("KillerShot.Services.CaptureSettings"), "SetShortcutText", last, "Ctrl+Shift+F9");
        Parts.Run(tray, "Relocalize");
        Click();
        Say($"the tray icon names the capture key and a click opens the window ({icon.ToolTipText})", icon.ToolTipText == "KillerShot (Ctrl+Shift+F9)" && (opened, stopped) == (1, 0));
        Parts.Run(tray, "SetRecording", true);
        Parts.Run(tray, "Relocalize");   // the recording's own change of state asks for this
        Click();
        Say($"while recording it says so and a click stops that ({icon.ToolTipText})", icon.ToolTipText == "KillerShot: " + Loc("Str_Tray_Recording") && (opened, stopped) == (1, 1));
        Parts.Run(tray, "SetRecording", false);
        Parts.RunStatic(T("KillerShot.Services.CaptureSettings"), "SetShortcutText", last, "");
        Parts.Run(tray, "Relocalize");
        Click();
        Say($"and goes back afterwards ({icon.ToolTipText})", icon.ToolTipText == "KillerShot" && (opened, stopped) == (2, 1));

        // A scene's source that the system keeps from KillerShot, such as a camera, says so on the Scenes page.
        object studio = Parts.Get(running, "Studio"), scenes = Parts.Get(studio, "Set");
        object source = Parts.Need(Parts.Run(scenes, "AddPicture", Path.Combine(home, "gone.png"), true));
        Parts.Run(window, "BuildScenes");
        Parts.Run(studio, "Watch", scenes, true);
        object feed = Parts.Need(Parts.Run(studio, "FeedOf", source));
        for (int i = 0; i < 100 && Parts.Get(feed, "State").ToString() != "Failed"; i++) Thread.Sleep(20);
        Parts.Set(feed, "Problem", Enum.Parse(T("KillerShot.Scenes.FeedProblem"), "Blocked"));
        string? message = (string?)Parts.Run(Parts.Get(window, "_scenesPage"), "MessageOf", source);
        Say($"a source the system blocks says so ({message})", message == Loc("Str_Scene_BlockedLinux"));
        Parts.Run(studio, "Watch", scenes, false);

        // Quitting saves a scene that was just changed, and takes the decrypted copies along.
        string playback = Directory.CreateDirectory((string)Parts.GetStatic(T("KillerShot.Services.VideoCaptures"), "PlaybackFolder")).FullName;
        File.WriteAllText(Path.Combine(playback, "clip.mp4"), "a decrypted recording");
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(playback, "PDF 1")).FullName, "page.png"), "a decrypted picture");
        Parts.Run(Parts.Get(running, "Studio"), "Edited");
        life.Shutdown();
        Say("quitting saves the scene that was just changed", File.Exists(Path.Combine(settings, "scenes.json")));
        Say("quitting deletes the decrypted copies", !Directory.EnumerateFileSystemEntries(playback).Any());
        Say("and the picture sent to another program", !Directory.Exists(Path.GetDirectoryName(sent)));

        Directory.Delete(home, true);
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed == 0 ? 0 : 1;

        // A folder of one earlier run with one picture in it.
        static string Left(string root, int hours)
        {
            string run = Directory.CreateDirectory(Path.Combine(root, Guid.NewGuid().ToString("N"))).FullName, file = Path.Combine(run, "KillerShot 2026-01-02 030405.png");
            File.WriteAllText(file, "a decrypted picture");
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddHours(-hours));
            Directory.SetLastWriteTimeUtc(run, DateTime.UtcNow.AddHours(-hours));
            return run;
        }
        void Card(Window on, TextBox box, string which)
        {
            box.Text = "some words";
            box.BringIntoView();
            Run(3);
            var at = box.TranslatePoint(new Point(box.Bounds.Width / 2, box.Bounds.Height / 2), on) ?? throw new InvalidOperationException("the box has no place");
            if (on.InputHitTest(at) is not Visual under || under != box && !box.IsVisualAncestorOf(under)) throw new InvalidOperationException($"something else is over {which}");
            on.MouseMove(at);
            on.MouseDown(at, MouseButton.Right);
            on.MouseUp(at, MouseButton.Right);
            Run(5);
            var open = ((IEnumerable<ContextMenu>)Parts.GetStatic(T("KillerFamily.Compat.ContextMenu"), "OpenNow")).ToArray();
            var tiles = open.SelectMany(m => m.GetLogicalDescendants()).OfType<Button>().ToArray();
            Say($"a right-click in {which} opens the card ({open.Length} menu, {tiles.Length} tiles)", open.Length == 1 && tiles.Length > 0);
            // The search hides its own edge with see-through colors, which its card must not take over.
            var icons = tiles.SelectMany(t => t.GetVisualDescendants()).OfType<TextBlock>().Where(t => t.Text is { Length: 1 }).Select(t => (t.Foreground as Avalonia.Media.ISolidColorBrush)?.Color).ToArray();
            Say($"and its icons have the accent color ({string.Join(' ', icons.Distinct())})", icons.Length == tiles.Length && icons.All(c => c == ((Avalonia.Media.ISolidColorBrush?)running.FindResource("PrimaryBrush"))?.Color));
            foreach (var each in open) each.Close();
            Run(3);
        }
        static void Run(int times) { for (int i = 0; i < times; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Thread.Sleep(10); } }
    }

    private static void Say(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) _failed++;
    }
}
