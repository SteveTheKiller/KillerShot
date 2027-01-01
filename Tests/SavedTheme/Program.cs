using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

internal static class SavedTheme
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static int _failed;
    private static Assembly _app = null!;

    private static void Say(string what, string wrong)
    {
        Console.WriteLine((wrong.Length == 0 ? "PASS: " : "FAIL: ") + what + (wrong.Length > 0 ? ": " + wrong : ""));
        if (wrong.Length > 0) _failed++;
    }

    private static Type T(string name) => _app.GetTypes().Single(t => t.FullName == "KillerShot." + name);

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
        foreach (var owner in new[] { typeof(Application), typeof(System.Windows.Navigation.BaseUriHelper) })
            owner.GetField("_resourceAssembly", Any)?.SetValue(null, _app);
        var app = QuietApp.Create(T("App"));
        app.GetType().GetMethod("InitializeComponent")!.Invoke(app, null);
        T("Services.AppTheme").GetMethod("Configure", Any)!.Invoke(null, null);

        Type theme = T("Services.Theme"), accent = T("Services.Accent"), manager = T("Services.ThemeManager");
        var get = (Func<string, string?>)manager.GetProperty("GetSetting", Any)!.GetValue(null)!;
        var set = (Action<string, string>)manager.GetProperty("SetSetting", Any)!.GetValue(null)!;
        void Start() => manager.GetMethod("Initialize", Any)!.Invoke(null, null);
        void Pick(string name) => manager.GetMethod("Apply", Any, [theme])!.Invoke(null, [Enum.Parse(theme, name)]);
        string Brush(string key) => app.TryFindResource(key) is SolidColorBrush b ? $"#{b.Color.R:x2}{b.Color.G:x2}{b.Color.B:x2}" : "none";

        // What KillerShot 2.0.2 had.
        foreach (var (old, color, window, surface, pane, line) in new[]
        {
            ("Blood", "Red", "#240c0d", "#2c1012", "#4c2328", "#e8485a"),
            ("Greed", "Green", "#002115", "#002e1c", "#00462d", "#3fbf6f"),
            ("Cyanotic", "Blue", "#001a28", "#00263a", "#003a5a", "#3aa0d8"),
        })
        {
            string Off(string name, string tone)
            {
                object current = manager.GetProperty("Current", Any)!.GetValue(null)!;
                if (current.ToString() != name) return "the theme is " + current;
                string has = manager.GetMethod("AccentChoiceFor", Any)!.Invoke(null, [current])!.ToString()!;
                if (has != tone) return "the color is " + has;
                string shown = string.Join(" ", new[] { "BackgroundBrush", "SurfaceBrush", "PaneBrush", "HeaderLineBrush" }.Select(Brush)), was = $"{window} {surface} {pane} {line}";
                return tone != color || name != "Bruised" || shown == was ? "" : $"it has {shown}, was {was}";
            }
            void Save() { set("Theme", old); set("BruisedAccent", "Teal"); set("DarkAccent", "Orange"); }

            Save();
            Start();
            Say($"{old} opens in its own colors", Off("Bruised", color));
            Start();
            Say($"{old} opens in them again", Off("Bruised", color));
            Say($"{old} stays saved until something is picked", get("Theme") == old ? "" : "saved is " + get("Theme"));

            try
            {
                Pick("Dark");
                Say($"{old}: Dark keeps its own color", Off("Dark", "Orange"));
                Pick("Bruised");
                Say($"{old}: and back to Bruised", Off("Bruised", color));
                Start();
                Say($"{old}: and after the next start", Off("Bruised", color));

                Save();
                Start();
                manager.GetMethod("ApplyAccent", Any, [theme, accent])!.Invoke(null, [Enum.Parse(theme, "Bruised"), Enum.Parse(accent, "Purple")]);
                Start();
                Say($"{old}: another color is still there after a start", Off("Bruised", "Purple"));
            }
            catch (ArgumentException none) { Say($"{old}: picking Bruised", none.Message); }
        }

        // Sepulchre had one color, teal, and has eight now. Whoever has it keeps teal, whatever Dark has.
        string Now()
        {
            object current = manager.GetProperty("Current", Any)!.GetValue(null)!;
            string ends = app.TryFindResource("BackgroundBrush") is LinearGradientBrush b ? string.Join(" ", b.GradientStops.Select(s => $"#{s.Color.R:x2}{s.Color.G:x2}{s.Color.B:x2}")) : Brush("BackgroundBrush");
            return $"{current} {manager.GetMethod("AccentChoiceFor", Any)!.Invoke(null, [current])} {ends} {Brush("PrimaryBrush")}";
        }
        void Shows(string what, string wanted) => Say(what, Now() == wanted ? "" : $"it is {Now()}, not {wanted}");
        set("Theme", "Sepulchre"); set("DarkAccent", "Orange");
        Start();
        Shows("Sepulchre opens in teal, as it was", "Sepulchre Teal #25282b #2c5458 #8ccac8");
        manager.GetMethod("ApplyAccent", Any, [theme, accent])!.Invoke(null, [Enum.Parse(theme, "Sepulchre"), Enum.Parse(accent, "Purple")]);
        Start();
        Shows("Sepulchre: another color is still there after a start", "Sepulchre Purple #25282b #53436e #cbb5f5");
        Say("Sepulchre: Dark keeps its own color", get("DarkAccent") == "Orange" ? "" : "it is " + get("DarkAccent"));

        // Mourning opens in lavender, whatever Dark has. Its seven others have dark words in a light window and white ones in a dark pane.
        set("Theme", "Mourning");
        Start();
        Say("Mourning opens in purple", Now().StartsWith("Mourning Purple ") ? "" : "it is " + Now());
        static double Light(Brush? brush) => brush switch
        {
            SolidColorBrush b => (0.2126 * b.Color.R + 0.7152 * b.Color.G + 0.0722 * b.Color.B) / 255,
            GradientBrush g => g.GradientStops.Average(s => Light(new SolidColorBrush(s.Color))),
            _ => double.NaN,
        };
        var windows = new HashSet<string>();
        foreach (string color in Enum.GetNames(accent))
        {
            manager.GetMethod("ApplyAccent", Any, [theme, accent])!.Invoke(null, [Enum.Parse(theme, "Mourning"), Enum.Parse(accent, color)]);
            Start();
            windows.Add(Now()[(Now().IndexOf(color) + color.Length)..]);
            var panes = app.TryFindResource("PaneResources") as ResourceDictionary;
            Brush? InPane(string key) => (panes != null && panes.Contains(key) ? panes[key] : app.TryFindResource(key)) as Brush;
            double window = Light(app.TryFindResource("BackgroundBrush") as Brush), words = Light(app.TryFindResource("TextBrush") as Brush), pane = Light(InPane("PaneBrush")), inPane = Light(InPane("TextBrush"));
            bool right = pane < 0.5 && inPane > 0.9 && (color == "Purple" ? window < 0.5 && words > 0.9 : window > 0.5 && words < 0.3);
            Say($"Mourning {color}: words on the window and in a pane", right ? "" : $"window {window:0.00} with {words:0.00}, pane {pane:0.00} with {inPane:0.00}");
        }
        Say("Mourning: eight windows that differ", windows.Count == 8 ? "" : windows.Count + " do");
        Say("Mourning: Dark keeps its own color", get("DarkAccent") == "Orange" ? "" : "it is " + get("DarkAccent"));

        // Malaise and Ectoplasm were themes of their own and are Delirium's teal and purple now, in their own colors.
        foreach (var (old, look) in new[] { ("Malaise", "Delirium Teal #563343 #365b58 #ffb199"), ("Ectoplasm", "Delirium Purple #5e1764 #004a4c #ead900") })
        {
            set("Theme", old); set("DeliriumAccent", "Blue"); set("BruisedAccent", "Teal"); set("DarkAccent", "Orange");
            Start();
            Shows($"{old} opens in its own colors", look);
            Say($"{old} stays saved until something is picked", get("Theme") == old ? "" : "saved is " + get("Theme"));
            Pick("Dark");
            try { Pick("Delirium"); } catch (Exception none) { Say($"{old}: picking Delirium", none.Message); }
            Start();
            Shows($"{old}: picked again, and after the next start", look);
            Say($"{old}: Bruised and Dark keep their own colors", get("BruisedAccent") == "Teal" && get("DarkAccent") == "Orange" ? "" : $"they are {get("BruisedAccent")} and {get("DarkAccent")}");
            set("Theme", old);
            Start();
            manager.GetMethod("ApplyAccent", Any, [theme, accent])!.Invoke(null, [Enum.Parse(theme, "Delirium"), Enum.Parse(accent, "Green")]);
            Start();
            Shows($"{old}: another color is still there after a start", "Delirium Green #0e4b31 #522d16 #ff8269");
        }
        set("DeliriumAccent", ""); set("Theme", "Delirium");
        Start();
        Shows("Delirium opens in red, as it was", "Delirium Red #641d25 #2f2853 #f29200");
        windows.Clear();
        foreach (string color in Enum.GetNames(accent))
        {
            manager.GetMethod("ApplyAccent", Any, [theme, accent])!.Invoke(null, [Enum.Parse(theme, "Delirium"), Enum.Parse(accent, color)]);
            windows.Add(Now()[(Now().IndexOf(color) + color.Length)..]);
        }
        Say("Delirium: eight windows that differ", windows.Count == 8 ? "" : windows.Count + " do");
        Say("no theme is called Malaise or Ectoplasm anymore", Enum.GetNames(theme).Intersect(["Malaise", "Ectoplasm"]).Any() ? "one is" : "");
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} failed");
        return _failed == 0 ? 0 : 1;
    }
}
