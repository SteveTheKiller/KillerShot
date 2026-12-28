using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;

// Every dialog opens at the app's size on Linux too: the window is as much larger as the app is, up to what the screen
// holds, and the settings windows follow a new app size while they are open. It starts the whole built Linux app without a
// display and opens no window. Windows has the same test in Shell/SelfTestDialogSize.cs. Run it on Linux:
//   dotnet LinuxDialogSize.dll <folder with KillerShot.dll> [folder for pictures]
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        string? pictures = args.Length > 1 ? Directory.CreateDirectory(args[1]).FullName : null;
        string home = Directory.CreateTempSubdirectory("kst-dialogs").FullName;
        // Before the app reads them: this run's own folders, and no desktop to ask for anything.
        foreach (string name in new[] { "HOME", "XDG_CONFIG_HOME", "XDG_DATA_HOME", "XDG_CACHE_HOME", "XDG_RUNTIME_DIR" })
            Environment.SetEnvironmentVariable(name, Directory.CreateDirectory(Path.Combine(home, name)).FullName);
        Environment.SetEnvironmentVariable("WAYLAND_DISPLAY", null);
        Environment.SetEnvironmentVariable("XDG_SESSION_TYPE", "x11");
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", "unix:path=/nonexistent");
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
        var app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        Type T(string name) => Parts.Need(app.GetType("KillerShot." + name), name);
        UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);

        Parts.RunStatic(app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", All) != null),
            "UseFolder", Directory.CreateDirectory(Path.Combine(home, "settings")).FullName);
        Parts.RunStatic(T("Services.CaptureLibrary"), "UseFolder", Path.Combine(home, "library"));
        foreach (var action in Enum.GetValues(T("Capture.ShortcutAction")))
            Parts.RunStatic(T("Services.CaptureSettings"), "SetShortcutText", action, "");   // nothing to grab
        Parts.SetStatic(T("App"), "Args", new[] { "--theme", "Dark" });
        var configure = typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0);
        var builder = ((AppBuilder)Parts.Need(configure.MakeGenericMethod(T("App")).Invoke(null, null))).UseSkia().UseHarfBuzz()
            .With((FontManagerOptions)Parts.GetStatic(app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", All) != null), "Fonts"))
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        var life = new ClassicDesktopStyleApplicationLifetime();
        builder.SetupWithLifetime(life);
        var window = (Window)Parts.Get(Parts.Need(Application.Current), "EditorWindow");
        (window.Width, window.Height) = (1000, 640);
        window.Activate();
        // A dialog's own loop runs inside the test's, so the frames are drawn by a timer, which runs in both.
        var draw = new DispatcherTimer(TimeSpan.FromMilliseconds(15), DispatcherPriority.Normal, (_, _) => AvaloniaHeadlessPlatform.ForceRenderTimerTick());
        draw.Start();
        Wait(600);

        var scales = Parts.Need(app.GetType("KillerFamily.Windowing.DialogScale"));
        double Drawn(Window dialog) => (double)Parts.Need(Parts.RunStatic(scales, "Drawn", dialog));
        var screen = Parts.Need(window.Screens.Primary).WorkingArea.Size;
        object Make(string type, params object?[] with)
        {
            var constructor = T(type).GetConstructors(All).Where(c => !c.IsStatic && c.GetParameters().Length >= with.Length
                && c.GetParameters().Zip(with).All(p => p.Second == null || p.First.ParameterType.IsInstanceOfType(p.Second))).OrderBy(c => c.GetParameters().Length).First();
            return constructor.Invoke([.. with, .. constructor.GetParameters().Skip(with.Length).Select(p => p.HasDefaultValue ? p.DefaultValue : null)]);
        }
        Action Modal(bool owned, string type, params object?[] with) => () =>
        {
            object dialog = Make(type, with);
            if (owned) Parts.Set(dialog, "Owner", window);
            // The nearest one: a dialog's own, where it has one.
            for (Type? at = dialog.GetType(); at != null; at = at.BaseType)
                if (at.GetMethod("ShowDialog", All | BindingFlags.DeclaredOnly, []) is { } show) { show.Invoke(dialog, null); return; }
        };
        var picture = new WriteableBitmap(new PixelSize(60, 40), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        string file = Path.Combine(home, "picture.png");
        picture.Save(file, new PngBitmapEncoderOptions());
        object loaded = T("Services.ImageOutput").GetMethod("Load", All, [typeof(string)])!.Invoke(null, [file])!;
        var dialogs = new List<(string Name, Action Open)>
        {
            ("prompt", Modal(true, "Controls.PromptDialog", "Rename collection", "Its captures stay where they are.", "Rename", "Holiday")),
            ("question", Modal(true, "Controls.ConfirmDialog", "Delete the capture?", "It can't be brought back.", "Delete", "Cancel")),
            ("question-from-tray", Modal(false, "Controls.ConfirmDialog", "Save failed", "The disk is full.", "Open", "OK")),
            ("color", Modal(true, "Controls.ColorPickerDialog", window, Colors.Teal)),
            ("redact", Modal(true, "Controls.RedactDialog", window, null)),
            ("toolbar", () => Parts.Run(window, "TestOpenCustomizeToolbar")),
            ("recording", Modal(false, "Controls.RecordingStorageDialog", file)),
            ("print", Modal(true, "Controls.PrintPreviewWindow", window, loaded, "Dialog size")),
            ("app-settings", () => Parts.Run(window, "ShowAppSettings")),
            ("capture-settings", () => Parts.Run(window, "TestShowCaptureSettings")),
            ("video-settings", () => Parts.Run(window, "TestShowVideoSettings")),
            ("albums", () => Parts.Run(window, "TestShowAlbums")),
        };
        var full = new Dictionary<string, Size>();
        foreach (double size in new[] { 1, 1.5, 2.5 })
        {
            Parts.Run(window, "ApplyAppScale", size, false);
            Wait(300);
            foreach (var (name, open) in dialogs)
            {
                var before = life.Windows.ToHashSet();
                Window? dialog = null;
                // Runs in the dialog's own loop, which the call that opens it waits in.
                DispatcherTimer.RunOnce(() =>
                {
                    dialog = life.Windows.FirstOrDefault(w => !before.Contains(w));
                    if (dialog == null) return;
                    Judge($"{name} at {size * 100}%", name, size, dialog);
                    if (pictures != null) dialog.CaptureRenderedFrame()?.Save(Path.Combine(pictures, $"{name}-{size * 100}.png"), new PngBitmapEncoderOptions());
                    dialog.Close();
                }, TimeSpan.FromMilliseconds(900));
                open();
                for (int i = 0; i < 60 && (dialog == null || life.Windows.Contains(dialog)); i++) Wait(50);
                if (dialog == null) Say($"{name} at {size * 100}% opens", false);
            }
        }
        foreach (var (name, open) in dialogs.Where(d => d.Name.EndsWith("-settings")))
        {
            Parts.Run(window, "ApplyAppScale", 1.0, false);
            var before = life.Windows.ToHashSet();
            open();
            Wait(700);
            var dialog = life.Windows.First(w => !before.Contains(w));
            foreach (double size in new[] { 1.5, 1, 1.25, 1 })
            {
                Parts.Run(window, "ApplyAppScale", size, false);
                Wait(400);
                Judge($"{name}, open, at {size * 100}%", name, size, dialog);
            }
            dialog.Close();
            Wait(500);
        }
        // On a narrow screen the card is drawn smaller before it cuts into its 420 wide column.
        Parts.Set(window, "SettingsWindowLimit", new Size(1000, 700));
        Parts.Run(window, "ApplyAppScale", 2.5, false);
        foreach (var (name, open) in dialogs.Where(d => d.Name is "capture-settings" or "video-settings"))
        {
            var before = life.Windows.ToHashSet();
            open();
            Wait(700);
            var dialog = life.Windows.First(w => !before.Contains(w));
            var card = (Control)Parts.Get(dialog, "Card");
            var column = card.GetVisualDescendants().OfType<Control>().First(c => c.Width == 420);
            double left = Parts.Need(column.TranslatePoint(default, card) as object) is Point at ? at.X : 0;
            Say($"{name} on a narrow screen: the column goes from {left:0.#} to {left + column.Bounds.Width:0.#} in a card {card.Bounds.Width:0.#} wide",
                left >= 8 && left + column.Bounds.Width <= card.Bounds.Width - 8);
            dialog.Close();
            Wait(500);
        }
        Directory.Delete(home, true);
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        Console.Out.Flush();
        Environment.Exit(_failed == 0 ? 0 : 1);
        return 0;

        void Judge(string label, string name, double size, Window dialog)
        {
            double drawn = Drawn(dialog);
            Size now = dialog.ClientSize;
            string said = $"{label} is {now.Width:0.#} by {now.Height:0.#}, drawn at {drawn * 100:0.#}%";
            if (size == 1)
            {
                bool first = full.TryAdd(name, now);
                Say(said, first ? drawn == 1 : Math.Abs(now.Width - full[name].Width) <= 1 && Math.Abs(now.Height - full[name].Height) <= 1);
                return;
            }
            // A card that fades in on the wrong part stays black.
            int colors = Colored(dialog), waited = 0;
            for (; colors < 40 && waited < 3000; waited += 250) { Wait(250); colors = Colored(dialog); }
            if (waited > 0) Say($"{label} is drawn {waited} ms late ({colors} colors)", colors >= 40);
            Size was = full[name];
            // A window that is as tall as its content stops at 1080 on the screen of a test without a display.
            bool fits = was.Width * size <= screen.Width && was.Height * size <= Math.Min(screen.Height, 1140) - 60;
            Say(said + (fits ? "" : ", as much as the screen holds"), now.Width <= screen.Width + 1 && now.Height <= screen.Height + 1 && (fits
                ? Math.Abs(drawn - size) < 0.01 && Math.Abs(now.Width - was.Width * size) <= 3 && Math.Abs(now.Height - was.Height * size) <= 6
                : drawn > 1.01 || was.Width * 1.1 >= screen.Width || was.Height * 1.1 >= screen.Height));
        }

        static int Colored(Window dialog)
        {
            using var shot = Parts.Need(dialog.CaptureRenderedFrame());
            using var held = shot.Lock();
            var seen = new HashSet<int>();
            for (int y = 0; y < held.Size.Height; y += 3)
                for (int x = 0; x < held.Size.Width; x += 3)
                    seen.Add(System.Runtime.InteropServices.Marshal.ReadInt32(held.Address, y * held.RowBytes + x * 4));
            return seen.Count;
        }

        static void Wait(int milliseconds)
        {
            var frame = new DispatcherFrame();
            using var _ = new Timer(_ => Dispatcher.UIThread.Post(() => frame.Continue = false, DispatcherPriority.Background), null, milliseconds, Timeout.Infinite);
            Dispatcher.UIThread.PushFrame(frame);
        }
    }

    private static void Say(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) _failed++;
    }
}
