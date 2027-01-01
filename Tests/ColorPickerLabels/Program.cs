using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// A button in the color picker grows with its words. None is cut off, and Cancel and OK stay inside the card.
internal static class ColorPickerLabels
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static int _failed;
    private static Assembly _app = null!;

    private static void Say(string what, SortedSet<string> bad)
    {
        Console.WriteLine((bad.Count == 0 ? "PASS: " : "FAIL: ") + what + (bad.Count > 0 ? ": " + string.Join(", ", bad) : ""));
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

    /// <summary>The width the words want. A text block in a narrow button reports the button's room instead.</summary>
    private static double Wanted(TextBlock words, Canvas beside, string? part = null)
    {
        var free = new TextBlock { Text = part ?? words.Text, FontFamily = words.FontFamily, FontSize = words.FontSize, FontWeight = words.FontWeight,
            FontStyle = words.FontStyle, FontStretch = words.FontStretch, FlowDirection = words.FlowDirection };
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
        Type theme = T("Services.Theme"), locale = T("Services.Locale"), dialog = T("Controls.ColorPickerDialog");
        var apply = T("Services.ThemeManager").GetMethod("Apply", Any, [theme])!;
        var speak = T("Services.LocaleManager").GetMethod("Apply", Any, [locale])!;

        SortedSet<string> answers = [], swatches = [], captions = [], fields = [], outside = [], low = [], bands = [], round = [];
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
        Say("Cancel and OK have room for their words", answers);
        Say("Replace and Reset have room for their words", swatches);
        Say("the captions over the fields have room for their words", captions);
        Say("the fields stand in one line with room for three digits", fields);
        Say("Cancel and OK stay inside the card", outside);
        Say("Cancel and OK are as high as each other and no lower than a field", low);
        Say("the title band has 98SE's own room there and 14 at the left elsewhere", bands);
        Say("98SE has no round corner", round);
        Console.WriteLine($"{looked} pickers looked at");
        Console.WriteLine(_failed == 0 ? "PASS" : _failed + " FAILED");
        return _failed;

        void Look(string colors, string language, double scale)
        {
            var picker = (Window)Activator.CreateInstance(dialog, Any, null, [null, Colors.Teal], null)!;
            var card = (FrameworkElement)picker.Content;
            picker.Content = null;
            var beside = new Canvas();
            var host = new Grid { Width = picker.Width, UseLayoutRounding = true, FlowDirection = picker.FlowDirection };
            // The app gives every window its interface font as the window loads (App.xaml.cs), which none does here.
            host.SetResourceReference(System.Windows.Documents.TextElement.FontFamilyProperty, "UiFont");
            host.Children.Add(card);
            host.Children.Add(beside);
            VisualTreeHelper.SetRootDpi(host, new DpiScale(scale, scale));
            host.Measure(new Size(picker.Width, double.PositiveInfinity));
            host.Arrange(new Rect(host.DesiredSize));
            host.UpdateLayout();
            looked++;

            var buttons = All<ButtonBase>(host).ToList();
            foreach (var button in buttons)
            {
                if (All<TextBlock>(button).FirstOrDefault(t => t.Text.Length > 1) is not { } words) continue;
                double room = button.ActualWidth - button.Padding.Left - button.Padding.Right - button.BorderThickness.Left - button.BorderThickness.Right;
                if (Wanted(words, beside) <= room + 1 / scale) continue;   // the padding snaps to whole pixels, so one pixel is no cut
                bool answer = AutomationProperties.GetAutomationId(button) is "PickerCancel" or "PickerOK";
                if (answer) answers.Add($"{language} {words.Text}");
                else if (All<TextBlock>(button).Count() == 1) swatches.Add($"{language} {words.Text}");
            }
            double? row = null;
            foreach (var box in All<TextBox>(host))
                if (VisualTreeHelper.GetParent(box) is StackPanel group && group.Children[0] is TextBlock caption)
                {
                    // It may take a second line, but no word is broken and nothing ends in dots.
                    double room = group.ActualWidth - caption.Margin.Left - caption.Margin.Right + 1 / scale;
                    bool wraps = caption.TextWrapping == TextWrapping.Wrap;
                    if ((wraps ? caption.Text.Split(' ', '\u200B') : [caption.Text]).Any(word => Wanted(caption, beside, word) > room)) captions.Add($"{language} {caption.Text}");
                    // Three digits fit in the number fields whatever the caption takes.
                    var digits = new TextBlock { FontFamily = box.FontFamily, FontSize = box.FontSize, FontWeight = box.FontWeight };
                    TextOptions.SetTextFormattingMode(digits, TextOptions.GetTextFormattingMode(box));
                    double taken = box.Padding.Left + box.Padding.Right + box.BorderThickness.Left + box.BorderThickness.Right;
                    if (box.MaxLength == 3 && new[] { "255", "200", "188" }.Max(number => Wanted(digits, beside, number)) + taken > box.ActualWidth)
                        fields.Add($"{language} {box.ActualWidth:0.#} in {colors}");
                    if (box.TranslatePoint(new Point(), host).Y is var y && (row ??= y) != y) fields.Add($"{language} out of line");
                }

            var pair = buttons.Where(b => AutomationProperties.GetAutomationId(b) is "PickerCancel" or "PickerOK").ToList();
            var inner = (FrameworkElement)VisualTreeHelper.GetParent(VisualTreeHelper.GetParent(pair[0]));   // the panel the row stands in
            double left = pair.Min(b => b.TranslatePoint(new Point(), inner).X), right = pair.Max(b => b.TranslatePoint(new Point(b.ActualWidth, 0), inner).X);
            if (pair.Count != 2 || left < -0.5 || right > inner.ActualWidth + 0.5) outside.Add($"{language} {colors}");
            if (Math.Abs(pair[0].ActualHeight - pair[1].ActualHeight) > 0.01 || pair[0].ActualHeight < 24) low.Add($"{language} {colors} {pair[0].ActualHeight}, {pair[1].ActualHeight}");

            // 98SE's icon stands at the band's left edge, as in the other dialogs. Everywhere else the band keeps its room.
            bool classic = colors == "SE98";
            var band = All<Border>(host).First(b => b.Child is Grid { Children.Count: 2 } parts && parts.Children[1] is Button);
            var due = classic ? new Thickness(1, 0, 2, 0) : new Thickness(14, 0, 0, 0);
            if (band.Padding != due) bands.Add($"{colors} {band.Padding}");
            if (classic)
                foreach (var edge in All<Border>(host).Where(b => b.IsVisible || b.ActualWidth > 0))
                    if (edge.CornerRadius != new CornerRadius()) round.Add($"{edge.Name} {edge.ActualWidth:0} x {edge.ActualHeight:0}: {edge.CornerRadius}");

            if (!args.Skip(3).Contains($"{colors}-{language}")) return;
            var picture = new RenderTargetBitmap((int)Math.Ceiling(host.ActualWidth * scale), (int)Math.Ceiling(host.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            picture.Render(host);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(picture));
            using var file = File.Create(Path.Combine(Directory.CreateDirectory(args[2]).FullName, $"{colors}-{language}-{scale * 100:0}.png"));
            png.Save(file);
        }
    }
}
