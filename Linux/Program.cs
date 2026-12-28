using System.Text.Json;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using KillerShot.Controls;
using KillerShot.Services;

namespace KillerShot;

public partial class App : Application
{
    internal static string[] Args = [];
    internal static string? Option(string name) { int i = Array.IndexOf(Args, "--" + name); return i >= 0 && i + 1 < Args.Length ? Args[i + 1] : null; }
    internal static bool IsPortable() => false;

    /// <summary>The command this copy was started for, or null when it is the app.</summary>
    internal static string[]? PendingCli { get; set; }
    /// <summary>Running on Avalonia's own Wayland backend, set before the app starts.</summary>
    internal static bool OnWayland { get; set; }
    private static bool _kitReady;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <summary>The theme, the styles, the language and the grain, before any window exists.</summary>
    internal static void InitializeKit()
    {
        if (_kitReady) return;
        _kitReady = true;
        ((App)Current!).LoadKit();
    }

    private void LoadKit()
    {
        AppTheme.Configure();
        KillerFamily.Accessibility.AccessibleControls.Initialize();   // the focus ring, and names for the icon buttons, as in App.xaml.cs
        KillerFamily.Theming.AccentShadow.Initialize();   // the outline of yellow text in Light
        KillerFamily.Controls.WheelNotch.Register();   // a notch of the wheel goes as far as on Windows
        KillerShot.Controls.AltDrag.Register();   // Alt+drag moves and Alt+right-drag sizes any window, as on Windows
        KillerShot.Controls.TextFieldCard.Register();   // every text box's right-click tile card
        KillerFamily.Layout.ShortcutHints.Initialize(Settings.Get, Settings.Set);
        // An AppImage copy updates itself from this release asset; build/package-linux.ps1 gives it that name.
        LinuxUpdate.AppImageAsset = "KillerShot-x86_64.AppImage";
        ThemeManager.Initialize();
        KillerShot.Controls.AnimationSwitch.Start();
        RequestedThemeVariant = Option("theme") is "98SE" or "Light" ? Avalonia.Styling.ThemeVariant.Light : Avalonia.Styling.ThemeVariant.Dark;
        if (Option("theme") is { } name)
        {
            var theme = name == "98SE" ? Theme.SE98 : Enum.Parse<Theme>(name);
            ThemeManager.Apply(theme);
            if (Option("accent") is { } accent) ThemeManager.ApplyAccent(theme, Enum.Parse<Accent>(accent));
        }
        KillerFamily.Compat.TreeExtensions.TrackInput();
        SelectedText.Track();
        foreach (string sheet in new[] { "Controls/Controls.xaml", "Controls/FilesStyles.xaml", "AppStyles.xaml" })
            Resources.MergedDictionaries.Add(System.Windows.ResourceDictionary.Load(sheet));
        Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = new Uri("pack://application:,,,/Strings/en-US.xaml") });
        LocaleManager.Initialize();
        KillerShot.Controls.MenuIcons.Install();
        LayoutDirection.Install();
        FilmGrain.Initialize();
        GrainTexture.Publish();
        // Linux desktops give no contrast palette, so while the desktop asks for high contrast the app shows Black with
        // no grain and saves neither, and goes back to the saved theme the moment it stops asking.
        KillerFamily.Accessibility.DesktopContrast.Changed += () =>
        {
            System.Windows.SystemParameters.Changed(nameof(System.Windows.SystemParameters.HighContrast));
            ThemeManager.StandIn(KillerFamily.Accessibility.DesktopContrast.High ? Theme.Black : null);
        };
        KillerFamily.Accessibility.DesktopContrast.Watch();
    }

    /// <summary>Starts a command, or the copy that keeps the clipboard for one. Neither claims the single
    /// instance, opens the library or wipes the running app's playback copies, as in App.xaml.cs.</summary>
    private void StartCommand(string[] command)
    {
        // The messages a command can print; the rest of the kit waits for the region selector.
        Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = new Uri("pack://application:,,,/Strings/en-US.xaml") });
        // With no desktop, Cli.Linux.cs runs the command itself.
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime life) return;
        life.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Avalonia.Threading.Dispatcher.UIThread.Post(async () =>
        {
            // The clipboard and the list of monitors belong to a window. This one is never shown: the
            // lifetime shows only a main window it has before it starts.
            var window = new Avalonia.Controls.Window();
            life.MainWindow = window;
            if (command is [Cli.Program.ClipboardHolder, var folder]) { OffTheDock(window); _ = Cli.Program.HoldClipboardAsync(folder, life); return; }
            await ScreensKnown(window);
            OffTheDock(window);
            Cli.Program.Start(command, attachConsole: false, code => life.Shutdown(code));
        });
    }

    /// <summary>Wayland lists the screens a moment after a window is made, and tells it their scaling just
    /// after that, or nothing at all at 100%.</summary>
    private static async Task ScreensKnown(Avalonia.Controls.Window window)
    {
        if (!KillerShot.Capture.DesktopSession.IsWayland) return;
        for (int i = 0; i < 200 && window.Screens.All.Count == 0; i++) await Task.Delay(10);
        for (int i = 0; i < 10 && window.RenderScaling == 1; i++) await Task.Delay(10);
    }

    /// <summary>Avalonia tells a Wayland desktop of a window as soon as it is made. GNOME then lists one that is never shown,
    /// and a click on the dock icon goes to it instead of opening the editor. The clipboard and the monitors work without it.</summary>
    private static void OffTheDock(Avalonia.Controls.Window window)
    {
        if (!OnWayland || window.IsVisible || window.PlatformImpl is not { } inner) return;
        // The names are written out in place, so the native build keeps the method.
        var kind = Type.GetType("Avalonia.Wayland.WindowBaseImpl, Avalonia.Wayland");
        if (kind?.IsInstanceOfType(inner) == true && kind.GetMethod("Hide") is { } hide) hide.Invoke(inner, null);
        else System.Diagnostics.Trace.WriteLine("KillerShot: a window that is never shown stays on the dock, Avalonia's Wayland window has changed.");
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (PendingCli is { } pending)
        {
            StartCommand(pending);
            base.OnFrameworkInitializationCompleted();
            return;
        }
        // From here on this is the app itself: an exception nobody caught is logged and survived, as in App.xaml.cs.
        CrashLog.Install(this);
        // --demo: a scratch library of real app screenshots (DemoMode.cs). It points settings at the demo
        // copy, so it comes before the theme reads them, as in App.xaml.cs.
        bool demo = Shell.DemoMode.TryEnter(Args);
        InitializeKit();
        CursorTheme.PlaceTips();   // tooltips keep clear of the desktop's own pointer
        IconTheme.Watch();   // the desktop's icon theme for the file picker, which GNOME gives only through the portal
        var life = ApplicationLifetime as IClassicDesktopStyleApplicationLifetime ?? throw new InvalidOperationException("KillerShot runs as a desktop app only.");
        // Quitting is RequestExit's call, as on Windows: a capture overlay closing while the editor is
        // hidden, or a capture started from the command line with no editor, must not end the app.
        life.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        // A second launch hands its picture or command to the running copy and quits (App.Startup.Linux.cs).
        if (!demo && !ClaimInstance(Args))
        {
            base.OnFrameworkInitializationCompleted();
            return;
        }
        life.Exit += (_, _) => ReleaseOnExit(demo);
        if (!demo)
        {
            TidyDecryptedCopies();
            ListenForWake();
            Task.Run(KillerShot.Capture.Portal.EnsureDesktopFile);
        }
        if (OnWayland) { KillerFamily.Accessibility.ScreenReader.StartOnWayland(); WaylandKeyRepeat.Start(); WaylandPointer.Start(); }
        // The library opens off this thread so the window paints first, after the wipe of decrypted
        // copies a session that did not close cleanly left behind, as in App.xaml.cs.
        if (demo) Shell.DemoMode.BeginSeed();
        else CaptureLibrary.BeginOpenAfter(VideoCaptures.WipePlayback);
        // Windows' Screenshots and Screen Recordings folders are there already; a fresh Linux desktop makes them on
        // its first capture. Making them here keeps a first run from showing the default folders as unavailable.
        if (!demo)
            foreach (string folder in new[] { OutputFiles.DefaultFolder, VideoSettings.DefaultFolder })
                try { Directory.CreateDirectory(folder); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        StartControllers(demo);
        // Started for a capture or with --tray: stay out of sight. Otherwise, or asked to open a
        // picture, show the editor.
        string? command = CommandArgument(Args), open = OpenArgument(Args);
        if (open != null) OpenImage(open);
        if (demo || open != null || command == null && !Args.Contains("--tray")) ShowEditor();
        Avalonia.Threading.Dispatcher.UIThread.Post(async () =>
        {
            // The clipboard and the list of monitors belong to a window, so a start with no editor gets one that is
            // never shown, until the editor opens. It is made here because the lifetime shows a main window it starts with.
            var window = life.MainWindow ??= new KillerFamily.Compat.Window();
            if (window.IsVisible && command == null) return;
            await ScreensKnown(window);
            OffTheDock(window);
            if (command != null) RunLaunchCommand(command);
        }, Avalonia.Threading.DispatcherPriority.Background);
        base.OnFrameworkInitializationCompleted();
    }
}

static class Program
{
    [System.Runtime.InteropServices.DllImport("libc.so.6", EntryPoint = "dlopen")]
    private static extern nint OpenLibrary(string path, int flags);

    /// <summary>Ties the text shaper that ships with the app to its own code. FreeType 2.14 loads the system's HarfBuzz for the whole process
    /// while fontconfig reads a font that isn't in its cache yet. A shaper still looking for its functions after that finds the system's, and the app crashes.</summary>
    private static void BindTextShaper()
    {
        const int now = 2;
        try { OpenLibrary(Path.Combine(AppContext.BaseDirectory, "libHarfBuzzSharp.so"), now); }
        catch (EntryPointNotFoundException) { }   // a C library from before 2.34, older than any FreeType that does this
    }

    private static FontManagerOptions Fonts
    {
        get
        {
            var faces = new Dictionary<string, FontFamily>
            {
                ["Segoe MDL2 Assets"] = new("avares://KillerShot/Fonts/#Killer Icons"),
                ["Segoe Fluent Icons"] = new("avares://KillerShot/Fonts/#Killer Icons"),
                ["Marlett"] = new("avares://KillerShot/Fonts/#Killer Icons"),
            };
            // The Windows faces the themes name, as their closest faces here. One that is installed keeps its name: the system also
            // picks it for scripts the app's own faces lack, and a stand-in without those letters would leave the text blank.
            var installed = SkiaSharp.SKFontManager.Default.GetFontFamilies().ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, face) in new[]
            {
                ("Segoe UI", "avares://KillerShot/Fonts/#Killer Sans UI"), ("Microsoft Sans Serif", "Liberation Sans"),
                ("Consolas", KillerFamily.Controls.CodeFont.Pick(installed)), ("Courier New", KillerFamily.Controls.CodeFont.Pick(installed)),
            })
                if (!installed.Contains(name)) faces[name] = new(face);
            return new() { DefaultFamilyName = "avares://KillerShot/Fonts/#Killer Sans UI", FontFamilyMappings = faces };
        }
    }

    [STAThread]
    public static int Main(string[] args)
    {
        BindTextShaper();   // before anything looks for a font
        // WPF registers pack: addresses; the shared files name their theme files and fonts with them.
        if (!UriParser.IsKnownScheme("pack")) UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);
        // Before anything that could reach a running copy: a command never hands over to it or opens the editor.
        if (args is [KillerShot.Cli.Program.ClipboardHolder, _]) return KillerShot.Cli.Program.RunConsole(args, () => Desktop(args));
        if (KillerFamily.CommandLine.CommandLineEntry.GetArguments(args, KillerShot.Cli.Program.Commands) is { } command)
            return KillerShot.Cli.Program.RunConsole(command, () => Desktop(args));
        App.Args = args;
        System.Diagnostics.Trace.Listeners.Add(new System.Diagnostics.TextWriterTraceListener(Console.Error));
        return Desktop(args).StartWithClassicDesktopLifetime(args);
    }

    private static AppBuilder Desktop(string[] args)
    {
        // WPF lets a button draw outside its own box; Avalonia cuts it off there.
        Visual.ClipToBoundsProperty.OverrideDefaultValue<Avalonia.Controls.Button>(false);
        var app = AppBuilder.Configure<App>().UsePlatformDetect().With(Fonts).LogToTrace(Avalonia.Logging.LogEventLevel.Warning);
        // About's rendering choice: software unless Hardware was picked, which tries OpenGL first.
        bool software = KillerShot.Services.RenderModeService.UsesSoftware(KillerShot.Services.RenderModeService.Choice);
        App.OnWayland = OperatingSystem.IsLinux() && Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 } && !args.Contains("--x11");
        if (App.OnWayland)
        {
            // The app id names the menu entry, so the dock groups the window under KillerShot's icon. The desktop must not be asked for
            // title bars here: a window's own setting isn't passed on when it is shown, so KWin would draw a second one over ours.
#pragma warning disable AVALONIA_WAYLAND_FORCE_CSD   // Avalonia may still rename it. A build with a newer Avalonia says so.
            var wayland = new WaylandPlatformOptions { ForceDrawnDecorations = true, AppId = KillerShot.Capture.Portal.AppId };
#pragma warning restore AVALONIA_WAYLAND_FORCE_CSD
            if (software) wayland.GlProfiles = [];
            app = app.With(wayland).UseWayland();
        }
        else if (OperatingSystem.IsLinux())
            app = app.With(new X11PlatformOptions { RenderingMode = software ? [X11RenderingMode.Software] : [X11RenderingMode.Glx, X11RenderingMode.Software] });
        return app;
    }
}
