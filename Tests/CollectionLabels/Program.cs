using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Each name stands on a marker stroke with a slight shadow, its letters read on it in every theme and accent, and it has as much
// room as before. A picked row is one piece in the selection's color, and its words stand on that. 98SE keeps its plain card.
internal static class CollectionLabels
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private const double CardWidth = 194, Room = 186;   // the name's room on the plain card
    private static readonly string[] Names = ["Bugs", "Client invoices and receipts 2026", "ใบแจ้งหนี้ลูกค้า", "لقطات الشاشة", "Rechnungen für Großkunden"];
    private static int _failed;
    private static Assembly _app = null!;

    private static void Say(string what, bool ok, string detail = "")
    {
        Console.WriteLine((ok ? "PASS: " : "FAIL: ") + what + (detail.Length > 0 ? ": " + detail : ""));
        if (!ok) _failed++;
    }

    private static Type T(string name) => _app.GetTypes().Single(t => t.FullName == "KillerShot." + name);
    private static X Field<X>(object on, string name) => (X)on.GetType().GetField(name, Any)!.GetValue(on)!;
    private static double Light(Color c)
    {
        static double L(byte v) { double x = v / 255.0; return x <= .04045 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4); }
        return .2126 * L(c.R) + .7152 * L(c.G) + .0722 * L(c.B);
    }
    private static double Contrast(Color a, Color b) => (Math.Max(Light(a), Light(b)) + .05) / (Math.Min(Light(a), Light(b)) + .05);
    private static Color Of(Brush? brush) => brush is SolidColorBrush s ? s.Color : brush is GradientBrush g ? g.GradientStops[0].Color : Colors.Transparent;

    private static byte[] Pixels(Visual visual, int w, int h)
    {
        var picture = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        picture.Render(visual);
        var bytes = new byte[w * h * 4];
        picture.CopyPixels(bytes, w * 4, 0);
        return bytes;
    }

    private static (Grid Host, FrameworkElement Preview) Card(string name, bool picked)
    {
        var item = T("Services.CaptureItem");
        object choice = Activator.CreateInstance(T("Shell.CollectionChoice"), Any, null, ["c" + name.Length, name, Array.CreateInstance(item, 0), 4, "pile", null, null], null)!;
        var preview = (FrameworkElement)Activator.CreateInstance(T("Shell.CollectionPreview"))!;
        var row = new ListBoxItem { Content = preview, IsSelected = picked, HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(18, 20, 18, 0) };
        // The app's own row, which gives a picked one its piece and its letters.
        if (picked) { row.Style = (Style)T("Shell.CollectionBrowser").GetMethod("RowStyle", Any)!.Invoke(null, null)!; row.Margin = new Thickness(13, 15, 13, 0); }
        else row.Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ListBoxItem'><ContentPresenter/></ControlTemplate>");
        preview.DataContext = choice;
        var host = new Grid { Width = 230, Height = 90 };
        host.Children.Add(row);
        host.Measure(new Size(230, 90));
        host.Arrange(new Rect(0, 0, 230, 90));
        host.UpdateLayout();
        return (host, preview);
    }

    [STAThread]
    private static int Main(string[] args)
    {
        string dll = Path.GetFullPath(args[0]), folder = Path.GetDirectoryName(dll)!;
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
            Path.Combine(folder, new AssemblyName(e.Name).Name + ".dll") is var path && File.Exists(path) ? Assembly.LoadFrom(path) : null;
        _app = Assembly.LoadFrom(dll);
        _app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", Any) != null).GetMethod("UseFolder", Any)!.Invoke(null, [Directory.CreateDirectory(args[1]).FullName]);
        // Its resources only: QuietApp takes the startup away, so there is no startup, no tray and no window.
        // The app's addresses start at the program that runs, which is this one.
        foreach (var owner in new[] { typeof(Application), typeof(System.Windows.Navigation.BaseUriHelper) })
            owner.GetField("_resourceAssembly", Any)?.SetValue(null, _app);
        var running = QuietApp.Create(T("App"));
        running.GetType().GetMethod("InitializeComponent")!.Invoke(running, null);
        T("Services.AppTheme").GetMethod("Configure", Any)!.Invoke(null, null);
        T("App").GetMethod("InitializeKit", Any)!.Invoke(null, null);
        Type themes = T("Services.ThemeManager"), theme = T("Services.Theme"), accent = T("Services.Accent");
        var load = themes.GetMethod("LoadDict", Any)!;
        var apply = themes.GetMethod("Apply", Any, [theme])!;

        double worst = 99;
        string where = "", off = "", plain = "", shadows = "", trimmed = "", wide = "", own = "";
        foreach (object each in Enum.GetValues(theme))
        {
            apply.Invoke(null, [each]);
            foreach (object color in Enum.GetValues(accent))
            {
                load.Invoke(null, [each, color]);
                foreach (bool picked in new[] { false, true })
                    foreach (string name in Names)
                        Look(each.ToString() == "SE98", $"{each} {color}{(picked ? " picked" : "")} {name}", name, picked);
            }
        }
        Say("every name and count stands on its stroke, letter for letter", off == "", off);
        Say("a picked row has no stroke, and its words are the selection's", own == "", own);
        Say("the letters read on it", worst is >= 4.5 and < 99, $"lowest {worst:0.0}, {where}");
        Say("the stroke has the shadow, and nothing else does", shadows == "", shadows);
        Say("no card is left behind it, and 98SE keeps its own", plain == "", plain);
        Say("a name has the room it had", trimmed == "", trimmed);
        Say("the stroke's ends stay in the row", wide == "", wide);
        Console.WriteLine(_failed == 0 ? "PASS" : _failed + " FAILED");
        return _failed;

        void Look(bool classic, string at, string name, bool picked)
        {
            var (host, preview) = Card(name, picked);
            var label = Field<Border>(preview, "_label");
            var words = Field<TextBlock>(preview, "_name");
            var count = Field<TextBlock>(preview, "_count");
            var stroke = ((Panel)label.Child).Children.OfType<FrameworkElement>().FirstOrDefault(c => c.GetType().Name == "LabelStroke");
            bool drawn = stroke is { Visibility: Visibility.Visible };
            if (classic) { if (drawn || Of(label.Background).A == 0) plain = at; return; }
            if (!drawn) { off = at + ", no stroke"; return; }
            if (Of(label.Background).A != 0) plain = at + ", a card behind the stroke";
            if (picked)
            {
                if (stroke!.Effect != null || label.Effect != null) shadows = at;
                var light = Of(Application.Current.FindResource("SelectionFg") as Brush);
                if (Of(words.Foreground) != light || Of(count.Foreground) != light) own = at + ", other letters";
                words.Opacity = count.Opacity = 0;
                host.UpdateLayout();
                // Only the row's own piece is left, which the stroke alone would add to.
                var with = Pixels(host, 230, 90);
                stroke.Opacity = 0;
                host.UpdateLayout();
                var without = Pixels(host, 230, 90);
                if (!with.SequenceEqual(without)) own = at + ", a stroke";
                // Over photos the row's own color is under the words, and they read on it.
                stroke.Opacity = 1;
                stroke.GetType().GetProperty("OverPhotos", Any)!.SetValue(stroke, true);
                host.UpdateLayout();
                if (Pixels(host, 230, 90).SequenceEqual(without)) own = at + ", nothing over its photos";
                var under = (Color)stroke.GetType().GetProperty("Color", Any)!.GetValue(stroke)!;
                if (Contrast(light, under) is var read && read < worst) (worst, where) = (read, at);
                return;
            }
            if (stroke!.Effect == null || label.Effect != null) shadows = at;
            var ink = (Color)stroke.GetType().GetProperty("Color", Any)!.GetValue(stroke)!;
            foreach (var text in new[] { words, count })
                if (Contrast(Of(text.Foreground), ink) is var c && c < worst) (worst, where) = (c, at);

            // Without its shadow and its letters, every point under the words is ink.
            stroke.Effect = null;
            words.Opacity = count.Opacity = 0;
            host.UpdateLayout();
            var p = Pixels(host, 230, 90);
            byte Seen(int x, int y) => p[(y * 230 + x) * 4 + 3];
            foreach (var text in new[] { words, count })
            {
                var corner = text.TranslatePoint(new Point(), host);
                for (int y = (int)corner.Y + 2; y < corner.Y + text.ActualHeight - 2; y++)
                    for (int x = (int)corner.X; x < corner.X + Math.Min(text.DesiredSize.Width, text.ActualWidth); x++)
                        if (Seen(x, y) != 255) off = $"{at}, {x},{y}";
            }
            // The row's own padding is 5 on each side.
            for (int y = 0; y < 90; y++)
                for (int x = 0; x < 230; x++)
                    if (Seen(x, y) > 8 && (x < 13 || x > 18 + CardWidth + 4)) wide = $"{at}, {x},{y}";
            words.Opacity = count.Opacity = 1;
            words.Text = new string('i', 300);
            host.UpdateLayout();
            if (words.ActualWidth < Room) trimmed = $"{at}, {words.ActualWidth}";
        }
    }
}
