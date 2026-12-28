using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

// Without a desktop keyring a new album is not encrypted. The album page says so and offers a password, no text about
// recordings calls that library encrypted, and all of it changes once a password is set. It starts the whole built Linux app
// without a display, on settings of its own, and opens no window. Run it on Linux:
//   dotnet LinuxPlainAlbum.dll <folder with KillerShot.dll> [folder for pictures] [theme]
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        string? pictures = args.Length > 1 ? Directory.CreateDirectory(args[1]).FullName : null;
        string theme = args.Length > 2 ? args[2] : "Dark";
        string home = Directory.CreateTempSubdirectory("kst-plain").FullName;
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
        Parts.SetStatic(T("App"), "Args", new[] { "--theme", theme });
        var builder = ((AppBuilder)typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0)
            .MakeGenericMethod(T("App")).Invoke(null, null)!).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)Parts.GetStatic(app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", All) != null), "Fonts"))
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        builder.SetupWithLifetime(new ClassicDesktopStyleApplicationLifetime());
        var window = (Window)Parts.Get(Parts.Need(Application.Current), "EditorWindow");
        if (!window.IsVisible) window.Show();   // on the headless platform, which has no screen
        Wait(1500);

        bool Encrypted() => (bool)Parts.GetStatic(library, "IsEncrypted");
        string Recordings()
        {
            Parts.Run(window, "SyncVideoOptions");
            var where = (ComboBox)Parts.Get(window, "VideoStorageCombo");
            return (string)((ComboBoxItem)where.Items[1]!).Content!;
        }
        Say("without a keyring the new album is not encrypted", !Encrypted());
        Say($"Video Settings doesn't call it encrypted ({Recordings()})", !Recordings().Contains("ncrypted"));
        var page = (Control)Parts.Get(window, "Library");
        var notice = (Control)Parts.Get(page, "PlainBar");
        var text = (TextBlock)Parts.Get(page, "PlainText");
        Say($"the album page says so ({text.Text})", notice.IsEffectivelyVisible && text.Text?.StartsWith("Your captures are not encrypted") == true);
        Picture("page");

        bool asked = false;
        using (DispatcherTimer.Run(() =>
        {
            if (window.OwnedWindows.FirstOrDefault(w => w.GetType().Name == "PromptDialog") is not { } prompt) return true;
            asked = true;
            prompt.Close();
            return false;
        }, TimeSpan.FromMilliseconds(200)))
        {
            ((Button)Parts.Get(page, "PlainPasswordBtn")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Wait(800);
        }
        Say("its button asks for a new password, and closing that changes nothing", asked && !Encrypted() && notice.IsEffectivelyVisible);

        Parts.Run(window, "ApplyLibraryPassword", "a test password");
        Wait(2500);
        Say("a password encrypts the album and the notice goes", Encrypted() && !notice.IsVisible);
        Say($"Video Settings calls it encrypted now ({Recordings()})", Recordings().Contains("ncrypted"));

        Parts.Run(window, "ApplyLibraryPassword", new object?[] { null });
        Wait(2500);
        Say("without the password the notice is back", !Encrypted() && notice.IsEffectivelyVisible);
        ((Button)Parts.Get(page, "PlainNotNowBtn")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Wait(800);
        Parts.Run(page, "Reload");
        Wait(800);
        Say("Not now puts it away for good", !notice.IsVisible);

        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        Console.Out.Flush();
        Environment.Exit(_failed);
        return _failed;

        void Picture(string name)
        {
            if (pictures != null) window.CaptureRenderedFrame()?.Save(Path.Combine(pictures, $"plain-album-{name}-{theme}.png"), new PngBitmapEncoderOptions());
        }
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
