using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShot.Services;

namespace KillerShot.Shell;

internal static class SelfTestAlbumSurfaces
{
    internal static bool TryRun(string[] args)
    {
        if (args is not ["--selftest-album-surfaces", var folder]) return false;
        _ = RunAsync(Path.GetFullPath(folder));
        return true;
    }

    private static async Task RunAsync(string folder)
    {
        Directory.CreateDirectory(folder);
        var report = new List<string>();
        MainWindow? window = null;
        int exit = 1;
        try
        {
            Settings.UseFolder(Path.Combine(folder, "settings"));
            SqlCipherBootstrap.UseCacheFolderForTests(Path.Combine(folder, "native"));
            CaptureLibrary.UseFolder(Path.Combine(folder, "library"));
            CaptureLibrary.BackgroundWork = false;
            FolderCaptures.UseFolder(Path.Combine(folder, "screenshots"));
            FolderCaptures.Enabled = false;
            App.InitializeKit();
            LocaleManager.Apply(Locale.EnUS);
            App.CloseToTray = true;
            if (!CaptureLibrary.OpenAuto()) throw new InvalidOperationException("Scratch album did not open.");
            var pixels = new byte[240 * 140 * 4];
            for (int i = 0; i < pixels.Length; i += 4)
            {
                pixels[i] = 70; pixels[i + 1] = 130; pixels[i + 2] = 210; pixels[i + 3] = 255;
            }
            var picture = BitmapSource.Create(240, 140, 96, 96, PixelFormats.Bgra32, null, pixels, 960);
            picture.Freeze();
            await CheckCarouselBackingAsync(folder, report, picture);
            CaptureLibrary.AddNow(picture, DateTime.Today, "region", "Surface sample", null);
            window = new MainWindow { Width = 1100, Height = 720, Left = -20000, Top = -20000,
                ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual };
            window.Show();
            ThemeManager.ApplyAccent(Theme.Delirium, Accent.Teal);   // its content pane is lighter than its menus
            foreach (var theme in new[] { Theme.Dark, Theme.Light, Theme.Black, Theme.Delirium })
            {
                ThemeManager.Apply(theme);
                foreach (string view in new[] { "grid", "timeline", "shelves" })
                {
                    window.TestShowLibraryView(view);
                    await Task.Delay(180);
                    window.UpdateLayout();
                    var pane = (Border)window.FindName("ContentPane");
                    var expected = (SolidColorBrush)window.FindResource("ContentPaneBrush");
                    if (pane.Background is not SolidColorBrush background || background.Color != expected.Color || background.Color.A != 255)
                        throw new InvalidOperationException($"{theme}/{view}: album lost its opaque content pane.");
                    if (view is "grid" or "timeline")
                    {
                        var tile = Visuals(window.Library).OfType<Button>().First(b => b.Tag is CaptureItem);
                        if (tile.Background is not SolidColorBrush { Color.A: 0 })
                            throw new InvalidOperationException($"{theme}/{view}: the capture still sits on a gray card box.");
                        var thumbnail = Visuals(tile).OfType<Image>().Single();
                        for (int wait = 0; wait < 100 && thumbnail.Source == null; wait++) await Task.Delay(30);
                        if (thumbnail.Source == null) throw new InvalidOperationException("The card thumbnail did not load.");
                        window.UpdateLayout();
                    }
                    var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render((Visual)window.Content);
                    ImageOutput.SavePng(bitmap, Path.Combine(folder, $"{theme}-{view}.png"));
                    report.Add($"{theme}/{view}: opaque pane and no card box PASS");
                }
            }
            // Trash Polka: the album pane carries the ink piece like KillerPDF's document canvas, never the flat fill.
            ThemeManager.Apply(Theme.TrashPolka);
            foreach (string view in new[] { "shelves", "grid", "timeline", "files" })
            {
                window.TestShowLibraryView(view);
                await Task.Delay(400);
                var pane = (Border)window.FindName("ContentPane");
                if (view == "files")
                {
                    // Files is KillerShell's layout: the tabs sit on the window's chrome and the page carries its own
                    // ink, so the editor pane steps aside, ink and all.
                    window.UpdateLayout();
                    if (pane.Background is not SolidColorBrush { Color.A: 0 } || KillerShot.Controls.ThemeMotif.GetPart(pane) != KillerShot.Controls.MotifPart.None)
                        throw new InvalidOperationException("TrashPolka/files: the editor pane must step aside, ink and all, under the Files tabs.");
                    report.Add("TrashPolka/files: editor pane steps aside for the Files page PASS");
                    continue;
                }
                for (int wait = 0; wait < 400 && pane.Background is SolidColorBrush; wait++) { await Task.Delay(50); window.UpdateLayout(); }
                if (pane.Background is SolidColorBrush flat)
                    throw new InvalidOperationException($"TrashPolka/{view}: album pane is a flat {flat.Color} fill without the ink piece.");
                if (view is "grid" or "timeline")
                {
                    var tile = Visuals(window.Library).OfType<Button>().First(b => b.Tag is CaptureItem);
                    if (tile.Background is not SolidColorBrush { Color.A: 0 })
                        throw new InvalidOperationException($"TrashPolka/{view}: the capture still sits on a gray card box.");
                }
                var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render((Visual)window.Content);
                ImageOutput.SavePng(bitmap, Path.Combine(folder, $"TrashPolka-{view}.png"));
                report.Add($"TrashPolka/{view}: album pane carries the ink piece PASS");
            }
            // Two Files tabs in the real window, in a flat, a light, a gradient, the retro and the ink theme: the band
            // must show the window behind it in every one.
            window.TestShowLibraryView("files");
            await window.Library.FilesNavigation;
            var tabsFolder = Directory.CreateDirectory(Path.Combine(folder, "tabs-second")).FullName;
            for (int i = 0; i < 6; i++) File.WriteAllText(Path.Combine(tabsFolder, $"note-{i}.txt"), "tab");
            var workspace = window.Library.FilesWorkspace;
            if (workspace.Tabs.Count < 2) await workspace.NewTab(tabsFolder);
            foreach (var (theme, color) in new (Theme, Accent?)[] { (Theme.Dark, null), (Theme.Light, null), (Theme.Delirium, Accent.Red), (Theme.Delirium, Accent.Teal), (Theme.SE98, null), (Theme.TrashPolka, null) })
            {
                if (color is { } own) ThemeManager.ApplyAccent(theme, own);
                ThemeManager.Apply(theme);
                await Task.Delay(theme == Theme.TrashPolka ? 1500 : 400);
                window.UpdateLayout();
                await Task.Delay(100);
                var pane = (Border)window.FindName("ContentPane");
                var band = (Border)workspace.FindName("TabBar");
                if (!band.IsVisible || band.Background is not SolidColorBrush { Color.A: 0 } || pane.Background is not SolidColorBrush { Color.A: 0 })
                    throw new InvalidOperationException($"{theme}/files tabs: the band and the editor pane behind it must be see-through.");
                var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render((Visual)window.Content);
                ImageOutput.SavePng(bitmap, Path.Combine(folder, $"files-tabs-{theme}{color}.png"));
                report.Add($"{theme}/files tabs: band shows the window PASS");
            }
            ThemeManager.Apply(Theme.Dark);

            window.TestShowLibraryView("grid");
            CardColors.SetCard(Colors.MediumPurple);
            await Task.Delay(180);
            window.UpdateLayout();
            var custom = Visuals(window.Library).OfType<Button>().First(b => b.Tag is CaptureItem);
            if (custom.Background is not SolidColorBrush chosen || chosen.Color != Colors.MediumPurple)
                throw new InvalidOperationException("The chosen card color was replaced by the default surface.");
            report.Add("Chosen card color remains intact PASS");
            exit = 0;
        }
        catch (Exception error) { report.Add(error.ToString()); }
        finally
        {
            window?.Close();
            CaptureLibrary.Close();
            File.WriteAllLines(Path.Combine(folder, "album-surfaces-report.txt"), report);
            App.Instance.Shutdown(exit);
        }
    }

    private static IEnumerable<DependencyObject> Visuals(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Visuals(VisualTreeHelper.GetChild(root, i))) yield return child;
    }

    private static async Task CheckCarouselBackingAsync(string folder, List<string> report, BitmapSource picture)
    {
        var flow = new KillerShot.Controls.CoverFlow { ThumbnailSource = _ => picture };
        var panel = new Grid { Background = Brushes.Gray };
        panel.Children.Add(flow);
        var host = new Window { Content = panel, Width = 420, Height = 300, Left = -20000, Top = -20000,
            ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        try
        {
            host.Show();
            await Task.Delay(100);
            host.UpdateLayout();
            byte empty = Render("empty");
            flow.Items = [new CaptureItem(501, DateTime.Today, 240, 140, "region", "Backing sample", null, null, null)];
            await Task.Delay(80);
            byte populated = Render("populated");
            flow.Items = [];
            await Task.Delay(80);
            byte cleared = Render("cleared");
            report.Add($"Carousel backing edge pixel: empty={empty}, populated={populated}, cleared={cleared}");
            if (populated != empty || cleared != empty)
                throw new InvalidOperationException("The carousel shadow recolored the surrounding theme surface.");
        }
        finally { host.Close(); }

        byte Render(string name)
        {
            var bitmap = new RenderTargetBitmap((int)panel.ActualWidth, (int)panel.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(panel);
            ImageOutput.SavePng(bitmap, Path.Combine(folder, $"backing-{name}.png"));
            var pixel = new byte[4];
            bitmap.CopyPixels(new Int32Rect(5, bitmap.PixelHeight / 2, 1, 1), pixel, 4, 0);
            return pixel[0];
        }
    }
}
