using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// What Windows has installed is what the text card's language list shows: Dutch and Thai too, each with its flag, its own name and
// its code, in the language menu's rows and columns. A pick is kept and closes the list.
internal static class RecognitionLanguages
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static readonly string[] Installed = ["th-TH", "nl-NL", "en-US", "de-DE", "el-GR", "zh-Hant-TW", "nb-NO", "pt-BR", "ar-SA", "ja", "fr-FR", "uk-UA"];
    private static int _failed;

    private static void Say(bool good, string what, string found)
    {
        Console.WriteLine((good ? "PASS: " : "FAIL: ") + what + ": " + found);
        if (!good) _failed++;
    }

    private static void Wait(int ms)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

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
        try { Go(args); }
        catch (Exception error) { Console.WriteLine("FAIL: " + error); _failed++; }
        Console.WriteLine(_failed == 0 ? "PASS" : "FAIL");
        Environment.Exit(_failed == 0 ? 0 : 1);
        return 0;
    }

    private static void Go(string[] args)
    {
        string dll = Path.GetFullPath(args[0]), folder = Path.GetDirectoryName(dll)!, own = Directory.CreateDirectory(args[1]).FullName;
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
            Path.Combine(folder, new AssemblyName(e.Name).Name + ".dll") is var path && File.Exists(path) ? Assembly.LoadFrom(path) : null;
        var app = Assembly.LoadFrom(dll);
        Type T(string name) => app.GetTypes().Single(t => t.FullName == "KillerShot." + name);
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", Any) != null).GetMethod("UseFolder", Any)!.Invoke(null, [own]);
        T("Services.CaptureLibrary").GetMethod("UseFolder", Any)!.Invoke(null, [Path.Combine(own, "library")]);
        foreach (var owner in new[] { typeof(Application), typeof(System.Windows.Navigation.BaseUriHelper) })
            owner.GetField("_resourceAssembly", Any)?.SetValue(null, app);
        var running = QuietApp.Create(T("App"));
        running.GetType().GetMethod("InitializeComponent")!.Invoke(running, null);
        running.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        T("Services.AppTheme").GetMethod("Configure", Any)!.Invoke(null, null);
        T("App").GetMethod("InitializeKit", Any)!.Invoke(null, null);
        Type main = T("Shell.MainWindow"), theme = T("Services.Theme");
        var apply = T("Services.ThemeManager").GetMethod("Apply", Any, [theme])!;
        apply.Invoke(null, [Enum.Parse(theme, "Dark")]);
        var window = (Window)Activator.CreateInstance(main, Any, null, [null], null)!;
        (window.Width, window.Height, window.Left, window.Top, window.WindowStartupLocation) = (1100, 760, 40, 40, WindowStartupLocation.Manual);
        // A folder of pictures of somebody's own is not for a test.
        var captures = T("Services.FolderCaptures");
        var use = captures.GetMethod("UseFolder", Any)!;
        use.Invoke(null, [Directory.CreateDirectory(Path.Combine(own, "Screenshots")).FullName, .. use.GetParameters().Skip(1).Select(p => p.DefaultValue)]);
        captures.GetProperty("RecordingsFolderOverride", Any)!.SetValue(null, Directory.CreateDirectory(Path.Combine(own, "Recordings")).FullName);
        main.GetProperty("InstalledRecognition", Any)!.SetValue(window,
            (Func<IReadOnlyList<(string Tag, string Name)>>)(() => [.. Installed.Select(tag => (tag, tag))]));
        window.Show();
        Wait(1500);
        main.GetMethod("ShowTextPanel", Any)!.Invoke(window, null);
        Wait(700);
        var combo = (ComboBox)main.GetField("_textLanguage", Any)!.GetValue(window)!;
        var picked = T("Services.TextRecognition").GetProperty("LanguageTag", Any)!;

        foreach (string look in new[] { "Dark", "SE98" })
        {
            apply.Invoke(null, [Enum.Parse(theme, look)]);
            Wait(500);
            main.GetMethod("ShowTextPanel", Any)!.Invoke(window, null);
            Wait(500);
            combo.IsDropDownOpen = true;
            Wait(700);
            var list = ((Popup)combo.Template.FindName("PART_Popup", combo)).Child;
            var rows = All<RadioButton>(list).ToList();
            string[] Words(RadioButton row) => [.. All<TextBlock>((DependencyObject)row.Content).Select(t => t.Text)];
            var said = rows.Select(Words).ToList();
            Say(said.Count == Installed.Length + 1 && Installed.All(tag => said.Any(w => w.Length == 2 && w[1] == tag)), look + ", every installed language has a row", said.Count + " rows");
            string Name(string tag) => said.FirstOrDefault(w => w.Length == 2 && w[1] == tag)?[0] ?? "none";
            foreach (var (tag, name) in new[] { ("nl-NL", "Nederlands"), ("th-TH", "ไทย"), ("en-US", "English"), ("de-DE", "Deutsch"), ("el-GR", "Ελληνικά"), ("nb-NO", "Norsk bokmål") })
                Say(Name(tag) == name, $"{look}, {tag} is called {name}", Name(tag));
            bool Flag(string tag) => rows.Any(r => Words(r) is [_, var code] && code == tag && All<Image>((DependencyObject)r.Content).Any());
            Say(Flag("nl-NL") && Flag("th-TH") && !Flag("el-GR"), look + ", a language of the app has its flag and another has none", $"{Flag("nl-NL")} {Flag("th-TH")} {Flag("el-GR")}");
            Say(rows.Count > 0 && rows.All(r => ReferenceEquals(r.Style, Application.Current.FindResource("LanguageRow"))), look + ", the rows are the language menu's", rows.Count + "");
            Say(rows.Count(r => r.IsChecked == true) == 1, look + ", one of them is picked", rows.Count(r => r.IsChecked == true) + "");
            if (args.Length > 2)
            {
                Directory.CreateDirectory(args[2]);
                var card = (FrameworkElement)list;
                var drawn = new RenderTargetBitmap((int)(card.ActualWidth + 60), (int)(card.ActualHeight + 60), 96, 96, PixelFormats.Pbgra32);
                drawn.Render(card);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(drawn));
                using var file = File.Create(Path.Combine(args[2], look + ".png"));
                png.Save(file);
            }
            string other = look == "Dark" ? "nl-NL" : "th-TH";
            if (rows.FirstOrDefault(r => Words(r) is [_, var code] && code == other) is { } row) row.IsChecked = true;
            Wait(300);
            Say(picked.GetValue(null) as string == other && !combo.IsDropDownOpen, $"{look}, a pick of {other} is kept and closes the list", $"{picked.GetValue(null)} open {combo.IsDropDownOpen}");
        }
        window.Hide();
    }
}
