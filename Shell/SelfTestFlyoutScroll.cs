using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShot.Services;

namespace KillerShot.Shell;

internal static class SelfTestFlyoutScroll
{
    internal static bool TryRun(string[] args)
    {
        if (args.Length != 2 || args[0] != "--selftest-flyout-scroll") return false;
        _ = RunAsync(Path.GetFullPath(args[1]));
        return true;
    }

    private static async Task RunAsync(string folder)
    {
        var report = new List<string>();
        var failures = new List<string>();
        try
        {
            Directory.CreateDirectory(folder);
            Settings.UseFolder(Path.Combine(folder, "settings"));
            CaptureLibrary.UseFolder(Path.Combine(folder, "library"));
            CaptureLibrary.BackgroundWork = false;
            FolderCaptures.UseFolder(Path.Combine(folder, "Screenshots"));
            FolderCaptures.Enabled = false;
            App.InitializeKit();
            LocaleManager.Apply(Locale.EnUS);
            foreach (Theme theme in new[] { Theme.Dark, Theme.Light, Theme.SE98 })
            {
                ThemeManager.Apply(theme);
                ThemeManager.ApplyAccent(theme, Accent.Red);
                var window = new MainWindow();
                var root = (FrameworkElement)window.Content;
                var contentRoot = (FrameworkElement)window.FindName("RootGrid");
                contentRoot.Opacity = 1;
                // Capture and Video Settings are their own windows, fitted to the screen. The test fits
                // them to the sizes the overlays get and lets the shown window lay itself out (the
                // self-test runs on its own desktop, so nothing appears on screen).
                window.ShowActivated = false;
                var captureCard = (FrameworkElement)window.FindName("CaptureSettingsCard");
                var videoCard = (FrameworkElement)window.FindName("VideoSettingsCard");
                async Task SettleOn(FrameworkElement layoutRoot, double width, double height)
                {
                    if (layoutRoot != captureCard && layoutRoot != videoCard) { await Settle(layoutRoot, width, height); return; }
                    var settings = Window.GetWindow(layoutRoot)!;
                    settings.UpdateLayout();
                    await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    layoutRoot.BeginAnimation(UIElement.OpacityProperty, null);
                    layoutRoot.Opacity = 1;
                    settings.UpdateLayout();
                }
                // Measure the real window content without creating an HWND or moving focus.
                // Capture settings are tabbed (2.0): a tab fits a 460 px window whole, and a 260 px window
                // still makes it scroll, so the overflow checks run on that short window.
                foreach (var (kind, height) in new[] { ("Capture", 460.0), ("Capture", 260.0), ("Video", 460.0), ("Help", 460.0) })
                {
                    Layout(root, 1024, height);
                    window.SettingsWindowLimit = new Size(1024, height);
                    if (kind == "Capture") window.TestShowCaptureSettings();
                    else if (kind == "Video") window.TestShowVideoSettings();
                    else window.TestShowShortcuts(false);
                    var overlay = kind == "Capture" ? captureCard : kind == "Video" ? videoCard
                        : (FrameworkElement)window.FindName("ShortcutsOverlay");
                    var layoutRoot = kind == "Help" ? root : overlay;
                    Check(kind == "Help" || Window.GetWindow(overlay) is Controls.SettingsCardWindow, theme + "-" + kind + " settings must open in their own window", failures);
                    var scroll = (ScrollViewer)window.FindName(kind == "Help" ? "KsListHostScroll" : kind + "SettingsScroll");
                    overlay.BeginAnimation(UIElement.OpacityProperty, null);
                    overlay.Opacity = 1;
                    await SettleOn(layoutRoot, 1024, height);
                    var card = (FrameworkElement)VisualTreeHelper.GetParent(scroll);
                    if (kind == "Help") card = (FrameworkElement)VisualTreeHelper.GetParent(card);
                    var close = Descendants<Button>(card).First(b => b.Visibility == Visibility.Visible
                        && b.ToolTip?.ToString() == LocaleManager.Loc("Str_Sys_Close"));
                    var bar = (ScrollBar)scroll.Template.FindName("PART_VerticalScrollBar", scroll);
                    string prefix = theme + "-" + kind + (height < 460 ? "-short" : "");
                    Rect barBounds = Bounds(bar, card), closeBounds = Bounds(close, card);
                    report.Add($"{prefix} card={card.ActualWidth:F1}x{card.ActualHeight:F1} bar={barBounds} close={closeBounds} extent={scroll.ScrollableHeight:F1}");
                    if (kind == "Capture" && height >= 460)
                    {
                        Check(scroll.ScrollableHeight == 0, prefix + " tabbed card must fit without scrolling", failures);
                        CheckCues(scroll, false, false, theme, prefix + " top", failures);
                        Render(card, Path.Combine(folder, prefix + "-top.png"));
                        window.TestCloseOverlays();
                        continue;
                    }
                    Check(scroll.ScrollableHeight > 0, prefix + " short card must overflow", failures);
                    Check(Math.Abs(card.ActualWidth - barBounds.Right) <= 1, prefix + " scrollbar must touch the card's inner right edge", failures);
                    Check(!PositiveIntersection(barBounds, closeBounds), prefix + " scrollbar and Close hit areas must not overlap", failures);
                    Render(card, Path.Combine(folder, prefix + "-top.png"));
                    CheckCues(scroll, false, true, theme, prefix + " top", failures);
                    scroll.ScrollToVerticalOffset(scroll.ScrollableHeight / 2);
                    await SettleOn(layoutRoot, 1024, height);
                    CheckCues(scroll, true, true, theme, prefix + " middle", failures);
                    Render(card, Path.Combine(folder, prefix + "-middle.png"));
                    scroll.ScrollToBottom();
                    await SettleOn(layoutRoot, 1024, height);
                    CheckCues(scroll, true, false, theme, prefix + " bottom", failures);
                    Render(card, Path.Combine(folder, prefix + "-bottom.png"));
                    window.TestCloseOverlays();
                }
                window.SettingsWindowLimit = new Size(1024, 820);
                window.TestShowCaptureSettings();
                await SettleOn(captureCard, 1024, 820);
                var normalScroll = (ScrollViewer)window.FindName("CaptureSettingsScroll");
                Check((window.TestCaptureSettingsWindow as Controls.SettingsCardWindow)?.Card == captureCard, theme + " capture settings must sit in its own window", failures);
                Check(normalScroll.ScrollableHeight == 0, theme + " normal capture settings must fit", failures);
                CheckCues(normalScroll, false, false, theme, theme + " normal", failures);
                Render((FrameworkElement)VisualTreeHelper.GetParent(normalScroll), Path.Combine(folder, theme + "-Capture-normal.png"));
                window.TestCloseOverlays();
                // Video Settings at a normal size: each dropdown as wide as its longest choice, beside its label.
                window.TestShowVideoSettings();
                await SettleOn(videoCard, 1024, 820);
                var videoScroll = (ScrollViewer)window.FindName("VideoSettingsScroll");
                Render((FrameworkElement)VisualTreeHelper.GetParent(videoScroll), Path.Combine(folder, theme + "-Video-normal.png"));
                window.TestCloseOverlays();
                Check(captureCard.Parent == window.FindName("CaptureSettingsHome"), theme + " a closed settings window must hand the card back", failures);
                window.SettingsWindowLimit = new Size(640, 460);
                window.TestShowCaptureSettings();
                await SettleOn(captureCard, 640, 460);
                normalScroll.ScrollToTop();
                await SettleOn(captureCard, 640, 460);
                var narrowCard = (FrameworkElement)VisualTreeHelper.GetParent(normalScroll);
                var narrowBar = (ScrollBar)normalScroll.Template.FindName("PART_VerticalScrollBar", normalScroll);
                Check(narrowCard.ActualWidth <= 592, theme + " narrow settings must fit inside the window", failures);
                // A tab that still overflows the narrow window keeps its scrollbar at the card's edge.
                bool narrowOverflows = normalScroll.ScrollableHeight > 0;
                Check(!narrowOverflows || Math.Abs(narrowCard.ActualWidth - Bounds(narrowBar, narrowCard).Right) <= 1,
                    theme + " narrow scrollbar must remain at the card edge", failures);
                CheckCues(normalScroll, false, narrowOverflows, theme, theme + " narrow", failures);
                Render(narrowCard, Path.Combine(folder, theme + "-Capture-narrow.png"));
                window.TestCloseOverlays();
                window.Close();
            }
        }
        catch (Exception ex) { failures.Add(ex.ToString()); }
        report.AddRange(failures.Select(f => "FAIL " + f));
        report.Add(failures.Count == 0 ? "result=ok" : "result=error");
        File.WriteAllLines(Path.Combine(folder, "report.txt"), report);
        App.Instance.Shutdown(failures.Count == 0 ? 0 : 1);
    }

    private static void CheckCues(ScrollViewer scroll, bool top, bool bottom, Theme theme, string name, List<string> failures)
    {
        var cues = Descendants<Border>(scroll).Where(b => b.Background is LinearGradientBrush brush
            && brush.GradientStops.Any(s => s.Color == Color.FromArgb(0x50, 0, 0, 0))
            && brush.GradientStops.Any(s => s.Color == Color.FromArgb(0x22, 0, 0, 0))).ToArray();
        var topCue = cues.SingleOrDefault(b => b.VerticalAlignment == VerticalAlignment.Top);
        var bottomCue = cues.SingleOrDefault(b => b.VerticalAlignment == VerticalAlignment.Bottom);
        Check(topCue != null && bottomCue != null, name + " must provide the canonical top and bottom scroll shadows", failures);
        if (topCue == null || bottomCue == null) return;
        Check(topCue.Visibility == (top ? Visibility.Visible : Visibility.Collapsed), name + " top shadow must follow overflow", failures);
        Check(bottomCue.Visibility == (bottom ? Visibility.Visible : Visibility.Collapsed), name + " bottom shadow must follow overflow", failures);
        // The shadow lies on the edge of the card and on the last row in sight: across the whole card, down to its foot, and
        // the rows run up to it.
        var card = (FrameworkElement)VisualTreeHelper.GetParent(scroll);
        Rect all = new(scroll.RenderSize), upper = Bounds(topCue, scroll), lower = Bounds(bottomCue, scroll);
        var rows = Descendants<ScrollContentPresenter>(scroll).First();
        if (bottom) Check(Math.Abs(lower.Left) < 0.6 && Math.Abs(lower.Right - all.Right) < 0.6 && Math.Abs(lower.Bottom - all.Bottom) < 0.6, name + $" bottom shadow must reach the edges ({lower} in {all})", failures);
        if (top) Check(Math.Abs(upper.Left) < 0.6 && Math.Abs(upper.Right - all.Right) < 0.6 && Math.Abs(upper.Top) < 0.6, name + $" top shadow must reach the edges ({upper} in {all})", failures);
        Check(Math.Abs(Bounds(rows, scroll).Bottom - all.Bottom) < 0.6 && Math.Abs(Bounds(rows, scroll).Top) < 0.6, name + $" rows must run up to both shadows ({Bounds(rows, scroll)} in {all})", failures);
        Rect place = Bounds(scroll, card);
        Check(Math.Abs(place.Left) < 0.6 && Math.Abs(place.Right - card.ActualWidth) < 0.6 && Math.Abs(place.Bottom - card.ActualHeight) < 0.6, name + $" list must fill the card ({place} in {card.RenderSize})", failures);
        Check(!topCue.IsHitTestVisible && !bottomCue.IsHitTestVisible, name + " shadows must not block controls", failures);
        Check(theme == Theme.SE98 ? topCue.Opacity == 0 && bottomCue.Opacity == 0 : topCue.Opacity > 0 && bottomCue.Opacity > 0,
            name + " shadow opacity must follow the theme", failures);
    }

    private static bool PositiveIntersection(Rect a, Rect b)
    {
        a.Intersect(b);
        return !a.IsEmpty && a.Width > 0 && a.Height > 0;
    }

    private static Rect Bounds(FrameworkElement element, Visual ancestor) =>
        element.TransformToAncestor(ancestor).TransformBounds(new Rect(element.RenderSize));

    private static void Check(bool passed, string message, List<string> failures)
    {
        if (!passed) failures.Add(message);
    }

    private static void Layout(FrameworkElement root, double width, double height)
    {
        root.Measure(new Size(width, height));
        root.Arrange(new Rect(0, 0, width, height));
        root.UpdateLayout();
    }

    private static async Task Settle(FrameworkElement root, double width, double height)
    {
        Layout(root, width, height);
        await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        Layout(root, width, height);
    }

    private static void Render(FrameworkElement root, string path)
    {
        if (VisualTreeHelper.GetParent(root) is Border frame) root = frame;
        var image = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth), (int)Math.Ceiling(root.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        image.Render(root);
        ImageOutput.SavePng(image, path);
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) yield return match;
            foreach (var descendant in Descendants<T>(child)) yield return descendant;
        }
    }
}
