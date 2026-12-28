using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShot.Editor;
using KillerShot.Services;

namespace KillerShot.Shell;

internal static class SelfTestFooterLayout
{
    internal static bool TryRun(string[] args)
    {
        if (args is not ["--selftest-footer-layout", var folder]) return false;
        _ = RunAsync(Path.GetFullPath(folder));
        return true;
    }

    private static async Task RunAsync(string folder)
    {
        Directory.CreateDirectory(folder);
        MainWindow? window = null;
        var report = new List<string>();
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
            App.CloseToTray = true;
            if (!CaptureLibrary.OpenAuto()) throw new InvalidOperationException("Scratch album did not open.");
            var image = BitmapSource.Create(8, 8, 96, 96, PixelFormats.Bgra32, null, new byte[256], 32);
            image.Freeze();
            window = new MainWindow { Width = 800, Height = 600, Left = -20000, Top = -20000,
                ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual };
            window.Show();
            var footer = (FrameworkElement)window.FindName("FooterBar");
            var portable = (TextBlock)window.FindName("PortableBadge");
            portable.Visibility = Visibility.Visible;
            foreach (var theme in new[] { Theme.Dark, Theme.Light, Theme.SE98 })
            foreach (var locale in new[] { Locale.EnUS, Locale.De })
            foreach (bool editor in new[] { false, true })
            {
                ThemeManager.Apply(theme);
                LocaleManager.Apply(locale);
                if (!App.Instance.SetDocument(editor ? new EditorDocument(image) : null))
                    throw new InvalidOperationException("The footer fixture could not change workspace.");
                foreach (int width in new[] { 640, 800, 1200 })
                {
                    window.Width = width;
                    await Task.Delay(120);
                    var information = (TextBlock)window.FindName("ImageInfoText");
                    if (editor) information.Text = "10000 x 10000 px   9999, 9999";
                    window.UpdateLayout();
                    await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Render);
                    window.UpdateLayout();
                    if (editor && information.Text != "10000 x 10000 px   9999, 9999")
                        throw new InvalidOperationException("The long footer readout fixture changed before its layout assertion.");
                    Rect badge = Bounds(portable);
                    var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render((Visual)window.Content);
                    ImageOutput.SavePng(bitmap, Path.Combine(folder, $"footer-{theme}-{locale}-{editor}-{width}.png"));
                    if (badge.Left < 0 || badge.Right > footer.ActualWidth + 1)
                        throw new InvalidOperationException("Portable is outside the footer.");
                    if (editor && Rect.Intersect(badge, Bounds(information)) is { IsEmpty: false, Width: > .5 })
                        throw new InvalidOperationException("Portable overlaps the image dimensions and cursor readout.");
                    foreach (var button in Visuals(footer).OfType<ButtonBase>().Where(b => b.IsVisible))
                    {
                        Rect bounds = Bounds(button);
                        if (bounds.Left < -.5 || bounds.Right > footer.ActualWidth + .5 || bounds.Width < 8)
                            throw new InvalidOperationException($"{theme}/{locale}/editor={editor}/{width}: footer action '{System.Windows.Automation.AutomationProperties.GetName(button)}' bounds={bounds}, footer={footer.ActualWidth}, Portable={badge}, image information={Bounds(information)}, view size={((FrameworkElement)window.FindName("FooterViewCell")).RenderSize}, view desired={((FrameworkElement)window.FindName("FooterViewCell")).DesiredSize}.");
                        Rect overlap = Rect.Intersect(badge, bounds);
                        if (!overlap.IsEmpty && overlap.Width > .5 && overlap.Height > .5)
                            throw new InvalidOperationException($"{theme}/{locale}/editor={editor}/{width}: Portable overlaps {button.Name} by {overlap.Width:F1} pixels.");
                    }
                    report.Add($"{theme}/{locale}/editor={editor}/{width}: Portable and footer controls do not overlap PASS");
                }
            }
            portable.Visibility = Visibility.Collapsed;
            window.Width = 640;
            await Task.Delay(120);
            window.UpdateLayout();
            if (((FrameworkElement)window.FindName("FooterCopyright")).Visibility != Visibility.Visible)
                throw new InvalidOperationException("Installed-mode attribution was changed by portable layout handling.");
            report.Add("Installed-mode attribution remains visible PASS");

            // The footer grows and shrinks with the app: its height, its texts and buttons, and the grip, which stays in its corner.
            LocaleManager.Apply(Locale.EnUS);
            if (!App.Instance.SetDocument(null)) throw new InvalidOperationException("The footer fixture could not go back to the album.");
            var root = (FrameworkElement)window.FindName("RootGrid");
            foreach (var theme in new[] { Theme.SE98, Theme.Dark, Theme.Light })
            {
                ThemeManager.Apply(theme);
                var grip = (FrameworkElement)window.FindName(theme == Theme.SE98 ? "ResizeGripLines" : "ResizeGripDots");
                FrameworkElement[] parts = [(FrameworkElement)window.FindName("CollectionCountText"), (FrameworkElement)window.FindName("VersionLabel"),
                    (FrameworkElement)window.FindName("FooterCopyright"), (FrameworkElement)window.FindName("FooterViewCell")];
                Size[] first = [];
                Rect held = default;
                Vector free = default;   // from the grip to the window's corner
                foreach (double size in new[] { 1, .8, 1.25, 1.5, 1 })
                {
                    window.Width = 1500;
                    window.ApplyAppScale(size);
                    await Task.Delay(400);
                    window.UpdateLayout();
                    var now = parts.Select(part => Placed(part).Size).ToArray();
                    Rect corner = Placed(grip);
                    var gap = new Vector(root.ActualWidth - corner.Right, root.ActualHeight - corner.Bottom);
                    if (first.Length == 0) (first, held, free) = (now, corner, gap);
                    string when = $"{theme} at {size:P0}: ";
                    if (Math.Abs(footer.ActualHeight - 24 * size) > .5) throw new InvalidOperationException($"{when}the footer is {footer.ActualHeight:F1} high.");
                    for (int i = 0; i < parts.Length; i++)
                        if (Math.Abs(now[i].Height - first[i].Height * size) > 1.1)
                            throw new InvalidOperationException($"{when}{parts[i].Name} is {now[i].Height:F1} high, and {first[i].Height:F1} at 100%.");
                    if (Math.Abs(corner.Width - held.Width * size) > .1 || Math.Abs(gap.X - free.X * size) > .6 || Math.Abs(gap.Y - free.Y * size) > .6)
                        throw new InvalidOperationException($"{when}the grip is at {corner}, and at {held} at 100%.");
                    if (Placed(parts[2]).Right > corner.Left) throw new InvalidOperationException(when + "the copyright runs into the grip.");
                    var shot = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    shot.Render((Visual)window.Content);
                    ImageOutput.SavePng(shot, Path.Combine(folder, $"grown-{theme}-{size * 100:0}.png"));
                }
            }
            // A narrow window at a large size keeps the readout and the buttons apart, counted in the footer's own units.
            window.ApplyAppScale(1.5);
            portable.Visibility = Visibility.Visible;
            window.Width = 960;
            await Task.Delay(400);
            window.UpdateLayout();
            if (((FrameworkElement)window.FindName("FooterCopyright")).Visibility == Visibility.Visible)
                throw new InvalidOperationException("At 150% a footer of 960 has room for 640, and the copyright still shows beside Portable.");
            window.ApplyAppScale(1);
            report.Add("The footer, its texts and its grip grow with the app in 98SE, Dark and Light PASS");
            exit = 0;

            Rect Placed(FrameworkElement element) => element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));
            Rect Bounds(FrameworkElement element) => element.TransformToAncestor(footer).TransformBounds(new Rect(element.RenderSize));
        }
        catch (Exception error) { report.Add(error.ToString()); }
        finally
        {
            window?.Close();
            CaptureLibrary.Close();
            File.WriteAllLines(Path.Combine(folder, "footer-layout-report.txt"), report);
            App.Instance.Shutdown(exit);
        }
    }

    private static IEnumerable<DependencyObject> Visuals(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Visuals(VisualTreeHelper.GetChild(root, i))) yield return child;
    }
}
