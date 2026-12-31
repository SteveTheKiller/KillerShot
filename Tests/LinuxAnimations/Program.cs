using System.Collections;
using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

// The Animations box in App Settings, in the whole built Linux app without a display. The app starts with the box saved as
// off, so everything must be at its end at once. Then the box goes on, and the same things move, whatever the desktop's own
// animation setting says. It runs on settings of its own and opens no window. Run it on Linux:
//   dotnet LinuxAnimations.dll <folder with KillerShot.dll> [folder for pictures]
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        string? pictures = args.Length > 1 ? Directory.CreateDirectory(args[1]).FullName : null;
        string home = Directory.CreateTempSubdirectory("kst-moves").FullName;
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

        var settings = app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", All) != null);
        Parts.RunStatic(settings, "UseFolder", Directory.CreateDirectory(Path.Combine(home, "settings")).FullName);
        Parts.RunStatic(settings, "Set", "Animations", "0");   // as an earlier run left it
        Parts.RunStatic(T("Services.CaptureLibrary"), "UseFolder", Path.Combine(home, "library"));
        foreach (var action in Enum.GetValues(T("Capture.ShortcutAction")))
            Parts.RunStatic(T("Services.CaptureSettings"), "SetShortcutText", action, "");   // nothing to grab
        Parts.SetStatic(T("App"), "Args", new[] { "--theme", "Dark" });
        var builder = ((AppBuilder)typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0)
            .MakeGenericMethod(T("App")).Invoke(null, null)!).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)Parts.GetStatic(app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", All) != null), "Fonts"))
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        builder.SetupWithLifetime(new ClassicDesktopStyleApplicationLifetime());
        object running = Parts.Need(Application.Current);
        var window = (Window)Parts.Get(running, "EditorWindow");
        (window.Width, window.Height) = (1280, 760);
        window.Activate();
        Wait(800);

        var anim = T("Controls.Anim");
        bool Moves() => (bool)Parts.GetStatic(anim, "Enabled");
        var toolbar = (Control)Parts.Get(window, "ToolbarGrid");
        var search = (Control)Parts.Get(window, "TitleSearch");
        var field = (Control)Parts.Get(window, "SearchFieldContent");
        var dock = Parts.Get(window, "NavigationDock");
        void Toolbar(bool hidden) => Parts.Run(window, "SetToolbarHidden", hidden, true);
        void Search(bool open) => Parts.Run(window, "SetTitleSearchExpanded", open, false, true);
        bool Folded() => (bool)Parts.Get(dock, "IsMinimized");
        // Where the switch's piece ends, as a share of its track: 1 on the camera, less on the album and on its way.
        double Side() => (((double Start, double End)?)Parts.Run(Parts.Get(window, "SideSwitch"), "Span"))?.End ?? -1;
        Window AppSettings()
        {
            Parts.Run(window, "ShowAppSettings");
            Wait(400);
            return (Window)Parts.Get(window, "TestAppSettingsWindow");
        }
        object library = Parts.Get(window, "Library");
        void Pending(int count) => Parts.Run(library, "ShowPending", count, true);
        var pending = (Control)Parts.Get(library, "PendingBar");

        // ---- off, as saved ----
        Say("the choice of the last run holds after a restart", !Moves());
        Toolbar(true);
        Say("off: the toolbar is away at once", !toolbar.IsVisible);
        Toolbar(false);
        Wait(100);
        Parts.Run(dock, "Minimize");
        Say("off: the sidebar is folded at once", Folded());
        Parts.Run(dock, "Restore");
        Wait(100);
        Search(true);
        Say($"off: the search field is open at once ({search.Width:0})", search.Width == 308 && field.IsVisible);
        Search(false);
        Say($"off: and folded at once ({search.Width:0})", search.Width == 28 && !field.IsVisible);
        Parts.Run(window, "ShowScenes");
        Say($"off: the switch is on the camera at once ({Side():0.##})", Side() == 1);
        Parts.Run(window, "LeaveScenes");
        Wait(300);
        Pending(2);
        Say("off: the waiting captures are there at once", pending.IsVisible && double.IsNaN(pending.Height));
        Pending(0);
        Say("off: and gone at once", !pending.IsVisible);

        var dialog = AppSettings();
        var box = dialog.GetType().GetField("AnimationsBox", All)?.GetValue(dialog) as CheckBox;
        Say("App Settings has the box, and it is clear", box is { IsChecked: false, IsEffectivelyVisible: true });
        dialog.Close();
        Say("off: App Settings closes at once", !dialog.IsVisible);
        Wait(200);

        // ---- on ----
        if (box != null)
        {
            dialog = AppSettings();
            if (pictures != null) dialog.CaptureRenderedFrame()?.Save(Path.Combine(pictures, "app-settings.png"), new PngBitmapEncoderOptions());
            box = (CheckBox)Parts.Get(dialog, "AnimationsBox");
            box.IsChecked = true;
            box.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Say("a click turns them on and saves it", Moves() && Equals(Parts.RunStatic(settings, "Get", "Animations"), "1"));
            dialog.Close();
            Say("on: App Settings fades out", dialog.IsVisible);
            Wait(500);
            Say("and is gone after it", !dialog.IsVisible && Parts.Try(window, "TestAppSettingsWindow") == null);
        }
        else Parts.SetStatic(anim, "Enabled", true);
        Parts.SetStatic(app.GetTypes().Single(t => t.Name == "DesktopMotion"), "Reduced", true);   // the desktop's own switch has no say

        Toolbar(true);
        Say("on: the toolbar is on its way", toolbar.IsVisible);
        Wait(700);
        Say("and gets there", !toolbar.IsVisible);
        Toolbar(false);
        Wait(700);
        Parts.Run(dock, "Minimize");
        Say("on: the sidebar is on its way", !Folded());
        Wait(600);
        Say("and gets there", Folded());
        Parts.Run(dock, "Restore");
        Wait(600);

        var width = Avalonia.Layout.Layoutable.WidthProperty;
        var height = Avalonia.Layout.Layoutable.HeightProperty;
        int steps = Steps(search, width, 28, 308, () => Search(true));
        Say($"on: the search field grows ({steps} steps, then {search.Width:0})", steps > 0 && search.Width == 308);
        bool still = false;
        steps = Steps(search, width, 28, 308, () => { Search(false); still = field.IsVisible; });
        Say($"on: and shrinks the same way ({steps} steps, then {search.Width:0})", still && steps > 0 && search.Width == 28 && !field.IsVisible);
        Search(true);
        Wait(500);
        Search(false);
        Wait(30);
        Search(true);
        Wait(500);
        Say($"opened again while it shrinks, it ends open ({search.Width:0})", search.Width == 308 && field.IsVisible);
        Search(false);
        Wait(500);

        Parts.Run(window, "ShowScenes");
        double way = Side();
        for (int i = 0; i < 50 && Side() < 1; i++) Wait(100);
        Say($"on: the switch slides to the camera ({way:0.##}, then {Side():0.##})", way < 1 && Side() == 1);
        Parts.Run(window, "LeaveScenes");
        Wait(600);

        steps = Steps(pending, height, 0, 36, () => Pending(2));
        double full = pending.Bounds.Height;
        Say($"on: the waiting captures slide in ({steps} steps to {full:0.#})", steps > 0 && full > 20 && double.IsNaN(pending.Height));
        Pending(3);
        Say("another one waiting changes the words only", double.IsNaN(pending.Height) && pending.IsVisible);
        steps = Steps(pending, height, 0, full, () => { Pending(0); still = pending.IsVisible; });
        Say($"on: and slide out ({steps} steps)", still && steps > 0 && !pending.IsVisible);

        // The card is lent to its window, and stays in it until the window is gone.
        Parts.Run(window, "OpenSettingsWindow", Parts.Get(window, "CaptureCard"));
        Wait(500);
        var capture = (Window)Parts.Get(window, "TestCaptureSettingsWindow");
        var card = (Control)Parts.Get(window, "CaptureSettingsCard");
        Parts.Run(window, "CloseSettingsWindow", Parts.Get(window, "CaptureCard"));
        still = capture.IsVisible && TopLevel.GetTopLevel(card) == capture;
        Wait(600);
        Say("on: Capture Settings fades out with its card in it, and the card comes home",
            still && !capture.IsVisible && ReferenceEquals(card.Parent, Parts.Get(window, "CaptureSettingsHome")));
        Parts.Run(window, "OpenSettingsWindow", Parts.Get(window, "CaptureCard"));
        Wait(400);
        Say("and it opens again", Parts.Try(window, "TestCaptureSettingsWindow") is Window { IsVisible: true });
        Parts.Run(window, "CloseSettingsWindow", Parts.Get(window, "CaptureCard"));
        Parts.Run(window, "OpenSettingsWindow", Parts.Get(window, "CaptureCard"));
        Wait(800);
        Say("asked for again while it fades out, it comes back", Parts.Try(window, "TestCaptureSettingsWindow") is Window { IsVisible: true, Opacity: 1 });
        Parts.Run(window, "CloseSettingsWindow", Parts.Get(window, "CaptureCard"));
        Wait(600);
        AppSettings().Close();
        Parts.Run(window, "ShowAppSettings");
        Wait(800);
        Say("and so does App Settings", Parts.Try(window, "TestAppSettingsWindow") is Window { IsVisible: true, Opacity: 1 });
        ((Window)Parts.Get(window, "TestAppSettingsWindow")).Close();
        Wait(600);

        // An answer given stands. Enter while the picker fades out after Cancel took the color after all.
        var picker = (Window)Activator.CreateInstance(T("Controls.ColorPickerDialog"), All, null, [window, Avalonia.Media.Colors.Cyan], null)!;
        // Shows a dialog the app's way, which waits for its answer, and does something in it once it is up.
        bool Ask(Window asking, Action act)
        {
            Parts.Set(asking, "Owner", window);
            using var draw = DispatcherTimer.Run(() => { AvaloniaHeadlessPlatform.ForceRenderTimerTick(); return true; }, TimeSpan.FromMilliseconds(16));
            DispatcherTimer.RunOnce(act, TimeSpan.FromMilliseconds(400));
            DispatcherTimer.RunOnce(() => { if (asking.IsVisible) { Say("a dialog closes", false); asking.Close(); } }, TimeSpan.FromSeconds(4));
            return (bool?)asking.GetType().GetMethod("ShowDialog", Type.EmptyTypes)!.Invoke(asking, null) == true;
        }
        bool said = Ask(picker, () =>
        {
            Parts.Set(picker, "DialogResult", false);
            Parts.Run(picker, "Accept");
        });
        Say("a color picker that is closing takes no second answer", !said && !(bool)Parts.Get(picker, "Accepted"));
        var prompt = (Window)Activator.CreateInstance(T("Controls.PromptDialog"), All, null, ["Name", "", "OK", "text", Enum.ToObject(T("Controls.PromptKind"), 0)], null)!;
        still = false;
        said = Ask(prompt, () =>
        {
            Parts.Run(prompt, "OK_Click", prompt, new RoutedEventArgs());
            still = prompt.IsVisible;
            if (still) Parts.Run(prompt, "Cancel_Click", prompt, new RoutedEventArgs());
        });
        Say($"on: a prompt fades out and keeps its first answer ({said})", still && said);

        // The album manager borrows its body from the main window, and gives it back once it is gone.
        var body = (Control)Parts.Get(window, "LibrarySettingsScroll");
        DispatcherTimer.RunOnce(() =>
        {
            var albums = (Window)Parts.Get(window, "TestAlbumsDialog");
            albums.Close();
            still = albums.IsVisible && TopLevel.GetTopLevel(body) == albums;
        }, TimeSpan.FromMilliseconds(400));
        using (DispatcherTimer.Run(() => { AvaloniaHeadlessPlatform.ForceRenderTimerTick(); return true; }, TimeSpan.FromMilliseconds(16)))
            Parts.Run(window, "ShowLibrarySettings");
        Say("on: the album manager fades out with its body in it, and the body comes home",
            still && Parts.Try(window, "TestAlbumsDialog") == null && ReferenceEquals(body.Parent, Parts.Get(window, "LibrarySettingsHome")));

        // The details pane of the Files page.
        Parts.Run(library, "SetView", "files");
        Wait(800);
        var opening = (Task?)Parts.Run(Parts.Get(library, "FilesWorkspace"), "NewTab", Directory.CreateDirectory(Path.Combine(home, "one")).FullName);
        Wait(1000);
        Say("a folder tab is open", opening?.IsCompletedSuccessfully == true);
        object files = Parts.Get(library, "Files");
        var pane = (Border)Parts.Get(files, "DetailsPane");
        void Details(int at) => Parts.Run(files, "SetDetailsPanePosition", at);
        steps = Steps(pane, height, 0, 159,() => Details(1));
        full = pane.Height;
        Say($"on: the details slide up from the bottom ({steps} steps to {full:0})", steps > 0 && full > 60 && pane.IsVisible);
        steps = Steps(pane, width, 0, 279,() => Details(2));
        double wide = pane.Width;
        Say($"on: and in from the right ({steps} steps to {wide:0})", steps > 0 && wide > 150 && DockPanel.GetDock(pane) == Dock.Right && double.IsNaN(pane.Height));
        if (pictures != null) window.CaptureRenderedFrame()?.Save(Path.Combine(pictures, "details-right.png"), new PngBitmapEncoderOptions());
        steps = Steps(pane, width, 0, wide, () => { Details(0); still = pane.IsVisible && DockPanel.GetDock(pane) == Dock.Right; });
        Say($"on: closed, they go back out on the right ({steps} steps)", still && steps > 0 && !pane.IsVisible);
        Details(1);
        Wait(500);
        Say($"and open at the bottom again as tall as before ({pane.Height:0})", pane.IsVisible && Math.Abs(pane.Height - full) < 1 && double.IsNaN(pane.Width));
        Details(2);
        Wait(30);
        Details(0);
        Wait(30);
        Details(1);
        Wait(600);
        Say($"three quick clicks end where the last one says ({pane.Height:0})", pane.IsVisible && DockPanel.GetDock(pane) == Dock.Bottom && Math.Abs(pane.Height - full) < 1);
        Parts.SetStatic(anim, "Enabled", false);
        Details(0);
        Say("off: the details are gone at once", !pane.IsVisible);
        Details(1);
        Say("off: and there at once", pane.IsVisible && pane.Height > 60);
        Details(0);
        Parts.SetStatic(anim, "Enabled", true);

        // A new theme fades in over the old one.
        var fades = T("Controls.ThemeTransition").GetField("Active", All)?.GetValue(null) as IDictionary;
        var change = (Action<Action>)Parts.Get(Parts.Get(window, "_themePicker"), "ThemeChangeTransition");
        change(() => Parts.RunStatic(T("Services.ThemeManager"), "Apply", Enum.Parse(T("Services.Theme"), "Black")));
        Say($"on: a new theme fades in ({fades?.Count})", fades?.Count == 1);
        for (int i = 0; i < 50 && fades?.Count > 0; i++) Wait(100);   // it ends once the window has caught up with the theme
        Say("and the pictures of it are gone after", fades?.Count == 0);

        if (pictures != null)
        {
            foreach (string language in new[] { "De", "Ar" })
            {
                Parts.RunStatic(T("Services.LocaleManager"), "Apply", Enum.Parse(T("Services.Locale"), language));
                var shown = AppSettings();
                shown.CaptureRenderedFrame()?.Save(Path.Combine(pictures, $"app-settings-{language}.png"), new PngBitmapEncoderOptions());
                shown.Close();
                Wait(500);
            }
        }

        // Quitting doesn't wait for the fade of a window that is still open.
        dialog = AppSettings();
        bool closed = false, ended = false;
        window.Closed += (_, _) => closed = true;
        if (Application.Current?.ApplicationLifetime is ClassicDesktopStyleApplicationLifetime life) life.Exit += (_, _) => ended = true;
        Parts.Run(running, "RequestExit");
        for (int i = 0; i < 40 && !ended; i++) Wait(100);
        Say("Exit ends KillerShot with App Settings open", ended && closed && !dialog.IsVisible);

        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        Console.Out.Flush();
        Environment.Exit(_failed == 0 ? 0 : 1);
        return 0;
    }

    /// <summary>Does something and counts the sizes a control has on its way, between two of them. Nothing is drawn meanwhile:
    /// a frame here can take longer than the whole slide.</summary>
    private static int Steps(Control of, AvaloniaProperty size, double above, double below, Action act)
    {
        int seen = 0;
        void Look(object? sender, AvaloniaPropertyChangedEventArgs e) { if (e.Property == size && e.NewValue is double now && now > above && now < below) seen++; }
        of.PropertyChanged += Look;
        act();
        Wait(400, draws: false);
        of.PropertyChanged -= Look;
        Wait(200);
        return seen;
    }

    /// <summary>The app's own loop for a while.</summary>
    private static void Wait(int milliseconds, bool draws = true)
    {
        var frame = new DispatcherFrame();
        using var draw = DispatcherTimer.Run(() => { if (draws) AvaloniaHeadlessPlatform.ForceRenderTimerTick(); return draws; }, TimeSpan.FromMilliseconds(16));
        DispatcherTimer.RunOnce(() => frame.Continue = false, TimeSpan.FromMilliseconds(milliseconds));
        Dispatcher.UIThread.PushFrame(frame);
    }

    private static void Say(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) _failed++;
    }
}
