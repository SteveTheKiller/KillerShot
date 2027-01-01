using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShot.Services;

namespace KillerShot.Shell;

internal static class SelfTestSidebarSelection
{
    internal static bool TryRun(string[] args)
    {
        if (args.Length != 2 || args[0] is not ("--selftest-sidebar-selection" or "--selftest-live-sidebar-language" or "--selftest-filtered-groups")) return false;
        string folder = Path.GetFullPath(args[1]);
        Directory.CreateDirectory(folder);
        Settings.UseFolder(Path.Combine(folder, "settings"));
        if (args[0] != "--selftest-sidebar-selection")
        {
            SqlCipherBootstrap.UseCacheFolderForTests(Path.Combine(folder, "native"));
            CaptureLibrary.UseFolder(Path.Combine(folder, "library"));
            CaptureLibrary.BackgroundWork = false;
            FolderCaptures.UseFolder(Path.Combine(folder, "screenshots"));
            FolderCaptures.Enabled = false;
        }
        App.InitializeKit();
        _ = args[0] == "--selftest-filtered-groups" ? RunGroupsAsync(folder)
            : args[0] == "--selftest-live-sidebar-language" ? RunLanguageAsync(folder) : RunAsync(folder);
        return true;
    }

    private static async Task RunGroupsAsync(string folder)
    {
        var report = new List<string>();
        int code = 1;
        try
        {
            Directory.CreateDirectory(FolderCaptures.Folder);
            FolderCaptures.Enabled = true;
            if (!CaptureLibrary.OpenAuto()) throw new InvalidOperationException(CaptureLibrary.LoadError);
            var pixel = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 0, 0, 255, 255 }, 4);
            long id = CaptureLibrary.AddNow(pixel, DateTime.Now, "region", "Filtered photo", null);
            long collection = CaptureLibrary.CreateCollection("Chosen collection", [id]);
            var window = new MainWindow { Width = 900, Height = 650, ShowActivated = false };
            window.Show();
            var library = (LibraryView)window.FindName("Library");
            foreach (string source in new[] { "c" + collection, "folder", "all" })
            {
                if (source == "folder") ImageOutput.Save(pixel, Path.Combine(FolderCaptures.Folder, "folder-photo.png"));
                // The collection sidebar picks the album's source, as a click there does; a view
                // change syncs the album back to it.
                window.TestNavigationStrip!.SetSource(source);
                library.TestSet("shelves", "collection", "");
                await library.ListingTask.WaitAsync(TimeSpan.FromSeconds(10));   // the library lists off the UI thread
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                bool folderHeader = Descendants<TextBlock>(library).Any(text => text.IsVisible && text.Text == FolderCaptures.Name);
                // Only All lists the Screenshots folder as a collection group. Inside one collection or
                // folder the carousels group by day (bf2bb1d), so no folder-named heading is expected there.
                if (folderHeader != (source == "all"))
                    throw new InvalidOperationException("Screenshots group visibility ignores the selected collection: " + source);
                report.Add(source + ": Screenshots heading follows collection filter PASS");
            }
            code = 0;
        }
        catch (Exception error) { report.Add(error.ToString()); }
        CaptureLibrary.Close();
        File.WriteAllLines(Path.Combine(folder, "filtered-groups-report.txt"), report);
        App.Instance.Shutdown(code);
    }

    private static async Task RunLanguageAsync(string folder)
    {
        var report = new List<string>();
        int code = 1;
        try
        {
            if (!CaptureLibrary.OpenAuto()) throw new InvalidOperationException(CaptureLibrary.LoadError);
            var pixel = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 0, 0, 255, 255 }, 4);
            CaptureLibrary.AddNow(pixel, DateTime.Now, "region", "Language sample", null);
            CaptureLibrary.AddNow(pixel, DateTime.Now, "region", "Second language sample", null);
            var window = new MainWindow { Width = 900, Height = 650, ShowActivated = false };
            window.Show();
            await Task.Delay(150);
            var strip = window.TestNavigationStrip!;
            strip.PreviewTiles().Single(tile => tile.Id == "mini").Run!();
            var collectionBrowser = Descendants<CollectionBrowser>(strip).Single();
            for (int n = 0; n < 100 && !Descendants<Image>(collectionBrowser).Any(image => image.Source != null); n++) await Task.Delay(20);
            var photos = Descendants<Image>(collectionBrowser).Where(image => image.Source != null)
                .Select(image => (Image: image, Source: image.Source)).ToArray();
            if (photos.Length == 0) throw new InvalidOperationException("The language fixture needs loaded mini-carousel previews.");
            string source = strip.Source;
            foreach (var locale in new[] { Locale.De, Locale.JaJP, Locale.EnUS })
            {
                ((Button)window.FindName("LangButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                var languageMenu = (ContextMenu)window.FindName("LangMenu");
                var language = Descendants<RadioButton>(languageMenu).Single(button => Equals(button.Tag, locale));
                language.IsChecked = true;
                language.RaiseEvent(new RoutedEventArgs(RadioButton.ClickEvent));
                languageMenu.IsOpen = false;
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                var browser = Descendants<CollectionBrowser>(strip).Single();
                var all = browser.Items.OfType<CollectionChoice>().Single(choice => choice.Source == "all");
                string expected = LocaleManager.Loc("Str_Strip_All");
                if (all.Name != expected || strip.SourceCaption != expected || strip.Source != source)
                    throw new InvalidOperationException("Live language change left collection captions stale or changed the source: " + locale);
                if (!Descendants<TextBlock>(browser).Any(text => text.Text == expected))
                    throw new InvalidOperationException("The rendered collection caption did not update its language.");
                if (photos.Any(photo => !Descendants<Image>(browser).Contains(photo.Image) || !ReferenceEquals(photo.Source, photo.Image.Source)))
                    throw new InvalidOperationException("A language change rebuilt loaded photo previews.");
                if (((TextBlock)window.FindName("CollectionNameText")).Text != expected)
                    throw new InvalidOperationException("Live language change left the footer collection caption stale.");
                var content = (FrameworkElement)window.Content;
                var rendered = new RenderTargetBitmap((int)content.ActualWidth, (int)content.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                rendered.Render(content);
                ImageOutput.Save(rendered, Path.Combine(folder, "language-" + locale + ".png"));
                report.Add(locale + ": sidebar and footer update without reload or selection loss PASS");
            }
            code = 0;
        }
        catch (Exception error) { report.Add(error.ToString()); }
        CaptureLibrary.Close();
        File.WriteAllLines(Path.Combine(folder, "live-sidebar-language-report.txt"), report);
        App.Instance.Shutdown(code);
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int n = 0; n < VisualTreeHelper.GetChildrenCount(root); n++)
        {
            var child = VisualTreeHelper.GetChild(root, n);
            if (child is T result) yield return result;
            foreach (var nested in Descendants<T>(child)) yield return nested;
        }
    }

    private static async Task RunAsync(string folder)
    {
        var report = new List<string>();
        int code = 1;
        var browser = new CollectionBrowser();
        var window = new Window { Width = 280, Height = 320, Content = browser, ShowActivated = false };
        window.SetResourceReference(Control.BackgroundProperty, "BackgroundBrush");
        try
        {
            window.Show();
            foreach (var theme in Enum.GetValues<Theme>())
            {
                ThemeManager.Apply(theme);
                foreach (string style in new[] { "stack", "grid", "mini", "pile" })
                {
                    browser.ItemsSource = new[]
                    {
                        new CollectionChoice("all", "All captures", [], 12, style),
                        new CollectionChoice("none", "Not in a collection", [], 3, style),
                    };
                    browser.SelectedIndex = 0;
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    window.UpdateLayout();
                    var bitmap = new RenderTargetBitmap((int)Math.Ceiling(browser.ActualWidth),
                        (int)Math.Ceiling(browser.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(browser);
                    ImageOutput.SavePng(bitmap, Path.Combine(folder, $"selection-{theme}-{style}.png"));
                    // KillerNotes uses a fill across the row, with no separate accent stroke.
                    var row = (ListBoxItem)browser.ItemContainerGenerator.ContainerFromIndex(0);
                    var rowBitmap = new RenderTargetBitmap((int)Math.Ceiling(row.ActualWidth),
                        (int)Math.Ceiling(row.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                    var visual = new DrawingVisual();
                    using (var drawing = visual.RenderOpen())
                        drawing.DrawRectangle(new VisualBrush(row), null, new Rect(0, 0, row.ActualWidth, row.ActualHeight));
                    rowBitmap.Render(visual);
                    // The piece is cut by hand, so its side isn't at 0, and one pixel of it catches the light. A tilted photo can
                    // lie over the side somewhere, but an outline would run along all of it.
                    var pixels = new byte[24 * 4];
                    bool Filled(double height)
                    {
                        rowBitmap.CopyPixels(new Int32Rect(0, (int)(row.ActualHeight * height), 24, 1), pixels, pixels.Length, 0);
                        int side = Enumerable.Range(0, 24).FirstOrDefault(x => pixels[x * 4 + 3] == 255, 24) + 2;
                        return side <= 18 && Enumerable.Range(0, 3).All(channel => Enumerable.Range(1, 4).All(x => Math.Abs(pixels[side * 4 + channel] - pixels[(side + x) * 4 + channel]) <= 3));
                    }
                    if (!new[] { .3, .5, .7, .85 }.Any(Filled))
                        throw new InvalidOperationException($"Selected {style} row has an accent outline in {theme}: {string.Join(',', pixels)}.");
                    report.Add($"{theme} {style}: filled selection without accent outline PASS");
                }
            }
            code = 0;
        }
        catch (Exception ex) { report.Add(ex.ToString()); }
        File.WriteAllLines(Path.Combine(folder, "sidebar-selection-report.txt"), report);
        Application.Current.Shutdown(code);
    }
}
