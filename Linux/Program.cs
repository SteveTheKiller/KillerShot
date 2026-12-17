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

    public override void Initialize() => AvaloniaXamlLoader.Load(this);
    public override void OnFrameworkInitializationCompleted()
    {
        // --demo: a scratch library of real app screenshots (DemoMode.cs). It points settings at the demo
        // copy, so it comes before the theme reads them, as in App.xaml.cs.
        bool demo = Shell.DemoMode.TryEnter(Args);
        AppTheme.Configure();
        ThemeManager.Initialize();
        RequestedThemeVariant = Option("theme") is "98SE" or "Light" ? Avalonia.Styling.ThemeVariant.Light : Avalonia.Styling.ThemeVariant.Dark;
        if (Option("theme") is { } name)
        {
            var theme = name == "98SE" ? Theme.SE98 : Enum.Parse<Theme>(name);
            ThemeManager.Apply(theme);
            if (Option("accent") is { } accent) ThemeManager.ApplyAccent(theme, Enum.Parse<Accent>(accent));
        }
        KillerFamily.Compat.TreeExtensions.TrackInput();
        Resources.MergedDictionaries.Add((IResourceProvider)AvaloniaXamlLoader.Load(new Uri("avares://KillerShot/Controls/Controls.xaml")));
        Resources.MergedDictionaries.Add((IResourceProvider)AvaloniaXamlLoader.Load(new Uri("avares://KillerShot/Controls/FilesStyles.xaml")));
        Resources.MergedDictionaries.Add((IResourceProvider)AvaloniaXamlLoader.Load(new Uri("avares://KillerShot/AppStyles.xaml")));
        Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = new Uri("pack://application:,,,/Strings/en-US.xaml") });
        LocaleManager.Initialize();
        LayoutDirection.Install();
        FilmGrain.Initialize();
        GrainTexture.Publish();
        var life = (IClassicDesktopStyleApplicationLifetime)ApplicationLifetime!;
        // Quitting is RequestExit's call, as on Windows: a capture overlay closing while the editor is
        // hidden, or a capture started from the command line with no editor, must not end the app.
        life.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        // A second launch hands its picture or command to the running copy and quits (App.Startup.Linux.cs).
        if (!demo && !ClaimInstance(Args))
        {
            base.OnFrameworkInitializationCompleted();
            return;
        }
        if (!demo)
        {
            ListenForWake();
            life.Exit += (_, _) => ReleaseInstance();
        }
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
        if (demo || open != null || command == null && !Args.Contains("--tray"))
        {
            ShowEditor();
            life.MainWindow = EditorWindow;
        }
        if (command != null) Avalonia.Threading.Dispatcher.UIThread.Post(() => RunRemoteCommand(command), Avalonia.Threading.DispatcherPriority.Background);
        base.OnFrameworkInitializationCompleted();
    }
}

static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        App.Args = args;
        // WPF lets a button draw outside its own box; Avalonia cuts it off there.
        Visual.ClipToBoundsProperty.OverrideDefaultValue<Avalonia.Controls.Button>(false);
        // WPF registers pack: addresses; the shared files name their theme files and fonts with them.
        if (!UriParser.IsKnownScheme("pack")) UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);
        var app = AppBuilder.Configure<App>().UsePlatformDetect().With(new FontManagerOptions
        {
            DefaultFamilyName = "avares://KillerShot/Fonts/#Killer Sans UI",
            // The Windows faces the themes name, as their closest faces here.
            FontFamilyMappings = new Dictionary<string, FontFamily>
            {
                ["Segoe MDL2 Assets"] = new("avares://KillerShot/Fonts/#Killer Icons"),
                ["Marlett"] = new("avares://KillerShot/Fonts/#Killer Icons"),
                ["Segoe UI"] = new("avares://KillerShot/Fonts/#Killer Sans UI"),
                ["Microsoft Sans Serif"] = new("Liberation Sans"), ["Consolas"] = new("Liberation Mono"), ["Courier New"] = new("Liberation Mono"),
            },
        }).LogToTrace(Avalonia.Logging.LogEventLevel.Warning);
        System.Diagnostics.Trace.Listeners.Add(new System.Diagnostics.TextWriterTraceListener(Console.Error));
        // About's rendering choice: software unless Hardware was picked, which tries OpenGL first.
        bool software = KillerShot.Services.RenderModeService.UsesSoftware(KillerShot.Services.RenderModeService.Choice);
        if (OperatingSystem.IsLinux())
            app = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 } && !args.Contains("--x11")
                // The app id names the menu entry, so the dock groups the window under KillerShot's icon.
                ? app.With(software ? new WaylandPlatformOptions { GlProfiles = [], ForceDrawnDecorations = true, AppId = KillerShot.Capture.Portal.AppId } : new WaylandPlatformOptions { ForceDrawnDecorations = true, AppId = KillerShot.Capture.Portal.AppId }).UseWayland()
                : app.With(new X11PlatformOptions { RenderingMode = software ? [X11RenderingMode.Software] : [X11RenderingMode.Glx, X11RenderingMode.Software] });
        app.StartWithClassicDesktopLifetime(args);
    }
}
