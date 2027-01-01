using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShot.Controls;
using KillerShot.Services;

namespace KillerShot.Shell;

/// <summary>
/// --selftest-whats-new-card &lt;new folder&gt;: the What's new card's header is the title bar, as in
/// KillerPDF. One row of the title bar's height with the title bar's icon and wordmark at the same
/// size and in the same place, the box and Got it small on the right, and the notes pane dropped so
/// the gap under the icon matches the gap over it. 98SE names the card in its caption band, so the
/// logo drops out there. Runs the real main window off screen and opens the card with this version's
/// notes. Renders of the card go to KS_WHATSNEW_SHOTS when it is set, or to the test folder.
/// </summary>
internal static class SelfTestWhatsNewCard
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    internal static bool TryRun(string[] args)
    {
        if (args is not ["--selftest-whats-new-card", var folder]) return false;
        _ = RunAsync(Path.GetFullPath(folder));
        return true;
    }

    private static async Task RunAsync(string folder)
    {
        Directory.CreateDirectory(folder);
        string shots = Environment.GetEnvironmentVariable("KS_WHATSNEW_SHOTS") is { Length: > 0 } s ? s : folder;
        Directory.CreateDirectory(shots);
        MainWindow? window = null;
        var report = new List<string>();
        var failures = new List<string>();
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
            ThemeManager.Apply(Theme.Dark);
            window = new MainWindow { Width = 1100, Height = 800, Left = -20000, Top = -20000,
                ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
            window.Show();
            await Task.Delay(700);
            string version = ReleaseNotes.Normalize(AppInfo.Version);
            var notes = ReleaseNotes.LoadEmbedded(typeof(MainWindow).Assembly, version)
                ?? throw new InvalidOperationException("No embedded notes for " + version + ".");
            typeof(MainWindow).GetMethod("ShowWhatsNew", Any)!.Invoke(window, [notes]);
            await Task.Delay(900);

            foreach (var theme in new[] { Theme.Dark, Theme.Light, Theme.TrashPolka, Theme.SE98 })
            {
                // The theme picker's own steps (Controls/ThemePicker.cs Theme_Checked).
                ThemeManager.Apply(theme);
                DwmChrome.SetThemeBorder(window);
                await Task.Delay(700);
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
                window.UpdateLayout();
                Check(window, theme, report, failures);
                Save(window, shots, "whatsnew-" + theme.ToString().ToLowerInvariant());
            }
            if (failures.Count > 0) report.AddRange(failures.Select(f => "FAIL: " + f));
            else
            {
                report.Add("PASS: the What's new header is the title bar on Dark, Light and Trash Polka, and 98SE drops its logo under the caption band.");
                exit = 0;
            }
        }
        catch (Exception error) { report.Add(error.ToString()); }
        finally
        {
            ThemeManager.Apply(Theme.Dark);
            window?.Close();
            CaptureLibrary.Close();
            File.WriteAllLines(Path.Combine(folder, "whats-new-card-report.txt"), report);
            App.Instance.Shutdown(exit);
        }
    }

    private static void Check(MainWindow window, Theme theme, List<string> report, List<string> failures)
    {
        var header = (FrameworkElement)window.FindName("WhatsNewHeader");
        var logo = (Panel)window.FindName("WhatsNewLogo");
        var mark = (KillerShot.Controls.AppMark)window.FindName("WhatsNewMark");   // around the logo, with the icon and name in one piece
        var actions = (FrameworkElement)window.FindName("WhatsNewActions");
        var notes = (FrameworkElement)window.FindName("WhatsNewNotes");
        var gotIt = (FrameworkElement)window.FindName("WhatsNewGotIt");
        var check = (FrameworkElement)window.FindName("WhatsNewShowCheck");
        double bar = window.TryFindResource("TitleBarHeight") is double b ? b : 29;
        string when = theme.ToString();
        if (Math.Abs(header.ActualHeight - bar) > 0.5) failures.Add($"{when}: the header is {header.ActualHeight:0.#} tall, want the title bar's {bar:0.#}.");
        // KillerScan's 24.5 pin, plus one device pixel: layout rounding at 150% puts 24.4 on 24.67.
        double pixel = 1 / VisualTreeHelper.GetDpi(window).DpiScaleY;
        if (gotIt.ActualHeight > 24.5 + pixel) failures.Add($"{when}: Got it is {gotIt.ActualHeight:0.##} tall, want KillerPDF's small button.");
        Rect h = Bounds(header, window), n = Bounds(notes, window), a = Bounds(actions, window), g = Bounds(gotIt, window);
        if (a.Right > h.Right + 0.5) failures.Add($"{when}: the buttons run past the header.");
        report.Add($"{when}: header {h.Height:0.#}, Got it {g.Width:0.#}x{g.Height:0.#}, box {check.ActualHeight:0.#}, notes start {n.Top - h.Bottom:0.#} under the header, logo {(mark.IsVisible ? "shown" : "hidden")}.");
        if (theme == Theme.SE98)
        {
            if (!((FrameworkElement)window.FindName("WhatsNewCaption")).IsVisible) failures.Add("98SE: the card has no caption band.");
            if (mark.IsVisible) failures.Add("98SE: the header repeats the icon and wordmark under the caption band.");
            if (Math.Abs(n.Top - h.Bottom) > 0.5) failures.Add($"98SE: the notes sit {n.Top - h.Bottom:0.#} under the header, want 0.");
            return;
        }
        if (!mark.IsVisible) { failures.Add($"{when}: the header has no logo."); return; }
        // The card's icon and wordmark sit where the title bar's do, measured from each row's top-left.
        var titleLogo = (Panel)window.FindName("LogoBar");
        var title = (FrameworkElement)((FrameworkElement)titleLogo.Parent).Parent;
        var titleIcon = (FrameworkElement)window.FindName("WordmarkTitleIcon");
        var titleWord = (FrameworkElement)titleLogo.Children[1];
        var cardIcon = (FrameworkElement)logo.Children[0];
        var cardWord = (FrameworkElement)logo.Children[1];
        Rect t = Bounds(title, window);
        Vector Offset(FrameworkElement e, Rect row) => Bounds(e, window).TopLeft - row.TopLeft;
        if (mark.HasPiece)
        {
            var cardPiece = (FrameworkElement)mark.Children[0];
            var titlePiece = (FrameworkElement)((Panel)titleLogo.Parent).Children[0];
            Vector off = Offset(cardPiece, h) - Offset(titlePiece, t);
            report.Add($"{when}: the piece is {cardPiece.ActualWidth:0.##}x{cardPiece.ActualHeight:0.##}, {off.X:0.##},{off.Y:0.##} off the title bar's.");
            if (Math.Abs(off.X) > 0.5 || Math.Abs(off.Y) > 0.5) failures.Add($"{when}: the card's icon and name sit {off.X:0.#},{off.Y:0.#} off the title bar's.");
            if (logo.IsVisible) failures.Add($"{when}: the name in letters shows with the piece.");
            if (Bounds(cardPiece, window).Bottom > n.Top) failures.Add($"{when}: the icon and name run into the notes.");
            return;
        }
        foreach (var (mine, theirs, name) in new[] { (cardIcon, titleIcon, "icon"), (cardWord, titleWord, "wordmark") })
        {
            Vector d = Offset(mine, h) - Offset(theirs, t);
            Size ms = Bounds(mine, window).Size, ts = Bounds(theirs, window).Size;
            report.Add($"{when}: {name} card offset {Offset(mine, h).X:0.##},{Offset(mine, h).Y:0.##} size {ms.Width:0.##}x{ms.Height:0.##}; title bar offset {Offset(theirs, t).X:0.##},{Offset(theirs, t).Y:0.##} size {ts.Width:0.##}x{ts.Height:0.##}.");
            if (Math.Abs(d.X) > 0.5 || Math.Abs(d.Y) > 0.5) failures.Add($"{when}: the card's {name} sits {d.X:0.#},{d.Y:0.#} off the title bar's.");
            if (Math.Abs(ms.Width - ts.Width) > 0.5 || Math.Abs(ms.Height - ts.Height) > 0.5)
                failures.Add($"{when}: the card's {name} is {ms.Width:0.#}x{ms.Height:0.#}, the title bar's {ts.Width:0.#}x{ts.Height:0.#}.");
        }
        if (((System.Windows.Controls.Image)cardIcon).Source == null) failures.Add($"{when}: the card's icon has no picture.");
        // The gap under the icon down to the notes matches the gap over it.
        Rect icon = Bounds(cardIcon, window);
        double over = icon.Top - h.Top, under = n.Top - icon.Bottom;
        report.Add($"{when}: {over:0.##} over the icon, {under:0.##} under it to the notes.");
        if (Math.Abs(over - under) > 1) failures.Add($"{when}: {over:0.#} over the icon and {under:0.#} under it to the notes.");
    }

    private static Rect Bounds(FrameworkElement element, Visual root) =>
        element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));

    private static void Save(MainWindow window, string folder, string name)
    {
        var card = (FrameworkElement)((FrameworkElement)window.FindName("WhatsNewHeader")).Parent;
        var root = (FrameworkElement)window.Content;
        Rect r = Bounds(card, root);
        var bitmap = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        int left = (int)Math.Max(0, r.Left - 12), top = (int)Math.Max(0, r.Top - 12);
        var crop = new CroppedBitmap(bitmap, new Int32Rect(left, top,
            (int)Math.Min(r.Width + 24, root.ActualWidth - left), (int)Math.Min(180, root.ActualHeight - top)));
        ImageOutput.SavePng(crop, Path.Combine(folder, name + ".png"));
        // The title bar's left end beside it, to compare the two logos by eye.
        var bar = (FrameworkElement)((FrameworkElement)((FrameworkElement)window.FindName("LogoBar")).Parent).Parent;
        Rect t = Bounds(bar, root);
        var strip = new CroppedBitmap(bitmap, new Int32Rect((int)t.Left, (int)t.Top,
            (int)Math.Min(r.Width, t.Width), (int)Math.Min(t.Height + 12, root.ActualHeight - t.Top)));
        ImageOutput.SavePng(strip, Path.Combine(folder, name.Replace("whatsnew-", "titlebar-") + ".png"));
    }
}
