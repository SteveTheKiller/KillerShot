using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShot.Services;

namespace KillerShot.Shell;

/// <summary>
/// KillerShot.exe --selftest-theme-text &lt;folder&gt;: accent text already on screen turns dark enough to read
/// when the theme changes to Light with the yellow or orange accent, 98SE draws Chinese, Japanese and Korean in each
/// language's own face, and titles and headings draw them at 90%. It opens no window.
/// </summary>
internal static class SelfTestThemeText
{
    public static bool TryRun(string[] args)
    {
        if (args is not ["--selftest-theme-text", var folder]) return false;
        folder = Path.GetFullPath(folder);
        Directory.CreateDirectory(folder);
        Settings.UseFolder(Path.Combine(folder, "settings"));
        App.InitializeKit();
        var report = Check();
        File.WriteAllLines(Path.Combine(folder, "theme-text-report.txt"), report);
        App.Instance.Shutdown(report.Any(line => line.StartsWith("FAIL")) ? 1 : 0);
        return true;
    }

    internal static List<string> Check()
    {
        var report = new List<string>();
        void Expect(bool ok, string what) => report.Add((ok ? "PASS: " : "FAIL: ") + what);

        foreach (var accent in new[] { Accent.Yellow, Accent.Orange })
        {
            ThemeManager.LoadDict(Theme.Dark, Accent.Teal);
            var shown = new TextBlock { Text = "KillerShot" };
            shown.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryBrush");
            // Text outside a window never hears that the theme's colors changed. This window is never shown.
            var home = new Window { Content = shown };
            Lay(shown);
            Expect(shown.Effect == null, "accent text has no outline on Dark");
            ThemeManager.LoadDict(Theme.Light, accent);
            Lay(shown);
            var paper = ((SolidColorBrush)Application.Current.FindResource("BackgroundBrush")).Color;
            Expect(shown.Foreground is SolidColorBrush { Color: var ink } && ColorContrast.ReadableOn(ink, paper, 4.5) == ink,
                $"accent text already on screen is dark enough to read on Light with {accent}, got {shown.Foreground} on {paper}");
            Expect(shown.Effect == null, $"accent text has no outline on Light with {accent}");
            home.Close();
        }

        foreach (var (language, sample, face) in new[]
            { ("zh-CN", "\u6587\u4EF6", "Microsoft YaHei UI"), ("ja-JP", "\u753B\u50CF", "Yu Gothic UI"), ("ko-KR", "\uD30C\uC77C", "Malgun Gothic") })
        {
            ThemeManager.SetUiLanguage(language);
            ThemeManager.LoadDict(Theme.SE98);
            foreach (string key in new[] { "ChromeFontFamily", "UiFont", "MenuFontFamily" })
            {
                var font = (FontFamily)Application.Current.FindResource(key);
                var drawn = Drawn(font, sample);
                Expect(drawn.Count > 0 && drawn.All(run => run.Face == face), $"98SE {key} draws {language} in {face}, got {string.Join(", ", drawn.Select(run => run.Face))}");
                var latin = Drawn(font, "File");
                Expect(latin.All(run => run.Face == "Microsoft Sans Serif"), $"98SE {key} keeps Latin text in Microsoft Sans Serif, got {string.Join(", ", latin.Select(run => run.Face))}");
            }
            ThemeManager.LoadDict(Theme.Dark, Accent.Teal);
            foreach (var (name, font, own) in new[] { ("title", ThemeManager.KillerSansTitleStack, "Killer Sans"), ("heading", ThemeManager.LacquerHeadingStack, "Lacquer") })
            {
                var drawn = Drawn(font, sample);
                Expect(drawn.Count > 0 && drawn.All(run => run.Face == face && Math.Abs(run.Size - 18) < 0.01),
                    $"a 20 unit {name} draws {language} in {face} at 18, got {string.Join(", ", drawn.Select(run => $"{run.Face} {run.Size:0.##}"))}");
                var latin = Drawn(font, "File");
                Expect(latin.All(run => run.Face == own && Math.Abs(run.Size - 20) < 0.01),
                    $"a 20 unit {name} keeps Latin text in {own} at 20, got {string.Join(", ", latin.Select(run => $"{run.Face} {run.Size:0.##}"))}");
            }
        }
        ThemeManager.SetUiLanguage("en-US");
        return report;
    }

    private static void Lay(TextBlock text)
    {
        text.Measure(new Size(400, 100));
        text.Arrange(new Rect(text.DesiredSize));
        text.UpdateLayout();
    }

    /// <summary>The face and size of every run of letters the text was drawn with.</summary>
    private static List<(string Face, double Size)> Drawn(FontFamily font, string sample)
    {
        var text = new TextBlock { Text = sample, FontFamily = font, FontSize = 20 };
        Lay(text);
        var runs = new List<(string, double)>();
        void Walk(Drawing? drawing)
        {
            if (drawing is DrawingGroup group) foreach (var child in group.Children) Walk(child);
            else if (drawing is GlyphRunDrawing { GlyphRun: { } run })
                runs.Add((run.GlyphTypeface.Win32FamilyNames.Values.Concat(run.GlyphTypeface.FamilyNames.Values)
                    .FirstOrDefault(n => n is "Microsoft YaHei UI" or "Yu Gothic UI" or "Malgun Gothic" or "Microsoft Sans Serif" or "Killer Sans" or "Lacquer")
                    ?? run.GlyphTypeface.FamilyNames.Values.First(), run.FontRenderingEmSize));
        }
        Walk(VisualTreeHelper.GetDrawing(text));
        return runs;
    }
}
