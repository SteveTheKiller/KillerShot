using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

internal static class WindowWidths
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static Assembly _app = null!;
    private static int _failed;

    private static void Say(string what, bool good, string detail = "")
    {
        Console.WriteLine((good ? "PASS: " : "FAIL: ") + what + (detail.Length > 0 ? ": " + detail : ""));
        if (!good) _failed++;
    }

    private static Type T(string name) => _app.GetTypes().Single(t => t.FullName == "KillerShot." + name);
    private static object? Call(object? on, Type type, string name, params object?[] with)
    {
        var method = type.GetMethods(Any).First(m => m.Name == name && m.GetParameters().Length >= with.Length && m.GetParameters().Skip(with.Length).All(p => p.IsOptional)
            && with.Select((w, i) => w == null || m.GetParameters()[i].ParameterType.IsInstanceOfType(w)).All(x => x));
        return method.Invoke(on, with.Concat(method.GetParameters().Skip(with.Length).Select(p => p.DefaultValue)).ToArray());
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
        Call(null, T("Services.CaptureLibrary"), "UseFolder", Path.Combine(own, "library"));
        // Its resources only: nothing calls Run, so there is no startup, no tray and no window.
        foreach (var owner in new[] { typeof(Application), typeof(System.Windows.Navigation.BaseUriHelper) })
            owner.GetField("_resourceAssembly", Any)?.SetValue(null, _app);
        var app = (Application)Activator.CreateInstance(T("App"))!;
        app.GetType().GetMethod("InitializeComponent")!.Invoke(app, null);
        Call(null, T("Services.AppTheme"), "Configure");
        Call(null, T("App"), "InitializeKit");
        var picture = BitmapSource.Create(1600, 900, 96, 96, PixelFormats.Bgra32, null, new byte[1600 * 900 * 4], 1600 * 4);
        picture.Freeze();
        // German has the longest captions.
        foreach (string language in new[] { "EnUS", "De" })
        {
            Call(null, T("Services.LocaleManager"), "Apply", Enum.Parse(T("Services.Locale"), language));
            foreach (int scale in new[] { 100, 125, 150, 175 }) At(app, picture, scale / 100.0, language);
        }
        Console.WriteLine(_failed == 0 ? "PASS" : _failed + " FAILED");
        Environment.Exit(_failed);   // the app's own threads would keep it open
        return _failed;
    }

    private static void At(Application app, BitmapSource picture, double scale, string language)
    {
        // As on a real screen, a size is a whole number of its pixels.
        double Snap(double size) => Math.Round(size * scale) / scale;
        string screen = $"{language} {scale * 100}%";
        Type main = T("Shell.MainWindow");
        var window = (Window)Activator.CreateInstance(main, Any, null, [null], null)!;
        var content = (FrameworkElement)window.Content;
        window.Content = null;
        double high = Snap(760);
        var host = new Border { Height = high, Width = Snap(1240), Child = content, Resources = window.Resources, UseLayoutRounding = true };
        host.SetResourceReference(TextElement.FontFamilyProperty, "UiFont");
        TextOptions.SetTextFormattingMode(host, TextFormattingMode.Display);
        // A surface that is never shown.
        using var surface = new HwndSource(new HwndSourceParameters("widths", 1240, 760) { WindowStyle = unchecked((int)0x80000000) }) { RootVisual = host };
        VisualTreeHelper.SetRootDpi(host, new DpiScale(scale, scale));
        // A collapsed element has no size. Only the kept value changes, so nothing is shown.
        typeof(UIElement).GetProperty("VisibilityCache", Any)!.SetValue(window, Visibility.Hidden);
        var bar = (FrameworkElement)window.FindName("ToolbarGrid");
        var scroller = (ScrollViewer)window.FindName("EditorScroll");
        var stage = (FrameworkElement)window.FindName("EditorStage");
        var editor = (FrameworkElement)window.FindName("Editor");
        ((FrameworkElement)window.FindName("RootGrid")).BeginAnimation(UIElement.OpacityProperty, null);
        double wide = 0;
        void To(double width)
        {
            wide = Snap(width);
            window.RenderSize = new Size(wide, high);
            host.Width = wide;
            // Outside its window the bar takes the window's edge to be at 0, so this margin gives it the room it has there.
            bar.Width = wide - 18;
            bar.HorizontalAlignment = HorizontalAlignment.Left;
            bar.Margin = new Thickness(0, bar.Margin.Top, -(wide - 18), bar.Margin.Bottom);
            Settle();
        }
        void Settle()
        {
            for (int i = 0; i < 2; i++) { host.UpdateLayout(); Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle); }
        }
        To(1240);
        // The family's line around the window, on its outermost pixels. A maximized window has none.
        var edge = (UIElement)window.FindName("SnapEdge");
        Call(window, main, "SyncSnapEdge");
        Settle();
        int across = (int)Math.Round(wide * scale), down = (int)Math.Round(high * scale);
        var drawn = new RenderTargetBitmap(across, down, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        drawn.Render(host);
        var pixels = new int[across * down];
        drawn.CopyPixels(pixels, across * 4, 0);
        var ink = ((SolidColorBrush)app.FindResource("AppBorderBrush")).Color;
        bool Line(int x, int y) => (pixels[y * across + x] & 0xffffff) == (ink.R << 16 | ink.G << 8 | ink.B);
        Say($"on a {screen} screen the window has a line on all four sides", Enumerable.Range(0, across).All(x => Line(x, 0) && Line(x, down - 1))
            && Enumerable.Range(0, down).All(y => Line(0, y) && Line(across - 1, y)));
        window.WindowState = WindowState.Maximized;
        Call(window, main, "SyncSnapEdge");
        Say($"on a {screen} screen a maximized window has none", edge.Visibility == Visibility.Collapsed);
        window.WindowState = WindowState.Normal;
        int turns = 0, most = 0;
        scroller.ScrollChanged += (_, _) =>
        {
            if (++turns < 200) return;
            Say($"on a {screen} screen the picture's scroll area settles", false, $"it was still changing after {turns} times in a window {wide:0.#} wide");
            Environment.Exit(1);
        };
        To(1240);
        var ctor = T("Editor.EditorDocument").GetConstructors(Any).OrderBy(c => c.GetParameters().Length).First(c => c.GetParameters().Length > 0 && c.GetParameters()[0].ParameterType.IsAssignableFrom(typeof(BitmapSource)));
        Call(app, T("App"), "SetDocument", ctor.Invoke([picture, .. ctor.GetParameters().Skip(1).Select(p => p.DefaultValue)]));
        Settle();

        var cut = new List<string>();
        var loose = new List<string>();
        int seen = 0, buttons = 0;
        foreach (int icons in new[] { 1, 2 })
            foreach (int text in new[] { 3, 4, 5, 6 })
            {
                Call(window, main, "TestToolbarStyle", icons);
                Call(window, main, "TestToolbarStyle", text);
                for (double width = 640; width <= 1500; width += 23)
                {
                    turns = 0;
                    To(width);
                    most = Math.Max(most, turns);
                    seen++;
                    var parts = new[] { "LeftBar", "RightBar" }.SelectMany(n => ((Panel)window.FindName(n)).Children.OfType<FrameworkElement>()).Append((FrameworkElement)window.FindName("MoreBtn"))
                        .Append((FrameworkElement)((ContentControl)window.FindName("ToolbarCollectionHost")).Content)
                        .Where(p => p.Visibility == Visibility.Visible && p.ActualWidth > 0)
                        .Select(p => (Name: p is ComboBox ? "the collections" : p.Name, Box: p.TransformToAncestor(bar).TransformBounds(new Rect(0, 0, p.ActualWidth, p.ActualHeight)))).OrderBy(p => p.Box.Left).ToList();
                    buttons += parts.Count;
                    // Half a pixel at most, which the margin at the window's edge hides.
                    foreach (var part in parts.Where(p => p.Box.Right > wide - 17 || p.Box.Left < -0.5)) cut.Add($"{part.Name} at {wide:0.#}, style {icons}+{text}");
                    foreach (var (one, next) in parts.Zip(parts.Skip(1)).Where(p => p.Second.Box.Left < p.First.Box.Right - 0.6)) cut.Add($"{next.Name} over {one.Name} at {wide:0.#}, style {icons}+{text}");
                    var at = editor.TransformToAncestor(stage).TransformBounds(new Rect(0, 0, editor.ActualWidth, editor.ActualHeight));
                    if (scroller.ComputedHorizontalScrollBarVisibility == Visibility.Visible || scroller.ComputedVerticalScrollBarVisibility == Visibility.Visible
                        || Math.Abs(stage.ActualWidth - scroller.ViewportWidth) > 1 || Math.Abs(stage.ActualHeight - scroller.ViewportHeight) > 1
                        || Math.Abs(at.Left + at.Width / 2 - stage.ActualWidth / 2) > 1 || Math.Abs(at.Top + at.Height / 2 - stage.ActualHeight / 2) > 1) loose.Add($"{wide:0.#}");
                }
            }
        Say($"on a {screen} screen no toolbar button is cut off or under another ({seen} windows, {buttons} buttons)", cut.Count == 0 && buttons > seen, string.Join("; ", cut.Take(8)));
        Say($"on a {screen} screen the picture's scroll area settles", true, $"{most} changes at most");
        Say($"on a {screen} screen a fitted picture is in the middle of its area, without scroll bars", loose.Count == 0, string.Join(", ", loose.Take(8)));
        Call(window, main, "SetZoom", 3.0);
        Settle();
        Say($"on a {screen} screen a picture larger than its area has scroll bars", scroller.ScrollableWidth > 100 && scroller.ScrollableHeight > 100, $"{scroller.ScrollableWidth:0} x {scroller.ScrollableHeight:0}");
    }
}
