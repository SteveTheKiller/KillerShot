using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// What is typed on a picture has a color of its own, and the picture can be any color. Selected, black words on white and white
// words on black stay as readable as the theme's own text, 4.5 to 1.
internal static class SelectedText
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    [STAThread]
    private static int Main(string[] args)
    {
        string dll = Path.GetFullPath(args[0]), folder = Path.GetDirectoryName(dll)!;
        string? pictures = args.Length > 2 ? Directory.CreateDirectory(args[2]).FullName : null;
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
            Path.Combine(folder, new AssemblyName(e.Name).Name + ".dll") is var path && File.Exists(path) ? Assembly.LoadFrom(path) : null;
        var built = Assembly.LoadFrom(dll);
        Type T(string name) => built.GetTypes().Single(t => t.FullName == "KillerShot." + name);
        built.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", Any) != null).GetMethod("UseFolder", Any)!.Invoke(null, [Directory.CreateDirectory(args[1]).FullName]);
        foreach (var owner in new[] { typeof(Application), typeof(System.Windows.Navigation.BaseUriHelper) })
            owner.GetField("_resourceAssembly", Any)?.SetValue(null, built);
        var running = QuietApp.Create(T("App"));
        running.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        running.GetType().GetMethod("InitializeComponent")!.Invoke(running, null);
        T("Services.AppTheme").GetMethod("Configure", Any)!.Invoke(null, null);
        T("App").GetMethod("InitializeKit", Any)!.Invoke(null, null);
        Type theme = T("Services.Theme"), accent = T("Services.Accent"), manager = T("Services.ThemeManager");
        var load = manager.GetMethods(Any).First(m => m.Name == "LoadDict" && m.GetParameters().Length == 2);
        var accents = manager.GetMethod("SupportsAccents", Any)!;

        var wrong = new List<string>();
        int looked = 0;
        var window = new Window { Width = 360, Height = 120, WindowStyle = WindowStyle.None, ShowInTaskbar = false };
        window.Show();
        foreach (object look in Enum.GetValues(theme))
            foreach (object color in (bool)accents.Invoke(null, [look])! ? Enum.GetValues(accent).Cast<object>() : [Enum.GetValues(accent).GetValue(0)!])
            {
                load.Invoke(null, [look, color]);
                foreach (var (words, picture) in new[] { (Colors.Black, Colors.White), (Colors.White, Colors.Black) }) Look($"{look} {color}", words, picture);
            }
        window.Close();
        Console.WriteLine($"{looked} selections looked at, {wrong.Count} can't be read");
        foreach (string line in wrong) Console.WriteLine(line);
        Console.WriteLine(wrong.Count == 0 && looked > 0 ? "PASS" : "FAILED");
        return wrong.Count == 0 && looked > 0 ? 0 : 1;

        void Look(string look, Color words, Color picture)
        {
            byte[] bits = [.. Enumerable.Repeat(new[] { picture.B, picture.G, picture.R, (byte)255 }, 360 * 120).SelectMany(p => p)];
            var image = BitmapSource.Create(360, 120, 96, 96, PixelFormats.Bgra32, null, bits, 360 * 4);
            var canvas = (Canvas)Activator.CreateInstance(T("Editor.EditorCanvas"), true)!;
            void Set(string name, object value) => canvas.GetType().GetProperty(name, Any)!.SetValue(canvas, value);
            Set("Document", Activator.CreateInstance(T("Editor.EditorDocument"), image, null, null)!);
            Set("Color", words);
            Set("TextSize", 48.0);
            window.Content = canvas;
            Wait();
            canvas.GetType().GetMethod("BeginText", Any)!.Invoke(canvas, [new Point(20, 20), null, "HHHH"]);
            var box = canvas.Children.OfType<TextBox>().Single();
            box.Focus();
            box.SelectAll();
            Wait();
            var drawn = new RenderTargetBitmap(360, 120, 96, 96, PixelFormats.Pbgra32);
            drawn.Render(canvas);
            if (pictures != null)
            {
                var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(drawn) } };
                using var file = File.Create(Path.Combine(pictures, $"{look}-{(words == Colors.Black ? "black" : "white")}.png"));
                png.Save(file);
            }
            Rect first = box.GetRectFromCharacterIndex(0), last = box.GetRectFromCharacterIndex(4);
            var place = box.TransformToAncestor(canvas).TransformBounds(new Rect(first.TopLeft, last.BottomRight));
            var area = new Int32Rect((int)place.X + 2, (int)place.Y + 2, (int)place.Width - 4, (int)place.Height - 4);
            var seen = new byte[area.Width * area.Height * 4];
            drawn.CopyPixels(area, seen, area.Width * 4, 0);
            var colors = Enumerable.Range(0, seen.Length / 4).Select(i => Color.FromRgb(seen[i * 4 + 2], seen[i * 4 + 1], seen[i * 4]))
                .GroupBy(c => c).OrderByDescending(group => group.Count()).ToList();
            Color fill = colors[0].Key;
            // The letters are the most different color that isn't a stray pixel.
            double best = colors.Where(group => group.Count() >= 20).Max(group => Contrast(group.Key, fill));
            looked++;
            if (fill == picture) wrong.Add($"{look}: nothing is selected");
            else if (best < 4.5) wrong.Add($"{look}, {(words == Colors.Black ? "black on white" : "white on black")}: {best:0.00} to 1 on {fill}");
        }
    }

    private static void Wait() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

    private static double Contrast(Color a, Color b)
    {
        static double Light(Color c)
        {
            static double Part(byte v) { double x = v / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
            return 0.2126 * Part(c.R) + 0.7152 * Part(c.G) + 0.0722 * Part(c.B);
        }
        double one = Light(a), other = Light(b);
        return (Math.Max(one, other) + 0.05) / (Math.Min(one, other) + 0.05);
    }
}
