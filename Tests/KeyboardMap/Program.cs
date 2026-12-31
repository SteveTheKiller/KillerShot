using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// What the keys of the F1 map say, on every layer and in every language.
internal static class KeyboardMap
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static readonly string[] Layers = ["BASE", "CTRL", "CTRL+SHIFT", "SHIFT", "ALT", "ALT+SHIFT", "CTRL+ALT"];
    private static int _failed;
    private static Assembly _app = null!;

    private static void Say(string what, bool good, string detail = "")
    {
        Console.WriteLine((good ? "PASS: " : "FAIL: ") + what + (detail.Length > 0 ? ": " + detail : ""));
        if (!good) _failed++;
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

    // A key with a shortcut: what is printed on it, the words on its stroke, and what a screen reader says.
    private sealed record Key(string Print, TextBlock Words, string Said, double Wide);

    [STAThread]
    private static int Main(string[] args)
    {
        string dll = Path.GetFullPath(args[0]), folder = Path.GetDirectoryName(dll)!;
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
            Path.Combine(folder, new AssemblyName(e.Name).Name + ".dll") is var path && File.Exists(path) ? Assembly.LoadFrom(path) : null;
        _app = Assembly.LoadFrom(dll);
        string own = Directory.CreateDirectory(args[1]).FullName;
        _app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", Any) != null).GetMethod("UseFolder", Any)!.Invoke(null, [own]);
        T("Services.CaptureLibrary").GetMethod("UseFolder", Any)!.Invoke(null, [Path.Combine(own, "library")]);
        // Its resources only: QuietApp takes the startup away, so there is no startup, no tray and no window.
        foreach (var owner in new[] { typeof(Application), typeof(System.Windows.Navigation.BaseUriHelper) })
            owner.GetField("_resourceAssembly", Any)?.SetValue(null, _app);
        var running = QuietApp.Create(T("App"));
        running.GetType().GetMethod("InitializeComponent")!.Invoke(running, null);
        T("Services.AppTheme").GetMethod("Configure", Any)!.Invoke(null, null);
        T("App").GetMethod("InitializeKit", Any)!.Invoke(null, null);
        Type theme = T("Services.Theme"), locale = T("Services.Locale"), main = T("Shell.MainWindow"), paper = T("Controls.PaperKey");
        var apply = T("Services.ThemeManager").GetMethod("Apply", Any, [theme])!;
        var speak = T("Services.LocaleManager").GetMethod("Apply", Any, [locale])!;
        void Wear(string name) => apply.Invoke(null, [Enum.Parse(theme, name)]);
        void Talk(string name) => speak.Invoke(null, [Enum.Parse(locale, name)]);
        // A card outside a window isn't told of a later theme or language, so a picture has its own from the start, and a run draws one.
        string[] wanted = args.Length > 3 ? args[3].Split('-') : ["Dark", "EnUS"];
        Wear(wanted[0]);
        Talk(wanted[1]);

        // WPF reads which screen scales the program knows with its first window handle. This one has no size and is never shown.
        using var handle = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("scales", 0, 0) { WindowStyle = unchecked((int)0x80000000) });
        // The card is taken out of a window that is never shown, and laid out by itself.
        var window = (Window)Activator.CreateInstance(main, Any, null, [null], null)!;
        var overlay = (Grid)window.FindName("ShortcutsOverlay");
        ((Panel)overlay.Parent).Children.Remove(overlay);
        var host = new Grid { Width = 1240, Height = 760, UseLayoutRounding = true, Resources = window.Resources, Children = { overlay } };
        host.SetResourceReference(Panel.BackgroundProperty, "BackgroundBrush");
        host.SetResourceReference(TextElement.FontFamilyProperty, "UiFont");
        TextOptions.SetTextFormattingMode(host, TextFormattingMode.Display);
        // As F1 opens it.
        main.GetMethod("ToggleShortcutsOverlay", Any)!.Invoke(window, null);
        overlay.BeginAnimation(UIElement.OpacityProperty, null);
        overlay.Opacity = 1;
        var rows = (StackPanel)window.FindName("KsMapRows");
        var texts = main.GetMethod("TestMapTexts", Any)!;
        void Show(bool map) { main.GetMethod("ApplyShortcutView", Any)!.Invoke(window, [map, false, false]); Settle(); }
        void Settle()
        {
            // The language's own, since a window that is never shown isn't given one.
            host.FlowDirection = (FlowDirection)T("Services.LayoutDirection").GetProperty("Current", Any)!.GetValue(null)!;
            host.Measure(new Size(host.Width, host.Height));
            host.Arrange(new Rect(0, 0, host.Width, host.Height));
            host.UpdateLayout();
        }
        void Layer(string name) { texts.Invoke(window, [name]); Settle(); }
        bool IsPaper(DependencyObject one) => paper.IsInstanceOfType(one);
        List<Key> Lit() => All<Border>(rows).Where(b => IsPaper(b) && b.Focusable)
            .Select(b => (Border: b, Texts: All<TextBlock>(b).ToList())).Select(b => new Key(b.Texts[0].Text, b.Texts[1], AutomationProperties.GetName(b.Border), b.Border.ActualWidth)).ToList();

        if (args.Length > 3)
        {
            Show(wanted[2] != "list");
            if (wanted[2] != "list") Layer(wanted[2]);
            var picture = new RenderTargetBitmap((int)(host.Width * 1.5), (int)(host.Height * 1.5), 144, 144, PixelFormats.Pbgra32);
            picture.Render(host);
            var file = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
            using var to = File.Create(Path.Combine(Directory.CreateDirectory(args[2]).FullName, args[3].Replace('+', '_') + ".png"));
            file.Save(to);
            return 0;
        }

        // ---- the names ----
        Show(true);
        string On(string layer, string print) { Layer(layer); return Lit().First(k => k.Print == print).Words.Text; }
        foreach (var (layer, print, words) in new[]
        {
            ("BASE", "1", "Scene 1"), ("BASE", "9", "Scene 9"), ("BASE", "V", "Select"), ("BASE", "F10", "Virtual camera"), ("BASE", "Esc", "Close"), ("BASE", "F2", "Edit text"),
            ("CTRL", "T", "New tab"), ("CTRL", "1", "100%"), ("CTRL", "]", "Layer up"), ("CTRL", "[", "Layer down"), ("CTRL", "E", "Explorer"), ("CTRL", "M", "Margin / Move to"),
            ("CTRL+SHIFT", "1", "Small icons"), ("CTRL+SHIFT", "6", "Text only"), ("CTRL+SHIFT", "0", "Reset"), ("SHIFT", "Enter", "New line"),
            ("ALT", "7", "Region 7"), ("ALT+SHIFT", "J", "Language"), ("CTRL+ALT", ",", "Capture settings"),
            ("ALT+SHIFT", "K", "Theme"), ("ALT+SHIFT", "Q", "Read QR code"), ("CTRL", "Q", "Exit"), ("SHIFT", "F12", "Release notes"), ("CTRL", "Tab", "Next tab"),
            ("CTRL+SHIFT", "Tab", "Previous tab"), ("CTRL+SHIFT", "I", "Read a region"), ("CTRL+SHIFT", "T", "Read a region"),
        })
            Say($"{layer} {print} says {words}", On(layer, print) is var said && (said == words || said.StartsWith(words + " / ")), said);

        // Both keys of a pair are down on a layer, or neither.
        var held = main.GetMethod("Held", Any)!;
        foreach (string layer in new[] { "BASE", "CTRL", "CTRL+SHIFT", "SHIFT", "ALT", "ALT+SHIFT", "CTRL+ALT" })
        {
            Layer(layer);
            string down = string.Join(" ", new[] { "Ctrl", "RCtrl", "Shift", "RShift", "Alt", "RAlt" }.Where(id => (bool)held.Invoke(window, [id])!));
            string both = layer == "BASE" ? "" : string.Join(" ", layer.Split('+').Select(m => m[0] + m[1..].ToLowerInvariant()).Select(m => $"{m} R{m}"));
            Say($"on {layer} both keys of each pair are down", string.Join(" ", down.Split(' ').Order()) == string.Join(" ", both.Split(' ').Order()), down);
        }

        // A word too wide for a key gives way to a shorter one, and one that fits stays.
        Talk("De");
        Show(true);
        foreach (var (layer, print, words) in new[] { ("CTRL", ",", "Optionen"), ("BASE", "C", "Zuschnitt"), ("BASE", "V", "Auswählen") })
            Say($"in German {layer} {print} says {words}", On(layer, print) == words, On(layer, print));

        // ---- every language ----
        int looked = 0;
        var scales = new SortedSet<double>();
        var small = new List<string>(); var broken = new List<string>(); var missing = new List<string>(); var mute = new List<string>(); var odd = new List<string>();
        foreach (string language in Enum.GetNames(locale))
        {
            Talk(language);
            Show(true);
            string narrow = (string)Application.Current.FindResource("Str_Key_Narrow");
            foreach (string pair in narrow == "-" ? [] : narrow.Split(';'))
                if (pair.Split('=') is not [var usual, var word] || Application.Current.TryFindResource(usual.Trim()) is not string whole || word.Trim().Length == 0 || word.Trim() == whole)
                    odd.Add($"{language} {pair.Trim()}");
            var bare = new List<string>();
            foreach (string layer in Layers)
            {
                Layer(layer);
                foreach (var key in Lit())
                {
                    looked++;
                    string at = $"{language} {layer} {key.Print} \"{key.Words.Text}\"";
                    if (key.Said.Trim().Length == 0 || key.Said.Contains("Str_")) mute.Add(at);
                    if (key.Words.Text.Trim().Length == 0) { bare.Add($"{layer} {key.Print}"); continue; }
                    if (key.Words.Text.Contains("Str_") || key.Words.Text.Contains("{0}")) missing.Add(at);
                    if (key.Words.FontSize < 9) small.Add(at + " " + key.Words.FontSize);
                }
                // A screen's scale puts every margin on whole pixels, which can take room from the words.
                foreach (double scale in new[] { 1, 1.25, 1.5, 1.75 })
                {
                    // The card and the window it came from, which the keys ask, are on the same screen.
                    foreach (var root in new Visual[] { host, window }) VisualTreeHelper.SetRootDpi(root, new DpiScale(scale, scale));
                    Layer(layer);
                    scales.Add(VisualTreeHelper.GetDpi(Lit()[0].Words).DpiScaleX);
                    foreach (var key in Lit().Where(k => k.Words.Text.Trim().Length > 0))
                    {
                        var lines = Lines(key.Words);
                        if (lines.Count > 2 || lines.Zip(lines.Skip(1)).Any(p => Spaced(p.First) && Spaced(p.Second[..1]))) broken.Add($"{scale * 100}% {language} {layer} {string.Join('|', lines)}");
                    }
                }
                foreach (var root in new Visual[] { host, window }) VisualTreeHelper.SetRootDpi(root, new DpiScale(1, 1));
            }
            Console.WriteLine($"  {language}: {bare.Count} keys with the stroke alone{(bare.Count > 0 ? ": " + string.Join(", ", bare) : "")}");
            if (language == "EnUS") Say("in English every key has its words", bare.Count == 0, string.Join(", ", bare));
        }
        Say("the keys were on screens of four scales", scales.Count == 4, string.Join(", ", scales));
        Say($"every name is in its language ({looked} keys)", missing.Count == 0, string.Join(", ", missing.Take(20)));
        Say("every short word is for a name of the app, and another word", odd.Count == 0, string.Join(", ", odd.Take(20)));
        Say("no words are smaller than 9", small.Count == 0, string.Join(", ", small.Take(20)));
        Say("no word is broken, and none has three lines", broken.Count == 0, string.Join(", ", broken.Take(20)));
        Say("a screen reader gets the whole action of every key", mute.Count == 0, string.Join(", ", mute.Take(20)));

        // ---- the list, the switch and 98SE ----
        Talk("EnUS");
        Show(false);
        var list = (Panel)window.FindName("KsListHost");
        var pieces = All<Border>(list).Where(IsPaper).ToList();
        Say("the list has its keys as pieces", pieces.Count > 60, pieces.Count.ToString());
        Say("and two ways with a slash between them", pieces.Any(p => string.Join(' ', All<TextBlock>(p).Select(t => t.Text)) == "Ctrl ] / Ctrl ["));
        var plain = (Button)window.FindName("KsViewList");
        var choices = All<RadioButton>(host).Where(r => r.GroupName == "KsView").ToList();
        Say("list or keyboard is a switch", choices.Count == 2 && choices[0].IsChecked == true && plain.Visibility != Visibility.Visible);
        choices[1].IsChecked = true;   // as a screen reader picks it, without a click
        Say("and picking the keyboard shows it", Shown((DependencyObject)window.FindName("KsMapHost")) && !Shown(list));

        Show(true);
        Layer("BASE");
        Brush Ink() => Lit().First(k => k.Print == "1").Words.Foreground;
        int before = Lit().Count;
        Wear("SE98");
        Settle();
        Say("98SE has plain keys as soon as it is on", !All<Border>(rows).Any(IsPaper) && All<Border>(rows).Count(b => b.Focusable && b.Height == 44) == before);
        Say("no colors over them", ((UIElement)window.FindName("KsGroupsHost")).Visibility == Visibility.Collapsed);
        Say("and its two buttons", plain.Visibility == Visibility.Visible && choices.All(c => !Shown(c)));
        Wear("Light");
        Settle();
        Say("another theme cuts them from paper again", Lit().Count == before && Ink() != null && choices.All(Shown));

        Console.WriteLine(_failed == 0 ? "PASS" : _failed + " FAILED");
        return _failed;

        // Nothing here has a window, where IsVisible is always false.
        static bool Shown(DependencyObject? one)
        {
            for (; one != null; one = VisualTreeHelper.GetParent(one)) if (one is UIElement { Visibility: not Visibility.Visible }) return false;
            return true;
        }
        static List<string> Lines(TextBlock text)
        {
            var lines = new List<string>();
            for (var at = text.ContentStart.GetInsertionPosition(LogicalDirection.Forward); at != null;)
            {
                var next = at.GetLineStartPosition(1, out int moved);
                lines.Add(new TextRange(at, moved == 1 ? next : text.ContentEnd).Text);
                at = moved == 1 ? next : null;
            }
            return lines;
        }
        // Ends in a letter of a script with spaces between its words. Thai, Chinese, Japanese and Korean lines end anywhere.
        static bool Spaced(string line) => line.Length > 0 && line[^1] is var sign && (sign is '\u200C' or '\u200D' || char.IsLetter(sign) && (int)sign is < 0x0E00 or >= 0x1E00 and < 0x2E80);
    }
}
