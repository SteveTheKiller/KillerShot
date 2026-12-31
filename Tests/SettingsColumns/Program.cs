using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// App Settings has two columns that end about level, with a clear gap between them, and every word in it can be read.
internal static class SettingsColumns
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private const double Gap = 32, Row = 30;
    private static int _failed;
    private static Assembly _app = null!;

    private static void Say(string what, SortedSet<string> bad)
    {
        Console.WriteLine((bad.Count == 0 ? "PASS: " : "FAIL: ") + what + (bad.Count > 0 ? $" ({bad.Count}): " + string.Join(", ", bad.Take(12)) : ""));
        if (bad.Count > 0) _failed++;
    }

    private static Type T(string name) => _app.GetTypes().Single(t => t.FullName == "KillerShot." + name);
    private static IEnumerable<X> All<X>(DependencyObject from) where X : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if (child is X found) yield return found;
            foreach (var deeper in All<X>(child)) yield return deeper;
        }
    }

    /// <summary>The width a piece of text wants on one line.</summary>
    private static double Wanted(TextBlock words, Canvas beside, string part)
    {
        var free = new TextBlock { Text = part, FontFamily = words.FontFamily, FontSize = words.FontSize, FontWeight = words.FontWeight, FlowDirection = words.FlowDirection };
        TextOptions.SetTextFormattingMode(free, TextOptions.GetTextFormattingMode(words));
        beside.Children.Add(free);
        free.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double width = free.DesiredSize.Width;
        beside.Children.Remove(free);
        return width;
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
        foreach (var owner in new[] { typeof(Application), typeof(System.Windows.Navigation.BaseUriHelper) })
            owner.GetField("_resourceAssembly", Any)?.SetValue(null, _app);
        var running = QuietApp.Create(T("App"));
        running.GetType().GetMethod("InitializeComponent")!.Invoke(running, null);
        T("Services.AppTheme").GetMethod("Configure", Any)!.Invoke(null, null);
        T("App").GetMethod("InitializeKit", Any)!.Invoke(null, null);
        Type theme = T("Services.Theme"), locale = T("Services.Locale"), dialog = T("Controls.AppSettingsDialog");
        var apply = T("Services.ThemeManager").GetMethod("Apply", Any, [theme])!;
        var speak = T("Services.LocaleManager").GetMethod("Apply", Any, [locale])!;
        var direction = T("Services.LayoutDirection").GetProperty("Current", Any)!;

        SortedSet<string> near = [], uneven = [], cut = [];
        int looked = 0;
        foreach (object each in Enum.GetValues(theme))
        {
            apply.Invoke(null, [each]);
            foreach (object language in Enum.GetValues(locale))
            {
                speak.Invoke(null, [language]);
                foreach (double scale in new[] { 1.0, 1.25 }) Look(each.ToString()!, language.ToString()!, scale);
            }
        }
        Say($"the columns are {Gap} apart or more", near);
        Say("both columns end within a row of each other in English", uneven);
        Say("no word is cut off", cut);
        Console.WriteLine($"{looked} settings windows looked at");
        Console.WriteLine(_failed == 0 ? "PASS" : _failed + " FAILED");
        return _failed;

        void Look(string colors, string language, double scale)
        {
            var window = (Window)Activator.CreateInstance(dialog, Any, null, [new Window()], null)!;
            FrameworkElement Named(string name) => (FrameworkElement)dialog.GetField(name, Any)!.GetValue(window)!;
            var mode = (ComboBox)Named("RenderModeBox");
            mode.SelectedIndex = 0;
            var card = (FrameworkElement)window.Content;
            card.Opacity = 1;
            window.Content = null;
            var beside = new Canvas();
            var host = new Grid { Width = window.Width, UseLayoutRounding = true, FlowDirection = (FlowDirection)direction.GetValue(null)! };
            host.Resources = window.Resources;
            TextOptions.SetTextFormattingMode(host, TextFormattingMode.Display);
            // The app gives every window its interface font as the window loads (App.xaml.cs), which none does here.
            host.SetResourceReference(System.Windows.Documents.TextElement.FontFamilyProperty, "UiFont");
            System.Windows.Documents.TextElement.SetFontSize(host, window.FontSize);
            host.Children.Add(card);
            host.Children.Add(beside);
            VisualTreeHelper.SetRootDpi(host, new DpiScale(scale, scale));
            host.Measure(new Size(window.Width, double.PositiveInfinity));
            host.Arrange(new Rect(host.DesiredSize));
            host.UpdateLayout();
            looked++;

            var close = Named("CloseButton");
            var columns = All<Grid>(host).First(g => g.ColumnDefinitions.Count == 3 && close.IsDescendantOf(g) && mode.IsDescendantOf(g));
            Rect In(FrameworkElement part) => part.TransformToAncestor(columns).TransformBounds(new Rect(part.RenderSize));
            double middle = columns.ColumnDefinitions[0].ActualWidth;
            var words = All<TextBlock>(columns).Where(t => t.IsVisible || t.ActualHeight > 0).Where(t => t.Text.Length > 1).ToList();
            var parts = words.Where(t => !t.IsDescendantOf(mode) && !t.IsDescendantOf(close)).Append<FrameworkElement>(mode).Append(close).ToList();
            var left = parts.Where(p => In(p).Left < middle).ToList();
            var right = parts.Except(left).ToList();
            // What is lit under the pointer or drawn: the words and the list on the left, the boxes in front of the words on the right.
            double edge = All<CheckBox>(columns).Where(b => In(b).Left >= middle).Min(b => In(b).Left);
            double gap = Math.Min(edge, right.Min(p => In(p).Left)) - left.Max(p => In(p).Right);
            if (gap < Gap - 0.5) near.Add($"{language} {gap:0.#}");

            // Close stands at the foot of its column, so the hole over it is what an uneven column shows.
            double hole = In(close).Top - right.Where(p => p != close).Max(p => In(p).Bottom), below = columns.ActualHeight - left.Max(p => In(p).Bottom);
            if (language == "EnUS" && (hole > Row || below > Row)) uneven.Add($"{colors} {scale * 100:0}% over Close {hole:0}, under the left {below:0}");

            foreach (var text in words)
            {
                double room = text.ActualWidth + 1 / scale;
                if (text.IsDescendantOf(mode)) room = In(mode).Width - 24;   // the arrow's room
                if (text.TextWrapping == TextWrapping.NoWrap ? Wanted(text, beside, text.Text) > room : text.Text.Split(' ', '\u200B', '\n').Any(w => Wanted(text, beside, w) > room))
                    if (!text.Text.Any(c => c >= 0x0E00 && c < 0x0E80 || c > 0x2E80)) cut.Add($"{language} {text.Text}");   // Thai, Chinese and Japanese break inside a run
            }

            if (!args.Skip(3).Contains($"{colors}-{language}")) return;
            Console.WriteLine($"{colors} {language} {scale * 100:0}%: gap {gap:0.#}, over Close {hole:0.#}, under the left {below:0.#}, {host.ActualWidth:0}x{host.ActualHeight:0}");
            var picture = new RenderTargetBitmap((int)Math.Ceiling(host.ActualWidth * scale), (int)Math.Ceiling(host.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            picture.Render(host);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(picture));
            using var file = File.Create(Path.Combine(Directory.CreateDirectory(args[2]).FullName, $"{colors}-{language}-{scale * 100:0}.png"));
            png.Save(file);
        }
    }
}
