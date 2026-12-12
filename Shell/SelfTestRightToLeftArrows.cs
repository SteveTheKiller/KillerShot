using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerFamily.Layout;
using KillerShot.Services;

namespace KillerShot.Shell;

/// <summary>
/// KillerShot.exe --selftest-rtl-arrows &lt;folder&gt;: in a right-to-left language the arrows point
/// the way things open and fold on screen: the sidebar's chevron, its tooltip's keys, the Sidebar
/// card's side tiles, a tile's flyout arrow, a submenu's arrow and the calendar's two buttons.
/// Switching back to English turns them back. The window sits off screen.
/// </summary>
internal static class SelfTestRightToLeftArrows
{
    private const string PointsLeft = "", PointsRight = "", DockLeft = "", DockRight = "";

    public static bool TryRun(string[] args)
    {
        if (args is not ["--selftest-rtl-arrows", var folder]) return false;
        _ = RunAsync(Path.GetFullPath(folder));
        return true;
    }

    private static async Task RunAsync(string folder)
    {
        Directory.CreateDirectory(folder);
        var report = new List<string>();
        int exit = 1;
        MainWindow? window = null;
        try
        {
            Settings.UseFolder(Path.Combine(folder, "settings"));
            SqlCipherBootstrap.UseCacheFolderForTests(Path.Combine(folder, "native"));
            CaptureLibrary.UseFolder(Path.Combine(folder, "library"));
            FolderCaptures.UseFolder(Path.Combine(folder, "screenshots"));
            App.InitializeKit();
            LocaleManager.Apply(Locale.EnUS);
            // The arrows need no pictures, so a session that can't unlock a library (SSH) still runs this.
            report.Add("library opened: " + CaptureLibrary.OpenAuto());
            window = new MainWindow { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -20000, Top = -20000, Width = 1100, Height = 700 };
            window.Show();
            await Task.Delay(500);
            var failures = new List<string>();
            void Same(string what, string expected, string actual)
            {
                bool ok = expected == actual;
                report.Add($"{(ok ? "PASS" : "FAIL")} {what}: {Name(actual)}{(ok ? "" : ", expected " + Name(expected))}");
                if (!ok) failures.Add(what);
            }

            foreach (var locale in new[] { Locale.EnUS, Locale.Ar, Locale.EnUS })
            {
                LocaleManager.Apply(locale);
                await Task.Delay(400);
                bool mirrored = window.FlowDirection == FlowDirection.RightToLeft;
                if (mirrored != (locale == Locale.Ar)) throw new InvalidOperationException("The window did not turn for " + locale);
                var dock = window.TestNavigationDock;
                foreach (var side in new[] { DockSide.Left, DockSide.Right })
                {
                    dock.DockTo(side);
                    await Task.Delay(600);
                    window.UpdateLayout();
                    string at = $"{locale} sidebar {side}";
                    // Where the sidebar really is, measured on screen rather than taken from its setting.
                    var pane = (FrameworkElement)dock.Pane!;
                    double paneMiddle = pane.PointToScreen(new Point(pane.ActualWidth / 2, 0)).X;
                    double windowMiddle = dock.PointToScreen(new Point(dock.ActualWidth / 2, 0)).X;
                    bool onRight = paneMiddle > windowMiddle;
                    var toggle = Descendants(dock).OfType<Button>().First(b => b.Content is PointsLeft or PointsRight);
                    Same(at + " chevron folds toward its edge", onRight ? PointsRight : PointsLeft, (string)toggle.Content);
                    Same(at + " tooltip names its arrow", onRight ? "Alt+Shift+Right" : "Alt+Shift+Left",
                        ((string)toggle.ToolTip).Split('(', ')')[^2]);
                    Render(window, Path.Combine(folder, $"{locale}-{side}-{report.Count}.png"));
                }

                var host = new StackPanel { FlowDirection = window.FlowDirection };
                var submenu = new MenuItem { Header = "Submenu" };
                submenu.Items.Add(new MenuItem { Header = "Item" });
                var menu = new ContextMenu { PlacementTarget = window, Placement = PlacementMode.Relative };
                menu.Items.Add(submenu);
                menu.IsOpen = true;
                await Task.Delay(200);
                var arrow = (TextBlock)submenu.Template.FindName("SubArrow", submenu);
                Same($"{locale} submenu arrow", mirrored ? PointsLeft : PointsRight, arrow.Text);
                menu.IsOpen = false;

                var calendar = new System.Windows.Controls.Calendar { Style = (Style)window.FindResource("GrungeCalendar") };
                host.Children.Add(calendar);
                var root = (Panel)window.Content;
                root.Children.Add(host);
                window.UpdateLayout();
                var item = Descendants(calendar).OfType<CalendarItem>().Single();
                Same($"{locale} calendar previous", mirrored ? PointsRight : PointsLeft, (string)((Button)item.Template.FindName("PART_PreviousButton", item)).Content);
                Same($"{locale} calendar next", mirrored ? PointsLeft : PointsRight, (string)((Button)item.Template.FindName("PART_NextButton", item)).Content);
                root.Children.Remove(host);

                // The Sidebar card as it opens: its side tiles, and a flyout tile's arrow.
                var owner = window.TestNavigationStrip!;
                var opened = owner.ContextMenu!;
                opened.PlacementTarget = owner;
                opened.IsOpen = true;
                await Task.Delay(500);
                var tiles = ShotCards.Buttons(opened).ToList();
                string leftName = LocaleManager.Loc("Str_Dock_Left"), rightName = LocaleManager.Loc("Str_Dock_Right");
                Button Tile(string name) => tiles.Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == name);
                string Glyph(string name) => ((TextBlock)Tile(name).Template.FindName("Glyph", Tile(name))).Text;
                Same($"{locale} Left tile's icon", mirrored ? DockRight : DockLeft, Glyph(leftName));
                Same($"{locale} Right tile's icon", mirrored ? DockLeft : DockRight, Glyph(rightName));
                var flyoutArrows = Descendants(opened).OfType<TextBlock>().Where(t => t.FontSize == 8 && t.Text is PointsLeft or PointsRight).Select(t => t.Text).Distinct().ToList();
                Same($"{locale} flyout tile arrows", mirrored ? PointsLeft : PointsRight, string.Concat(flyoutArrows));
                var face = new RenderTargetBitmap((int)Math.Ceiling(opened.ActualWidth), (int)Math.Ceiling(opened.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                face.Render(opened);
                ImageOutput.SavePng(face, Path.Combine(folder, $"{locale}-card-{report.Count}.png"));
                opened.IsOpen = false;
                await Task.Delay(200);
            }
            if (failures.Count > 0) throw new InvalidOperationException(failures.Count + " arrows point the wrong way.");
            exit = 0;
        }
        catch (Exception error) { report.Add(error.ToString()); }
        finally
        {
            report.Add(exit == 0 ? "result=ok" : "result=failed");
            File.WriteAllLines(Path.Combine(folder, "report.txt"), report);
            window?.Close();
            Environment.Exit(exit);
        }
    }

    private static string Name(string text) => text switch
    {
        PointsLeft => "points left", PointsRight => "points right", DockLeft => "dock left", DockRight => "dock right", _ => text,
    };

    private static void Render(Window window, string path)
    {
        var root = (FrameworkElement)window.Content;
        var picture = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth), (int)Math.Ceiling(root.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        // A brush, because rendering the mirrored content itself would draw it flipped.
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
            context.DrawRectangle(new VisualBrush(window), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
        picture.Render(visual);
        ImageOutput.SavePng(picture, path);
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var deeper in Descendants(child)) yield return deeper;
        }
    }
}
