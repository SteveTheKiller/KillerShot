using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

// In a right-to-left window a sign, a percent sign or an x takes its place from its neighbors, so #E53935 drew as E53935#
// and 65% as %65. Each text is laid out in such a window and its characters are read back from where they stand.
internal static class RightToLeftNumbers
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private const char Mark = (char)0x200E;
    private static int _failed;
    private static Assembly _app = null!;

    private static Type? Find(string name) => _app.GetTypes().SingleOrDefault(t => t.FullName == "KillerShot." + name);
    private static Type T(string name) => Find(name) ?? throw new InvalidOperationException(name + " is gone.");

    private static void Say(string what, string expected, string drawn)
    {
        bool ok = drawn == expected;
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")}: {what}{(ok ? "" : $": \"{expected}\" is drawn as \"{drawn}\"")}");
        if (!ok) _failed++;
    }

    private static void LayOut(FrameworkElement content)
    {
        var host = new Grid { Width = 900, Height = 700, FlowDirection = FlowDirection.RightToLeft };
        host.SetResourceReference(TextElement.FontFamilyProperty, "UiFont");
        host.Children.Add(content);
        host.Measure(new Size(900, 700));
        host.Arrange(new Rect(0, 0, 900, 700));
        host.UpdateLayout();
    }

    private static string InOrder(IEnumerable<(double At, char Letter)> letters, FlowDirection direction) =>
        new([.. letters.OrderBy(l => direction == FlowDirection.RightToLeft ? -l.At : l.At).Select(l => l.Letter).Where(c => c != Mark)]);

    private static string Drawn(string text)
    {
        var block = new TextBlock { Text = text };
        LayOut(block);
        var letters = new List<(double, char)>();
        for (var at = block.ContentStart.GetInsertionPosition(LogicalDirection.Forward); at != null; at = at.GetPositionAtOffset(1, LogicalDirection.Forward))
        {
            string rest = at.GetTextInRun(LogicalDirection.Forward);
            if (rest.Length == 0) break;
            double from = at.GetCharacterRect(LogicalDirection.Forward).X;
            double to = at.GetPositionAtOffset(1, LogicalDirection.Backward).GetCharacterRect(LogicalDirection.Backward).X;
            letters.Add(((from + to) / 2, rest[0]));
        }
        return InOrder(letters, block.FlowDirection);
    }

    private static string Drawn(TextBox box) => InOrder(Enumerable.Range(0, box.Text.Length).Select(i =>
        ((box.GetRectFromCharacterIndex(i, false).X + box.GetRectFromCharacterIndex(i, true).X) / 2, box.Text[i])), box.FlowDirection);

    private static IEnumerable<X> All<X>(DependencyObject from) where X : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if (child is X found) yield return found;
            foreach (var deeper in All<X>(child)) yield return deeper;
        }
    }

    /// <summary>What a window holds, laid out without showing the window.</summary>
    private static FrameworkElement Opened(object window)
    {
        var content = (FrameworkElement)((Window)window).Content;
        ((Window)window).Content = null;
        LayOut(content);
        return content;
    }

    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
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
        var speak = T("Services.LocaleManager").GetMethod("Apply", Any, [T("Services.Locale")])!;

        // Without this the test could pass because nothing turns around in it.
        if (Drawn("#E53935") == "#E53935") { Console.WriteLine("FAIL: an unmarked code isn't turned around, so this test sees nothing"); return 1; }

        foreach (string language in new[] { "Ar", "HeIL", "FaIR", "UrPK" })
        {
            speak.Invoke(null, [Enum.Parse(T("Services.Locale"), language)]);

            foreach (var (color, code) in new[] { (Color.FromRgb(0xE5, 0x39, 0x35), "#E53935"), (Color.FromRgb(0x50, 0xAE, 0xE8), "#50AEE8") })
            {
                var card = Opened(Activator.CreateInstance(T("Controls.ColorPickerDialog"), Any, null, [null, color], null)!);
                Say($"{language}: the color picker's Hex field", code, Drawn(All<TextBox>(card).Single(b => b.Text.StartsWith('#'))));
            }

            foreach (string payload in new[] { "+1 555 123", "https://example.com/", "WIFI:S:Home;;" })
                if (T("Shell.MainWindow").GetMethod("PayloadBox", Any)?.Invoke(null, [payload]) is TextBox box) { LayOut(box); Say($"{language}: a QR code's text", payload, Drawn(box)); }
                else Say($"{language}: a QR code's text", payload, "nothing, PayloadBox is missing");

            string Number(string kind, params object[] parts) =>
                Find("Services.NumberText")?.GetMethod(kind, Any)?.Invoke(null, parts) is string text ? Drawn(text) : $"nothing, NumberText.{kind} is missing";
            Say($"{language}: a percentage", "65%", Number("Percent", 65));
            Say($"{language}: a size", "1700 x 564", Number("Size", 1700, 564));
            Say($"{language}: a size with the pointer's place", "1700 x 564 px   12, 34", Number("Picture", 1700, 564, (12, 34)));
            Say($"{language}: a saved size's name", "1280 x 720", Drawn((string)T("Services.BidiText").GetMethod("Isolate", Any)!.Invoke(null, ["1280 x 720"])!));
            Say($"{language}: a region left of the main screen", "800 x 600 @ -1920, 0", Number("Region", 800, 600, -1920, 0));

            var prompt = Activator.CreateInstance(T("Controls.PromptDialog"), Any, null, ["Resize", "", "OK", "1280 x 720", Enum.ToObject(T("Controls.PromptKind"), 0)], null)!;
            prompt.GetType().GetProperty("TakesNumbers", Any)?.SetValue(prompt, true);
            Say($"{language}: a field for a size", "1280 x 720", Drawn(All<TextBox>(Opened(prompt)).Single(b => b.Text.Length > 0)));
        }

        // The marks that keep the order are part of the text, and the Resize menu finds its sizes by their percent sign.
        foreach (string language in new[] { "EnUS", "Ar" })
        {
            speak.Invoke(null, [Enum.Parse(T("Services.Locale"), language)]);
            var size = new MenuItem { Header = T("Services.NumberText").GetMethod("Percent", Any)!.Invoke(null, [50]) };
            var menu = new ContextMenu();
            menu.Items.Add(size);
            T("Controls.MenuIcons").GetMethod("Fill", Any)!.Invoke(null, [menu]);
            Say($"{language}: a size in the Resize menu", "with its icon", size.Icon == null ? "without its icon" : "with its icon");
        }
        Console.WriteLine(_failed == 0 ? "PASS" : _failed + " FAILED");
        return _failed;
    }
}
