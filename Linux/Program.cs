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
        ((IClassicDesktopStyleApplicationLifetime)ApplicationLifetime!).MainWindow = new Shell.MainWindow();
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
                ? app.With(software ? new WaylandPlatformOptions { GlProfiles = [], ForceDrawnDecorations = true } : new WaylandPlatformOptions { ForceDrawnDecorations = true }).UseWayland()
                : app.With(new X11PlatformOptions { RenderingMode = software ? [X11RenderingMode.Software] : [X11RenderingMode.Glx, X11RenderingMode.Software] });
        app.StartWithClassicDesktopLifetime(args);
    }
}
