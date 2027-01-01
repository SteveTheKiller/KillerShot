using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShot.Services;

namespace KillerShot.Shell;

/// <summary>
/// The Files tabs go in the title bar while the toolbar is hidden (TitleBarTabs.cs), and keep their own
/// row under a showing toolbar and with the setting off. Up top, the active tab's foot lands on
/// the page's top edge and the band stays inside the page's rounded corners, as the sidebar has its usual width here
/// (Tests/LinuxLeaningTabs has the wide ones). 98SE's gray tabs stand as
/// KillerUI's TitleTabs says. The strip that drags the window ends where the title bar does in every state.
/// </summary>
internal static class SelfTestTitleTabs
{
    internal static bool TryRun(string[] args)
    {
        if (args.Length != 2 || args[0] != "--selftest-title-tabs") return false;
        _ = RunAsync(Path.GetFullPath(args[1]));
        return true;
    }

    private static async Task RunAsync(string folder)
    {
        int code = 1;
        var report = new List<string>();
        MainWindow? window = null;
        try
        {
            if (Directory.Exists(folder)) throw new InvalidOperationException("Use a new title-tabs test folder.");
            Directory.CreateDirectory(folder);
            Settings.UseFolder(Path.Combine(folder, "settings"));
            CaptureLibrary.UseFolder(Path.Combine(folder, "library"));
            CaptureLibrary.BackgroundWork = false;
            CaptureSettings.OutputFolder = Directory.CreateDirectory(Path.Combine(folder, "first")).FullName;
            string second = Directory.CreateDirectory(Path.Combine(folder, "second")).FullName;
            string third = Directory.CreateDirectory(Path.Combine(folder, "third")).FullName;
            App.InitializeKit();
            LocaleManager.Apply(Locale.EnUS);
            if (!CaptureLibrary.OpenAuto()) throw new InvalidOperationException("The scratch library did not open.");
            window = new MainWindow { ShowActivated = false, Left = 40, Top = 40, Width = 1280, Height = 760, WindowStartupLocation = WindowStartupLocation.Manual };
            window.Show();
            await Task.Delay(300);
            var library = window.TestLibrary;
            library.SetView("files");
            await library.FilesNavigation;
            var workspace = library.FilesWorkspace;
            await workspace.NewTab(second);
            await workspace.NewTab(third);
            await Settle(window);
            if (!workspace.TabsShown) throw new InvalidOperationException("The Files tabs did not show.");
            var root = (Grid)window.FindName("RootGrid");

            var host = (Grid)window.FindName("TitleTabHost");
            var lead = (FrameworkElement)window.FindName("TitleLead");
            double grown = 1;   // how much 98SE's bar has grown with the app

            async Task Expect(string label, bool up)
            {
                await Settle(window);
                var band = workspace.TabBand;
                bool isUp = ReferenceEquals(band.Parent, host);
                report.Add($"{label}: up={isUp} theme={ThemeManager.Current} vis={band.Visibility}/{band.IsVisible} size={band.ActualWidth:0.#}x{band.ActualHeight:0.#} desired={band.DesiredSize} height={band.Height} margin={band.Margin} row={Grid.GetRow(band)}+{Grid.GetRowSpan(band)} rows={string.Join(",", root.RowDefinitions.Select(d => d.ActualHeight.ToString("0.#")))}");
                Render(window, Path.Combine(folder, label + ".png"));
                if (isUp != up) throw new InvalidOperationException($"{label}: the tabs should {(up ? "" : "not ")}be up top.");
                double barFoot = root.TranslatePoint(new Point(0, root.RowDefinitions[0].ActualHeight), window).Y;
                // Between the search and the tabs, where the bar has nothing to click.
                double empty = lead.TranslatePoint(new Point(lead.ActualWidth + 20, 0), window).X;
                int above = Hit(empty, barFoot - 1), below = Hit(empty, barFoot + 1);
                report.Add($"  bar foot {barFoot:0.##}, hit a pixel above {above} and below {below}");
                if (above != 2 || below != 1) throw new InvalidOperationException($"{label}: the strip that drags the window doesn't end with the title bar.");
                if (!up) return;
                var card = workspace.ActiveTab.FootEdge!;
                var radius = (CornerRadius)window.FindResource("PanelCornerRadius");
                double cardTop = card.TranslatePoint(new Point(), root).Y;
                double stroke = card.TranslatePoint(new Point(0, card.BorderThickness.Top), root).Y - cardTop;
                double bandLeft = band.TranslatePoint(new Point(), root).X;
                double bandRight = band.TranslatePoint(new Point(band.ActualWidth, 0), root).X;
                double bandFoot = band.TranslatePoint(new Point(0, band.ActualHeight), root).Y;
                double cardLeft = card.TranslatePoint(new Point(radius.TopLeft, 0), root).X;
                double cardRight = card.TranslatePoint(new Point(card.ActualWidth - radius.TopRight, 0), root).X;
                double footError = bandFoot - (cardTop + stroke);
                report.Add($"  band {bandLeft:0.#}-{bandRight:0.#} foot {bandFoot:0.##}, card {cardLeft:0.#}-{cardRight:0.#} top {cardTop:0.##} stroke {stroke:0.##}, foot_error={footError:0.##}");
                if (ThemeManager.Current == Theme.SE98) Classic(label, band, cardTop);
                else if (footError < -0.5 || footError > stroke + 1.5) throw new InvalidOperationException($"{label}: the tabs' foot misses the page's top edge by {footError:0.##}px.");
                if (bandLeft < cardLeft - 0.5 || bandRight > cardRight + 0.5) throw new InvalidOperationException($"{label}: the tabs run past the page's rounded corners.");
                double titleBottom = ((FrameworkElement)window.FindName("TitleLead")).TranslatePoint(new Point(), root).Y
                    + ((RowDefinition)root.RowDefinitions[0]).ActualHeight;
                double captionLeft = ((FrameworkElement)((FrameworkElement)window.FindName("CloseBtn")).Parent).TranslatePoint(new Point(), root).X;
                if (bandRight > captionLeft - MainWindow.TitleTabGap * grown + 0.5) throw new InvalidOperationException($"{label}: the tabs crowd the caption buttons.");
                if (bandFoot > titleBottom + 12) throw new InvalidOperationException($"{label}: the tabs are not in the title bar.");
            }

            // What Windows says is at a point of the window: 2 is the caption, 1 the window's own content.
            int Hit(double x, double y)
            {
                var at = window!.PointToScreen(new Point(x, y));
                return (int)SendMessage(new System.Windows.Interop.WindowInteropHelper(window).Handle, 0x0084, 0, ((int)at.Y << 16) | ((int)at.X & 0xffff));
            }

            // 98SE: the open tab from 2 px under the bar's top to 2 px over the page, the closed ones 2 px lower and ending
            // where the page begins, each with room for its whole text, or the feet of g and y are cut off.
            void Classic(string label, Border band, double page)
            {
                foreach (var tab in Descendants(band).OfType<Controls.TabSurfaceBorder>().Where(t => t.IsVisible))
                {
                    bool open = ((Files.FilesTab)tab.DataContext).IsActive;
                    double top = tab.TranslatePoint(new Point(), root).Y, foot = tab.TranslatePoint(new Point(0, tab.ActualHeight), root).Y - page;
                    var text = Descendants(tab).OfType<TextBlock>().Single(t => t.Name == "tabLbl");
                    double room = tab.ActualHeight - tab.Padding.Top - tab.Padding.Bottom;
                    report.Add($"  {(open ? "open" : "closed")} tab top {top:0.##} foot {foot:0.##}, text {text.ActualHeight:0.##} in {room:0.##}");
                    // Each place is rounded to a whole pixel of its own, and the open tab's foot up to one.
                    double near = grown == 1 ? 0.6 : 1.01;
                    if (Math.Abs(top - (open ? 2 : 4) * grown) > near || Math.Abs(foot - (open ? 2 : 0) * grown) > near || text.ActualHeight > room + 0.01)
                        throw new InvalidOperationException($"{label}: the {(open ? "open" : "a closed")} 98SE tab doesn't stand as it should.");
                }
            }

            // The + is whole: both strokes as long as each other and through the middle, 1 pixel thick below 200% and 2 from there.
            void Plus(string label)
            {
                var button = (Button)workspace.FindName("NewTabButton");
                var mark = Descendants(button).OfType<FrameworkElement>().Single(e => e is Controls.PlusMark or System.Windows.Shapes.Path);
                byte[] with = Pixels(window!, out int stride);
                mark.Opacity = 0;
                byte[] without = Pixels(window!, out _);
                mark.ClearValue(UIElement.OpacityProperty);
                // The color fade of 98SE's bar is rounded anew for each picture, so a few of its pixels differ by a step or two.
                var ink = Enumerable.Range(0, with.Length / 4).Where(i => Enumerable.Range(0, 3).Any(c => Math.Abs(with[i * 4 + c] - without[i * 4 + c]) > 3))
                    .Select(i => (X: i % (stride / 4), Y: i / (stride / 4), Color: BitConverter.ToInt32(with, i * 4))).ToList();
                if (ink.Count == 0) throw new InvalidOperationException(label + ": there is no +.");
                int left = ink.Min(p => p.X), top = ink.Min(p => p.Y), wide = ink.Max(p => p.X) + 1 - left, tall = ink.Max(p => p.Y) + 1 - top;
                double unit = grown * VisualTreeHelper.GetDpi(window!).DpiScaleX;
                int line = Math.Max(1, (int)(unit + 0.001)), arm = (wide - line) / 2;
                bool whole = wide == tall && Math.Abs(wide - 11 * unit) <= 2 && ink.Select(p => p.Color).Distinct().Count() == 1 && ink.Count == 2 * wide * line - line * line
                    && ink.All(p => p.X - left >= arm && p.X - left < arm + line || p.Y - top >= arm && p.Y - top < arm + line);
                if (!whole) throw new InvalidOperationException($"{label}: the + is {wide} by {tall} with {ink.Count} pixels in {ink.Select(p => p.Color).Distinct().Count()} colors: "
                    + string.Join(' ', ink.Take(40).Select(p => $"{p.X},{p.Y}:{p.Color:x8}<{BitConverter.ToInt32(without, p.Y * stride + p.X * 4):x8}")));
            }

            // The bar and everything in it have grown by the same factor, and the buttons stand inside the bar.
            var sizes = new Dictionary<string, double>();
            void Grown(string label)
            {
                bool up = ReferenceEquals(workspace.TabBand.Parent, host);
                bool classic = ThemeManager.Current == Theme.SE98;
                double bar = root.RowDefinitions[0].ActualHeight, was = !classic ? SystemParameters.HighContrast ? 29 : 34 : up ? 25 : 22;
                report.Add($"  bar {bar:0.##} for {was} at {grown:0%}");
                if (Math.Abs(bar - was * grown) > 0.51) throw new InvalidOperationException($"{label}: the bar is {bar:0.##} tall, not {was * grown:0.##}.");
                foreach (string part0 in new[] { "MinimizeBtn", "MaximizeBtn", "CloseBtn", "LibrarySettingsButton", "SideSwitch", "TitleSearchIcon", "PlainTitleIcon" })
                {
                    if (part0 == "PlainTitleIcon" && !classic) continue;
                    var part = (FrameworkElement)window!.FindName(part0);
                    string name = part0 + (up ? " with tabs in the bar" : "");   // 98SE's buttons fill the bar, which is taller then
                    double top = part.TranslatePoint(new Point(), root).Y, foot = part.TranslatePoint(new Point(0, part.ActualHeight), root).Y;
                    double wide = part.TranslatePoint(new Point(part.ActualWidth, 0), root).X - part.TranslatePoint(new Point(), root).X;
                    if (grown == 1) (sizes[name], sizes[name + " wide"]) = (foot - top, wide);
                    report.Add($"  {name} {wide:0.##} by {foot - top:0.##}, from {top:0.##} to {foot:0.##}");
                    // At 100% each size was rounded to a pixel, and that half pixel grows too. A width can be an icon's and
                    // a caption's, both rounded.
                    double pixel = 1 / VisualTreeHelper.GetDpi(window).DpiScaleY;
                    double near = 0.5 * (grown + 1) * pixel + 0.01, nearWide = (grown + 0.5) * pixel + 0.01;
                    // 98SE's window buttons and its icon fill the bar but for a gap over and under them, and both gaps are whole pixels.
                    if (classic && part0 is "MinimizeBtn" or "MaximizeBtn" or "CloseBtn" or "LibrarySettingsButton" or "PlainTitleIcon") (near, nearWide) = (near + pixel, nearWide + pixel);
                    if (Math.Abs(foot - top - sizes[name] * grown) > near || part0 != "SideSwitch" && Math.Abs(wide - sizes[name + " wide"] * grown) > nearWide)
                        throw new InvalidOperationException($"{label}: {name} hasn't grown with the bar.");
                    // The bar's height is a whole pixel, which can take up to half of one from the parts.
                    if (top < -0.5 * pixel - 0.01 || foot > bar + 0.5 * pixel + 0.01) throw new InvalidOperationException($"{label}: {name} doesn't fit in the bar.");
                }
                double Tall(string button) => ((FrameworkElement)window!.FindName(button)).ActualHeight;
                if (classic && (Math.Abs(Tall("MaximizeBtn") - Tall("MinimizeBtn")) > 0.01 || Math.Abs(Tall("CloseBtn") - Tall("MinimizeBtn")) > 0.01))
                    throw new InvalidOperationException($"{label}: the window buttons aren't equally tall ({Tall("MinimizeBtn"):0.##}, {Tall("MaximizeBtn"):0.##}, {Tall("CloseBtn"):0.##}).");
            }

            ThemeManager.Apply(Theme.Dark);
            await Expect("dark-toolbar", up: false);
            window.TestSetToolbarHidden(true);
            await Expect("dark-titlebar", up: true);
            // The close button's red hover stops one pixel above the page, so it never touches it.
            var close = (Button)window.FindName("CloseBtn");
            if (close.Template.FindName("Bd", close) is Border closeFill)
            {
                closeFill.Background = (Brush)window.FindResource("CaptionCloseHoverBrush");
                await Settle(window);
                double closeFoot = close.TranslatePoint(new Point(0, close.ActualHeight), root).Y;
                double pageTop = workspace.ActiveTab.FootEdge!.TranslatePoint(new Point(), root).Y;
                report.Add($"close hover foot {closeFoot:0.##}, page top {pageTop:0.##}");
                Render(window, Path.Combine(folder, "dark-close-hover.png"));
                closeFill.ClearValue(Border.BackgroundProperty);
                if (closeFoot > pageTop - 1 / VisualTreeHelper.GetDpi(window).DpiScaleY + 0.01) throw new InvalidOperationException($"The close hover reaches {closeFoot:0.##}, touching the page at {pageTop:0.##}.");
            }
            else throw new InvalidOperationException("The close button has no Bd fill.");
            ThemeManager.Apply(Theme.TrashPolka);
            await Expect("trashpolka-titlebar", up: true);
            ThemeManager.Apply(Theme.SE98);
            await Expect("98se-titlebar", up: true);
            window.TestSetToolbarHidden(false);
            await Expect("98se-toolbar", up: false);
            // The app grows, and the bar with it, with the tabs in the bar and in their own row.
            foreach (var (theme, size) in new[] { Theme.SE98, Theme.Dark, Theme.Light }.SelectMany(t => new[] { 1, 0.8, 1.25, 1.5, 2 }.Select(s => (t, s))))
            {
                string prefix = theme == Theme.SE98 ? "98se" : theme.ToString().ToLowerInvariant();
                ThemeManager.Apply(theme);
                grown = size;
                window.ApplyAppScale(size);
                window.Width = 2080;   // a new app size fits the window to the screen, and a small screen keeps it there
                await Settle(window);
                window.TestSetToolbarHidden(true);
                // Three tabs and their two buttons have room from here on, in the bar's own units. The other themes have a wider
                // name, switch and buttons.
                if (window.ActualWidth / size >= (theme == Theme.SE98 ? 1035 : 1250))
                {
                    await Expect($"{prefix}-{size * 100}-titlebar", up: true);
                    Grown($"{prefix}-{size * 100}-titlebar");
                }
                else report.Add($"SKIPPED {prefix}-{size * 100}-titlebar: the screen is too small, the window is {window.ActualWidth:0} wide");
                window.TestSetToolbarHidden(false);
                await Expect($"{prefix}-{size * 100}-toolbar", up: false);
                Grown($"{prefix}-{size * 100}-toolbar");
            }
            // The + at every second app size, in the title bar where that has room and in its own row.
            foreach (var theme in new[] { Theme.Dark, Theme.SE98 })
            {
                ThemeManager.Apply(theme);
                foreach (bool hidden in new[] { true, false })
                {
                    window.TestSetToolbarHidden(hidden);
                    for (int size = 70; size <= 250; size += 2)
                    {
                        grown = size / 100.0;
                        window.ApplyAppScale(grown);
                        for (int i = 0; i < 3; i++) { window.UpdateLayout(); await Task.Delay(40); }
                        Plus($"{theme} at {size}%, toolbar {(hidden ? "hidden" : "showing")}");
                    }
                }
                report.Add($"{theme}: the + is whole at 91 app sizes in both rows PASS");
            }
            grown = 1;
            window.ApplyAppScale(1);
            window.Width = 1280;
            ThemeManager.Apply(Theme.Light);
            window.TestSetToolbarHidden(true);
            window.SetTabsInTitleBar(false);
            await Expect("light-off", up: false);
            window.SetTabsInTitleBar(true);
            await Expect("light-titlebar", up: true);
            window.TestSetToolbarHidden(false);
            await Expect("light-toolbar", up: false);
            code = 0;
        }
        catch (Exception error) { report.Add(error.ToString()); }
        finally
        {
            Directory.CreateDirectory(folder);
            File.WriteAllLines(Path.Combine(folder, "title-tabs-report.txt"), report);
            window?.Close();
            App.Instance.Shutdown(code);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint hwnd, int message, nint wParam, nint lParam);

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var below in Descendants(child)) yield return below;
        }
    }

    private static async Task Settle(Window window)
    {
        for (int i = 0; i < 6; i++)
        {
            window.UpdateLayout();
            await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
            await Task.Delay(100);
        }
    }

    private static RenderTargetBitmap Shot(Window window)
    {
        var root = (FrameworkElement)window.Content;
        var dpi = VisualTreeHelper.GetDpi(root);
        var shot = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(root.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        shot.Render(root);
        return shot;
    }

    private static byte[] Pixels(Window window, out int stride)
    {
        var shot = Shot(window);
        stride = shot.PixelWidth * 4;
        var pixels = new byte[stride * shot.PixelHeight];
        shot.CopyPixels(pixels, stride, 0);
        return pixels;
    }

    private static void Render(Window window, string path)
    {
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(Shot(window)));
        using var output = File.Create(path);
        png.Save(output);
    }
}
