using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShot.Controls;
using KillerShot.Services;

namespace KillerShot.Shell;

/// <summary>
/// A real right-click on a picture in the carousel over an open picture opens that capture's card, the same
/// card its tile has in the library, and the carousel's own card (sides, Minimize) stays shut. The click goes
/// through Windows (SetCursorPos and mouse_event), so WPF's own context menu handling runs as it does for a person.
/// </summary>
internal static class SelfTestCarouselCard
{
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, int dx, int dy, uint data, IntPtr extra);
    private const uint RightDown = 0x0008, RightUp = 0x0010;

    internal static bool TryRun(string[] args)
    {
        if (args is not ["--selftest-carousel-card", var folder]) return false;
        _ = RunAsync(Path.GetFullPath(folder));
        return true;
    }

    private static async Task RunAsync(string folder)
    {
        int code = 1;
        var report = new List<string>();
        MainWindow? window = null;
        var opened = new List<ContextMenu>();
        try
        {
            if (Directory.Exists(folder)) throw new InvalidOperationException("Use a new carousel-card test folder.");
            Directory.CreateDirectory(folder);
            Settings.UseFolder(Path.Combine(folder, "settings"));
            SqlCipherBootstrap.UseCacheFolderForTests(Path.Combine(folder, "native"));
            CaptureLibrary.UseFolder(Path.Combine(folder, "library"));
            FolderCaptures.UseFolder(Path.Combine(folder, "screenshots"));
            CaptureLibrary.BackgroundWork = false;
            App.InitializeKit();
            LocaleManager.Apply(Locale.EnUS);
            if (!CaptureLibrary.OpenAuto()) throw new InvalidOperationException(CaptureLibrary.LoadError);
            EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent,
                new RoutedEventHandler((sender, _) => { if (sender is ContextMenu menu) opened.Add(menu); }));
            long first = 0;
            for (int i = 0; i < 5; i++)
            {
                long id = CaptureLibrary.AddNow(Sample(320, 200, i), DateTime.Now.AddMinutes(-i), "region", "Carousel sample " + (i + 1), null);
                if (i == 0) first = id;
            }
            window = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = 40, Top = 40, Width = 1280, Height = 800 };
            window.Show();
            window.Activate();
            await Settle(window);
            App.Instance.OpenLibraryCapture(CaptureLibrary.Items().Single(item => item.Id == first));
            await Settle(window);
            await Task.Delay(800);

            var strip = (CollectionStrip)window.TestCarouselDock.Pane!;
            var flow = (CoverFlow)strip.TestCarousel;
            if (!flow.IsVisible || flow.ActualWidth < 10) throw new InvalidOperationException("The carousel did not show over the open picture.");
            report.Add($"carousel {flow.ActualWidth:0}x{flow.ActualHeight:0}, selected={flow.SelectedIndex}");

            // A picture beside the open one, then the open one itself.
            foreach (bool beside in new[] { true, false })
            {
                Point? hit = null;
                int want = -1;
                for (double y = flow.ActualHeight * 0.3; y < flow.ActualHeight * 0.8 && hit == null; y += 6)
                    for (double x = 4; x < flow.ActualWidth - 4; x += 6)
                        if (flow.TestIndexAt(new Point(x, y)) is int index && (index != flow.SelectedIndex) == beside)
                        {
                            hit = new Point(x + 8, y + 8);
                            want = index;
                            if (flow.TestIndexAt(hit.Value) == index) break;
                            hit = null;
                        }
                if (hit is not { } point) throw new InvalidOperationException($"No {(beside ? "neighboring" : "open")} picture to click in the carousel.");
                var screen = flow.PointToScreen(point);
                opened.Clear();
                SetCursorPos((int)screen.X, (int)screen.Y);
                await Task.Delay(150);
                mouse_event(RightDown, 0, 0, 0, IntPtr.Zero);
                await Task.Delay(60);
                mouse_event(RightUp, 0, 0, 0, IntPtr.Zero);
                await Task.Delay(900);
                await Settle(window);
                var open = opened.Where(menu => menu.IsOpen).ToList();
                string Describe(ContextMenu menu) => menu == strip.ContextMenu ? "carousel card" : string.Join(" / ", SelfTestCards.Names(menu).Take(3));
                report.Add($"{(beside ? "beside" : "open")} picture {want} at {point.X:0},{point.Y:0}: opened [{string.Join("; ", opened.Select(Describe))}], still open [{string.Join("; ", open.Select(Describe))}], selected={flow.SelectedIndex}");
                if (beside)
                    Render(window, Path.Combine(folder, "carousel-card.png"));
                bool captureCard = open.Any(menu => menu != strip.ContextMenu && SelfTestCards.Names(menu).Contains(LocaleManager.Loc("Str_Lib_Open")));
                if (!captureCard) throw new InvalidOperationException($"A right-click on the {(beside ? "neighboring" : "open")} picture did not leave the capture's card open.");
                if (open.Contains(strip.ContextMenu!)) throw new InvalidOperationException("The carousel's own card opened over a picture.");
                foreach (var menu in open) menu.IsOpen = false;
                await Settle(window);
            }
            report.Add("right-click on carousel pictures opens the capture card: PASS");
            code = 0;
        }
        catch (Exception error) { report.Add(error.ToString()); }
        finally
        {
            Directory.CreateDirectory(folder);
            File.WriteAllLines(Path.Combine(folder, "carousel-card-report.txt"), report);
            window?.Close();
            App.Instance.Shutdown(code);
        }
    }

    private static BitmapSource Sample(int width, int height, int seed)
    {
        var pixels = new byte[width * height * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = (byte)(60 + seed * 30);
            pixels[i + 1] = (byte)(i / 4 % width * 255 / width);
            pixels[i + 2] = (byte)(i / 4 / width * 255 / height);
            pixels[i + 3] = 255;
        }
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    private static async Task Settle(Window window)
    {
        for (int i = 0; i < 4; i++)
        {
            window.UpdateLayout();
            await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
            await Task.Delay(80);
        }
    }

    private static void Render(Window window, string path)
    {
        var root = (FrameworkElement)window.Content;
        var dpi = VisualTreeHelper.GetDpi(root);
        var shot = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(root.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        shot.Render(root);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(shot));
        using var output = File.Create(path);
        png.Save(output);
    }
}
