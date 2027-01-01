using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

internal static class ListingColors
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
        var apply = manager.GetMethod("Apply", Any, [theme])!;
        var applyAccent = manager.GetMethod("ApplyAccent", Any, [theme, accent])!;
        var takesAccents = manager.GetMethod("SupportsAccents", Any)!;
        var build = T("Files.ListingHtml").GetMethod("Build", Any)!;
        var noRows = Array.CreateInstance(T("Files.FileEntry"), 0);

        foreach (object t in Enum.GetValues(theme))
        {
            bool many = (bool)takesAccents.Invoke(null, [t])!;
            var wrong = new List<string>();
            foreach (object a in many ? Enum.GetValues(accent).Cast<object>() : [Enum.GetValues(accent).GetValue(0)!])
            {
                if (many) applyAccent.Invoke(null, [t, a]);
                apply.Invoke(null, [t]);
                string html = (string)build.Invoke(null, [noRows, @"C:\Pictures"])!;
                if (args.Length > 2) File.WriteAllText(Path.Combine(Directory.CreateDirectory(args[2]).FullName, $"{t}-{a}.html"), html);
                string shown =Regex.Match(html, "class='theme-([a-z0-9]+)'").Groups[1].Value;
                var colors = Regex.Match(html, @"html\.theme-" + shown + @"\{([^}]*)\}").Groups[1].Value.Split(';').Select(c => c.Split(':')).Where(c => c.Length == 2).ToDictionary(c => c[0], c => c[1]);
                foreach (var (name, key) in new[] { ("--bg", "BackgroundBrush"), ("--surface", "SurfaceBrush"), ("--pane", "PaneBrush"), ("--accent", "PrimaryBrush"), ("--text", "TextBrush"), ("--muted", "MutedTextBrush") })
                {
                    static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
                    string inApp = app.TryFindResource(key) switch
                    {
                        SolidColorBrush b => Hex(b.Color),
                        LinearGradientBrush b => $"linear-gradient(90deg,{Hex(b.GradientStops[0].Color)},{Hex(b.GradientStops[^1].Color)})",
                        _ => "none",
                    };
                    string inFile = colors.GetValueOrDefault(name, "missing");
                    if (inApp != inFile) wrong.Add($"{a} {name} {inFile}, the app has {inApp}");
                }
            }
            Say($"{t}: the listing has the app's colors{(many ? " in all eight" : "")}", wrong.Count == 0, string.Join("; ", wrong.Take(4)) + (wrong.Count > 4 ? $"; {wrong.Count} in all" : ""));
        }
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} failed");
        return _failed == 0 ? 0 : 1;
    }
}
