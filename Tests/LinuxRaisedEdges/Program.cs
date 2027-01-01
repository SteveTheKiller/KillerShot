using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;

// The recording bar, the review bar and the color squares are light at the top and left and dark at the bottom and right on
// Linux too, and 98SE keeps its lines. It starts the whole built Linux app without a display and opens no window. Windows has the
// same test in Tests/RaisedEdges, and the camera's plate is drawn by the same code there. Run it on Linux:
//   dotnet LinuxRaisedEdges.dll <folder with KillerShot.dll> [folder for pictures]
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static int _failed;

    private static void Say(string what, bool good, string detail)
    {
        Console.WriteLine((good ? "PASS: " : "FAIL: ") + what + ": " + detail);
        if (!good) _failed++;
    }

    private static void Wait(int ms) => Dispatcher.UIThread.MainLoop(new CancellationTokenSource(ms).Token);

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        string? pictures = args.Length > 1 ? Directory.CreateDirectory(args[1]).FullName : null;
        string home = Directory.CreateTempSubdirectory("kst-edges").FullName;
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
        builder.SetupWithLifetime(new ClassicDesktopStyleApplicationLifetime());
        var window = (Window)Parts.Get(Parts.Need(Application.Current), "EditorWindow");
        (window.Width, window.Height) = (900, 640);
        Wait(600);

        // The app's own pieces, out of the windows they are made for and on one plain page.
        Control Out(Window from) { var content = (Control)Parts.Need(from.Content); from.Content = null; return content; }
        var bars = app.GetTypes().Single(t => t.Name == "CaptureChromeWindows");
        var bar = bars.GetMethod("Bar", All)!;
        var recording = Out((Window)bar.Invoke(null, [new TextBlock { Text = "0:00", Margin = new Thickness(20, 8) }, Activator.CreateInstance(bar.GetParameters()[1].ParameterType)])!);
        Parts.Run(window, "ShowReviewBar");
        var review = (Border)Parts.Get(window, "_reviewBar");
        ((Panel)review.Parent!).Children.Remove(review);
        review.IsVisible = true;
        var red = Color.FromRgb(0xDD, 0x50, 0x4B);
        var maker = T("Controls.ColorPickerDialog").GetConstructors(All).First(c => !c.IsStatic);
        var picker = Out((Window)maker.Invoke([null, red, .. maker.GetParameters().Skip(2).Select(p => p.HasDefaultValue ? p.DefaultValue : null)]));
        picker.Width = 300;
        object scenes = RuntimeHelpers.GetUninitializedObject(T("Shell.ScenesPage"));
        T("Shell.ScenesPage").GetField("_settings", All)!.SetValue(scenes, new StackPanel { Width = 250 });
        var line = (Control)T("Shell.ScenesPage").GetMethod("Swatch", All)!.Invoke(scenes, [(Func<string>)(() => "#DD504B"), (Action<string>)(_ => { })])!;
        var page = new StackPanel { Spacing = 12, Margin = new Thickness(12), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        // Vietnam's is red out to every corner, a color no page has.
        var flag = (Control)T("Controls.LanguageFlags").GetMethod("Badge", All)!.Invoke(null, [Enum.Parse(T("Services.Locale"), "ViVN"), 18.0])!;
        flag.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        page.Children.AddRange([flag, recording, review, (Control)line.Parent!, picker]);
        window.Content = page;
        Wait(300);
        Border Of(Control root, double height) => root.GetVisualDescendants().OfType<Border>().First(b => b.Child is null && b.Height == height);
        var pieces = new (string Name, Border Piece)[]
        {
            ("the recording bar", recording as Border ?? recording.GetVisualDescendants().OfType<Border>().First(b => b.BorderThickness.Left > 0)),
            ("the review bar", review), ("a color in a scene", Of((Control)line.Parent!, 12)), ("the picker's new color", Of(picker, 44)),
        };

        var themes = T("Services.Theme");
        var apply = T("Services.ThemeManager").GetMethod("Apply", All, [themes])!;
        // There and back, on the same pieces.
        foreach (string theme in new[] { "Dark", "Light", "SE98", "Bruised", "TrashPolka", "SE98", "Dark" })
        {
            apply.Invoke(null, [Enum.Parse(themes, theme)]);
            Wait(400);
            using var frame = window.CaptureRenderedFrame()!;
            if (pictures != null) frame.Save(Path.Combine(pictures, theme + ".png"), new PngBitmapEncoderOptions());
            foreach (var (name, piece) in pieces) Judge(theme, name, piece, window, frame);
            int corners = Corners(flag, window, frame);
            Say($"{theme}: a language's flag is {(theme == "SE98" ? "round" : "a cut piece")}", theme == "SE98" ? corners == 0 : corners >= 3, corners + " of 4 corners are filled");
        }
        Console.WriteLine(_failed == 0 ? "PASS" : _failed + " FAILED");
        Directory.Delete(home, true);
        Environment.Exit(_failed);
        return _failed;
    }

    // How many of an 18px flag's corners aren't the page behind it, where a circle of that size leaves them free.
    private static unsafe int Corners(Control flag, Window window, WriteableBitmap frame)
    {
        Point at = flag.TranslatePoint(new Point(0, 0), window)!.Value;
        using var bits = frame.Lock();
        nint start = bits.Address;
        int row = bits.RowBytes;
        uint Pixel(double x, double y) => *(uint*)((byte*)start + (int)(at.Y + y) * row + (int)(at.X + x) * 4);
        uint page = Pixel(-4, -4);
        return new[] { (1, 1), (16, 1), (1, 16), (16, 16) }.Count(c => Pixel(c.Item1, c.Item2) != page);
    }

    private static unsafe void Judge(string theme, string name, Border piece, Window window, WriteableBitmap frame)
    {
        Rect box = new Rect(piece.Bounds.Size).TransformToAABB(piece.TransformToVisual(window)!.Value);
        int left = (int)Math.Round(box.Left), top = (int)Math.Round(box.Top), right = (int)Math.Round(box.Right) - 1, bottom = (int)Math.Round(box.Bottom) - 1;
        using var bits = frame.Lock();
        int row = bits.RowBytes;
        nint start = bits.Address;
        double Light(int x, int y) { byte* at = (byte*)start + y * row + x * 4; return at[1] * 0.59 + (at[0] + at[2]) * 0.205; }
        // Along the middle of a side, so many pixels in from it.
        double Side(char side, int deep)
        {
            int from = side is 't' or 'b' ? left : top, to = side is 't' or 'b' ? right : bottom, near = (to - from) / 4;
            return Enumerable.Range(from + near, Math.Max(1, to - from - 2 * near)).Average(i => side switch
            { 't' => Light(i, top + deep), 'b' => Light(i, bottom - deep), 'l' => Light(left + deep, i), _ => Light(right - deep, i) });
        }
        double[] off = [.. "tlbr".Select(side => Side(side, 0) - Side(side, 2))];
        string seen = $"top {off[0]:0}, left {off[1]:0}, bottom {off[2]:0}, right {off[3]:0}";
        if (theme == "SE98") { Say($"98SE: {name} has the same line all around, or none", off.Max() - off.Min() < 6, seen); return; }
        // Nothing is darker than a black bar.
        bool Dark(char side, double by) => by < -2 || Side(side, 0) < 8;
        Say($"{theme}: {name} is raised", off[0] > 2 && off[1] > 2 && Dark('b', off[2]) && Dark('r', off[3]), seen);
        // How far the light goes toward white: a button's 38 percent, where a pane has 25.
        double strength = off[0] / (255 - Side('t', 2));
        Say($"{theme}: {name} has a bar's strong light, not a pane's soft one", strength > 0.32, $"{strength:0.00}");
    }
}
