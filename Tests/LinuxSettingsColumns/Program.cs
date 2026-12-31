using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;

// App Settings in the whole built Linux app without a display: its two columns end about level and keep a clear gap, and no
// word is cut off, in every language, with a tray and without one. It runs on settings of its own and opens no window. Run it
// on Linux:
//   dotnet LinuxSettingsColumns.dll <folder with KillerShot.dll> <theme> [folder for pictures]
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private const double Gap = 32, Row = 31;
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]), colors = args[1];
        string? pictures = args.Length > 2 ? Directory.CreateDirectory(args[2]).FullName : null;
        string home = Directory.CreateTempSubdirectory("kst-columns").FullName;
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
        Parts.RunStatic(settings, "Set", "Animations", "0");
        Parts.RunStatic(T("Services.CaptureLibrary"), "UseFolder", Path.Combine(home, "library"));
        foreach (var action in Enum.GetValues(T("Capture.ShortcutAction")))
            Parts.RunStatic(T("Services.CaptureSettings"), "SetShortcutText", action, "");   // nothing to grab
        Parts.SetStatic(T("App"), "Args", new[] { "--theme", colors });
        var builder = ((AppBuilder)typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0)
            .MakeGenericMethod(T("App")).Invoke(null, null)!).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)Parts.GetStatic(app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", All) != null), "Fonts"))
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        builder.SetupWithLifetime(new ClassicDesktopStyleApplicationLifetime());
        var window = (Window)Parts.Get(Parts.Need(Application.Current), "EditorWindow");
        window.Activate();
        Wait(800);

        SortedSet<string> near = [], uneven = [], cut = [], reach = [], high = [], trimmed = [];
        int boxes = 0, wraps = 0;
        var locale = T("Services.Locale");
        var speak = T("Services.LocaleManager").GetMethod("Apply", All, [locale])!;
        foreach (bool tray in new[] { true, false })
            foreach (object language in Enum.GetValues(locale))
            {
                speak.Invoke(null, [language]);
                Parts.SetStatic(T("Shell.DesktopTray"), "Available", tray);
                Parts.Run(window, "ShowAppSettings");
                Wait(150);
                Look((Window)Parts.Get(window, "TestAppSettingsWindow"), language.ToString()!, tray);
            }
        // Capture and Video Settings, every page of them.
        foreach (object language in Enum.GetValues(locale))
        {
            speak.Invoke(null, [language]);
            foreach (var (open, held) in new[] { ("TestShowCaptureSettings", "TestCaptureSettingsWindow"), ("TestShowVideoSettings", "TestVideoSettingsWindow") })
            {
                Parts.Run(window, open);
                Wait(150);
                var dialog = (Window)Parts.Get(window, held);
                if (open.Contains("Capture"))
                    foreach (string page in new[] { "CsPageAfter", "CsPageOutput", "CsPageCapture" }) ((Control)Parts.Get(window, page)).IsVisible = true;
                Wait(100);
                Boxes(dialog, $"{language} {open[8..]}");
                if (pictures != null && language.ToString() is "De" or "UkUA" or "HuHU") dialog.CaptureRenderedFrame()?.Save(Path.Combine(pictures!, $"{colors}-{open[8..]}-{language}.png"), new PngBitmapEncoderOptions());
                dialog.Close();
                for (int i = 0; i < 20 && Parts.Try(window, held) != null; i++) Wait(50);
            }
        }
        Say($"the columns are {Gap} apart or more", near);
        Say("both columns end within a row of each other in English", uneven);
        Say("no word is cut off", cut);
        Say("Rendering stands on the left, after the switches", reach);
        Say("a box stands at the first line of its label", high);
        Say($"no label of a box is cut off ({boxes} boxes, {wraps} with two lines or more)", trimmed);
        Console.WriteLine(_failed == 0 ? "PASS" : _failed + " FAILED");
        Directory.Delete(home, true);
        Environment.Exit(_failed);
        return _failed;

        // A box stands at its label's first line: two lines have it where one line does.
        void Boxes(Window dialog, string where)
        {
            var offs = new List<(string Text, double Off, bool Wraps)>();
            foreach (var box in dialog.GetVisualDescendants().OfType<CheckBox>().Where(b => b.IsEffectivelyVisible && b.Bounds.Width > 0))
            {
                if (box.GetVisualDescendants().OfType<TextBlock>().LastOrDefault(t => t.IsEffectivelyVisible && t.Text?.Length > 1) is not { } label) continue;
                var ring = box.GetVisualDescendants().OfType<Grid>().First(g => g.Width is 15 or 16);
                var lines = label.TextLayout.TextLines;
                double Y(Visual part, double y) => part.TranslatePoint(new Point(0, y), dialog)!.Value.Y;
                offs.Add((label.Text!, Y(ring, ring.Bounds.Height / 2) - Y(label, lines[0].Height / 2), lines.Count > 1));
                boxes++;
                if (lines.Count > 1) wraps++;
                var end = label.TranslatePoint(new Point(label.TextLayout.Width, 0), box)!.Value.X;
                if (label.TextLayout.Width > label.Bounds.Width + 0.6 || end > box.Bounds.Width + 0.6 || lines.Any(l => l.HasCollapsed)) trimmed.Add($"{where} {label.Text}");
            }
            foreach (var (text, off, _) in offs.Where(o => o.Wraps))
                if (offs.Any(o => !o.Wraps) && Math.Abs(off - offs.Where(o => !o.Wraps).Average(o => o.Off)) > 1.01) high.Add($"{where} {text} {off:0.#}");
        }

        void Look(Window dialog, string language, bool tray)
        {
            string where = language + (tray ? "" : " without a tray");
            Boxes(dialog, where);
            var mode = (Control)Parts.Get(dialog, "RenderModeBox");
            var close = (Control)Parts.Get(dialog, "CloseButton");
            var columns = close.GetVisualAncestors().OfType<Grid>().First(g => g.ColumnDefinitions.Count == 3);
            Rect In(Visual part) => new Rect(part.Bounds.Size).TransformToAABB(part.TransformToVisual(columns)!.Value);
            double middle = columns.ColumnDefinitions[0].ActualWidth;
            var words = columns.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text?.Length > 1).ToList();
            var parts = words.Where(t => !mode.IsVisualAncestorOf(t) && !close.IsVisualAncestorOf(t)).Append<Visual>(mode).Append(close).ToList();
            var left = parts.Where(p => In(p).Left < middle).ToList();
            var right = parts.Except(left).ToList();
            double edge = columns.GetVisualDescendants().OfType<CheckBox>().Where(b => b.IsEffectivelyVisible && In(b).Left >= middle).Min(b => In(b).Left);
            double gap = Math.Min(edge, right.Min(p => In(p).Left)) - left.Max(p => In(p).Right);
            if (gap < Gap - 0.6) near.Add($"{where} {gap:0.#}");
            // Close stands at the foot of its column, so the hole over it is what an uneven column shows.
            double hole = In(close).Top - close.Margin.Top - right.Where(p => p != close).Max(p => In(p).Bottom), below = columns.Bounds.Height - left.Max(p => In(p).Bottom);
            if (language == "EnUS" && (hole > Row || below > Row)) uneven.Add($"{where} over Close {hole:0}, under the left {below:0}");
            if (!left.Contains(mode) || left.Any(p => In(p).Bottom > In(mode).Bottom + 1)) reach.Add(where);
            foreach (var text in words)
                if (text.TextLayout.Width > text.Bounds.Width + 0.6 || text.TextLayout.TextLines.Any(line => line.HasCollapsed)) cut.Add($"{where} {text.Text}");

            if (language is "EnUS" or "De" or "UkUA" or "HuHU" or "Ar" or "HeIL")
            {
                Console.WriteLine($"{colors} {where}: gap {gap:0.#}, over Close {hole:0.#}, under the left {below:0.#}, {dialog.Bounds.Width:0}x{dialog.Bounds.Height:0}");
                if (pictures != null) dialog.CaptureRenderedFrame()?.Save(Path.Combine(pictures, $"{colors}-{language}{(tray ? "" : "-notray")}.png"), new PngBitmapEncoderOptions());
            }
            dialog.Close();
            for (int i = 0; i < 20 && Parts.Try(window, "TestAppSettingsWindow") != null; i++) Wait(50);
        }
    }

    private static void Wait(int ms) => Dispatcher.UIThread.MainLoop(new CancellationTokenSource(ms).Token);

    private static void Say(string what, SortedSet<string> bad)
    {
        Console.WriteLine((bad.Count == 0 ? "PASS: " : "FAIL: ") + what + (bad.Count > 0 ? $" ({bad.Count}): " + string.Join(", ", bad.Take(12)) : ""));
        if (bad.Count > 0) _failed++;
    }
}
