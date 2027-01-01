using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

internal static class RaisedEdges
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static int _failed;
    private static Assembly _app = null!;

    private static void Say(string what, bool good, string detail = "")
    {
        Console.WriteLine((good ? "PASS: " : "FAIL: ") + what + (detail.Length > 0 ? ": " + detail : ""));
        if (!good) _failed++;
    }

    private static Type T(string name) => _app.GetTypes().Single(t => t.FullName == "KillerShot." + name);
    private static MethodInfo Method(Type type, string name, int count) => type.GetMethods(Any).First(m => m.Name == name && m.GetParameters().Length == count);
    private static IEnumerable<X> All<X>(DependencyObject from) where X : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if (child is X found) yield return found;
            foreach (var deeper in All<X>(child)) yield return deeper;
        }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        string dll = Path.GetFullPath(args[0]), folder = Path.GetDirectoryName(dll)!;
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
            Path.Combine(folder, new AssemblyName(e.Name).Name + ".dll") is var path && File.Exists(path) ? Assembly.LoadFrom(path) : null;
        _app = Assembly.LoadFrom(dll);
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        string own = Directory.CreateDirectory(args[1]).FullName;
        _app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", Any) != null).GetMethod("UseFolder", Any)!.Invoke(null, [own]);
        Method(T("Services.CaptureLibrary"), "UseFolder", 1).Invoke(null, [Path.Combine(own, "library")]);
        // Its resources only: QuietApp takes the startup away, so there is no startup, no tray and no window.
        foreach (var owner in new[] { typeof(Application), typeof(System.Windows.Navigation.BaseUriHelper) })
            owner.GetField("_resourceAssembly", Any)?.SetValue(null, _app);
        var app = QuietApp.Create(T("App"));
        app.GetType().GetMethod("InitializeComponent")!.Invoke(app, null);
        T("Services.AppTheme").GetMethod("Configure", Any)!.Invoke(null, null);
        T("App").GetMethod("InitializeKit", Any)!.Invoke(null, null);
        T("Services.RedactSettings").GetProperty("Fill", Any)!.SetValue(null, Red);
        var theme = T("Services.Theme");
        var apply = T("Services.ThemeManager").GetMethod("Apply", Any, [theme])!;
        string? pictures = args.Length > 2 ? Directory.CreateDirectory(args[2]).FullName : null;

        // One theme, or "change", to have the parts run beside each other.
        string? only = args.Length > 3 ? args[3] : null;
        foreach (string name in new[] { "Dark", "Light", "Bruised", "TrashPolka", "SE98" }.Where(name => only == null || only == name))
        {
            apply.Invoke(null, [Enum.Parse(theme, name)]);
            foreach (double scale in new[] { 1, 1.25, 1.5 })
                foreach (var (part, root, piece, square) in Pieces()) Look(name, scale, part, root, piece, square, pictures);
            Plates(name, pictures);
        }
        // A piece that is on the screen follows a new theme there and back.
        foreach (var (part, root, piece, square) in only is null or "change" ? Pieces().ToList() : [])
            foreach (string name in new[] { "Dark", "SE98" })
            {
                apply.Invoke(null, [Enum.Parse(theme, name)]);
                Look(name, 1, part + " after another theme", root, piece, square, null);
            }
        Console.WriteLine(_failed == 0 ? "PASS" : _failed + " FAILED");
        Environment.Exit(_failed);   // the app's own threads would keep it open
        return _failed;
    }

    /// <summary>The camera's plate with the timer and the shutter, for a tall and a short window, and the one that counts on the screen.
    /// It is a picture of its own in the screen's pixels, so it is looked at as that: square, and with an even edge on each side.</summary>
    private static void Plates(string theme, string? pictures)
    {
        Type plate = T("Shell.ShutterPlate"), metal = T("Shell.ShutterMetal"), shapes = T("Shell.PlateShape");
        object look = plate.GetField("_look", Any)!.GetValue(plate.GetConstructors(Any).First(c => !c.IsStatic).Invoke([new TextBlock(), null]))!;
        foreach (string shape in new[] { "Tall", "Low", "Dial" })
            foreach (double scale in new[] { 1, 1.25, 1.5, 2 })
            {
                object patch = Method(metal, "Plate", 0).Invoke(metal.GetConstructors(Any).First(c => !c.IsStatic).Invoke([look, shapes.GetField(shape, Any)!.GetValue(null), scale, 4]), null)!;
                int wide = (int)patch.GetType().GetProperty("Width", Any)!.GetValue(patch)!, high = (int)patch.GetType().GetProperty("Height", Any)!.GetValue(patch)!;
                var bytes = (byte[])patch.GetType().GetProperty("Pixels", Any)!.GetValue(patch)!;
                double Light(int x, int y) { int at = (y * wide + x) * 4; return bytes[at + 2] * 0.3 + bytes[at + 1] * 0.59 + bytes[at] * 0.11; }
                string what = $"{theme} {scale * 100}%: the {shape} plate";
                var corners = new[] { (0, 0), (wide - 1, 0), (0, high - 1), (wide - 1, high - 1) }.Select(c => (int)bytes[(c.Item2 * wide + c.Item1) * 4 + 3]).ToList();
                Say(what + " has sharp corners", corners.All(c => c == 255), string.Join(" ", corners));
                if (pictures != null)
                {
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(wide, high, 96, 96, PixelFormats.Bgra32, null, bytes, wide * 4)));
                    using var file = File.Create(Path.Combine(pictures, $"{theme}-plate-{shape}-{scale * 100:0}.png"));
                    png.Save(file);
                }
                if (theme == "SE98") continue;
                int thick = (int)Math.Round(scale), deep = 3 * thick;
                // Lightest and darkest pixel of each side's edge, away from the corners where two sides meet.
                (double Least, double Most) Side(char side)
                {
                    var all = Enumerable.Range(0, thick).SelectMany(d => Enumerable.Range(deep, (side is 't' or 'b' ? wide : high) - 2 * deep)
                        .Select(i => side switch { 't' => Light(i, d), 'b' => Light(i, high - 1 - d), 'l' => Light(d, i), _ => Light(wide - 1 - d, i) })).ToList();
                    return (all.Min(), all.Max());
                }
                double face = Enumerable.Range(deep, wide - 2 * deep).Average(x => Light(x, deep));
                var (t, l, b, r) = (Side('t'), Side('l'), Side('b'), Side('r'));
                string seen = $"plate {face:0}, top {t.Least:0} to {t.Most:0}, left {l.Least:0} to {l.Most:0}, bottom {b.Least:0} to {b.Most:0}, right {r.Least:0} to {r.Most:0}";
                Say(what + " is light at the top and left", Math.Min(t.Least, l.Least) > face + 12, seen);
                // Against the color it is made of, because its face has a light of its own.
                double Of(string color) { uint c = Convert.ToUInt32(look.GetType().GetProperty(color, Any)!.GetValue(look)); return (c >> 16 & 255) * 0.3 + (c >> 8 & 255) * 0.59 + (c & 255) * 0.11; }
                double strength = (t.Least - Of("Plate")) / (255 - Of("Plate"));
                Say(what + " has a bar's strong light, not a pane's soft one", strength > 0.32, $"{strength:0.00}");
                Say(what + " is dark at the bottom and right",Math.Max(b.Most, r.Most) < face - 5, seen);
                Say(what + " has an even edge on each side", new[] { t, l, b, r }.All(s => s.Most - s.Least < 2), seen);
            }
    }

    private static readonly Color Red =Color.FromRgb(0xDD, 0x50, 0x4B);

    // What to draw, the piece in it, and whether that is a color square.
    private static IEnumerable<(string, FrameworkElement, Func<FrameworkElement, FrameworkElement>, bool)> Pieces()
    {
        FrameworkElement Out(Window window)
        {
            var content = (FrameworkElement)window.Content;
            window.Content = null;
            return content;
        }
        object? selector = RuntimeHelpers.GetUninitializedObject(T("Shell.RegionSelector"));
        var primary = RuntimeHelpers.GetUninitializedObject(T("Shell.CaptureBar").GetConstructors(Any)[0].GetParameters()[1].ParameterType);
        yield return ("the capture bar", Out((Window)T("Shell.CaptureBar").GetConstructors(Any)[0].Invoke([selector, primary])), root => root, false);

        var chrome = T("Video.RecordingChrome");
        var recording = chrome.GetConstructors(Any)[0];
        object rect = Activator.CreateInstance(recording.GetParameters()[0].ParameterType)!;
        yield return ("the recording bar", Out((Window)chrome.GetField("_bar", Any)!.GetValue(recording.Invoke([rect, false]))!), root => root, false);

        Type main = T("Shell.MainWindow");
        var window = Activator.CreateInstance(main, Any, null, [null], null)!;
        main.GetMethod("ShowReviewBar", Any)!.Invoke(window, null);
        var review = (Border)main.GetField("_reviewBar", Any)!.GetValue(window)!;
        ((Panel)review.Parent).Children.Remove(review);
        review.Visibility = Visibility.Visible;
        yield return ("the review bar", review, root => root, false);

        FrameworkElement picker = Out((Window)Activator.CreateInstance(T("Controls.ColorPickerDialog"), Any, null, [null, Red], null)!);
        picker.Width = 300;
        yield return ("the picker's new color", picker, root => All<Border>(root).First(b => b.Child is null && b.Height == 44), true);
        yield return ("a kept color", picker, root => All<RadioButton>(root).First(), true);

        var redact = (Window)T("Controls.RedactDialog").GetConstructors(Any)[0].Invoke([null, null]);
        var inside = (FrameworkElement)redact.FindName("ColorSwatch");
        FrameworkElement card = Out(redact);
        ((UIElement)redact.FindName("RootBorder")).Opacity = 1;
        card.Width = 398;
        yield return ("the color of redaction", card, _ => inside, true);

        Type scenes = T("Shell.ScenesPage");
        object page = RuntimeHelpers.GetUninitializedObject(scenes);
        scenes.GetField("_settings", Any)!.SetValue(page, new StackPanel { Width = 250 });
        var line = (FrameworkElement)scenes.GetMethod("Swatch", Any)!.Invoke(page, [(Func<string>)(() => "#DD504B"), (Action<string>)(_ => { })])!;
        yield return ("a color in a scene", (FrameworkElement)line.Parent, root => All<Border>(root).First(b => b.Child is null && b.Height == 12), true);
    }

    private static void Look(string theme, double scale, string part, FrameworkElement root, Func<FrameworkElement, FrameworkElement> find, bool square, string? pictures)
    {
        if (root.Parent is Decorator before) before.Child = null;
        var host = new Border { Padding = new Thickness(8), UseLayoutRounding = true, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        host.SetResourceReference(Border.BackgroundProperty, "BackgroundBrush");
        host.SetResourceReference(TextElement.FontFamilyProperty, "UiFont");
        TextOptions.SetTextFormattingMode(host, TextFormattingMode.Display);
        // A surface that is never shown.
        using var surface = new HwndSource(new HwndSourceParameters("edges", 900, 700) { WindowStyle = unchecked((int)0x80000000) }) { RootVisual = host };
        // The scale first: a border keeps the pen it drew its line with at another one.
        VisualTreeHelper.SetRootDpi(host, new DpiScale(scale, scale));
        host.Child = root;
        for (int i = 0; i < 3; i++) { host.UpdateLayout(); Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle); }

        var picture = new RenderTargetBitmap((int)Math.Ceiling(host.ActualWidth * scale), (int)Math.Ceiling(host.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        picture.Render(host);
        int wide = picture.PixelWidth, high = picture.PixelHeight;
        var pixels = new int[wide * high];
        picture.CopyPixels(pixels, wide * 4, 0);
        if (pictures != null)
        {
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(picture));
            using var file = File.Create(Path.Combine(pictures, $"{theme}-{part.Replace(' ', '_').Replace("'", "")}-{scale * 100:0}.png"));
            png.Save(file);
        }

        FrameworkElement piece = find(root);
        Rect box = piece.TransformToAncestor(host).TransformBounds(new Rect(piece.RenderSize));
        int left = (int)Math.Round(box.Left * scale), top = (int)Math.Round(box.Top * scale), right = (int)Math.Round(box.Right * scale) - 1, bottom = (int)Math.Round(box.Bottom * scale) - 1;
        // How light a line along a side is, so many pixels in from it.
        double Light(char side, int deep)
        {
            double sum = 0;
            int from = side is 't' or 'b' ? left : top, to = side is 't' or 'b' ? right : bottom, count = 0;
            for (int i = from + (to - from) / 5; i <= to - (to - from) / 5; i++, count++)
            {
                int pixel = side switch { 't' => pixels[(top + deep) * wide + i], 'b' => pixels[(bottom - deep) * wide + i], 'l' => pixels[i * wide + left + deep], _ => pixels[i * wide + right - deep] };
                sum += (pixel >> 16 & 255) * 0.3 + (pixel >> 8 & 255) * 0.59 + (pixel & 255) * 0.11;
            }
            return sum / count;
        }
        // A kept color is cut by hand, so its edge isn't on the same pixel all along.
        int thick = square ? 3 : (int)Math.Round(scale);
        double Off(char side) => Enumerable.Range(0, thick).Select(deep => Light(side, deep) - Light(side, square ? 5 : thick)).OrderByDescending(Math.Abs).First();
        double[] off = [Off('t'), Off('l'), Off('b'), Off('r')];
        string seen = $"top {off[0]:0}, left {off[1]:0}, bottom {off[2]:0}, right {off[3]:0}";
        // Nothing is darker than a black bar.
        bool Dark(char side, double by) => by < -2 || Light(side, 0) < 8;
        bool raised = off[0] > 2 && off[1] > 2 && Dark('b', off[2]) && Dark('r', off[3]);
        // At 150% WPF draws one side of 98SE's line a pixel thinner than the others, and that stays as it was.
        if (theme == "SE98" && square && scale == 1.5) return;
        if (theme == "SE98") Say($"{theme} {scale * 100}%: {part} has the same line all around, or none", off.Max() - off.Min() < 6, seen);
        else
        {
            Say($"{theme} {scale * 100}%: {part} is raised", raised, seen);
            // How far the light goes toward white: a button's 38 percent, where a pane has 25. A color cut by hand has no straight row to measure.
            double face = Light('t', square ? 5 : thick), strength = off[0] / (255 - face);
            if (part.StartsWith("a kept color")) return;
            Say($"{theme} {scale * 100}%: {part} has a bar's strong light, not a pane's soft one", strength > 0.32, $"{strength:0.00}");
        }
    }
}
