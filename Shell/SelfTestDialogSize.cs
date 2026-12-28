using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerFamily.Windowing;
using KillerShot.Controls;
using KillerShot.Services;

namespace KillerShot.Shell;

/// <summary>
/// Every dialog opens at the app's size: the same content, and the window as much larger, up to what the screen holds. Each
/// is opened the way the app opens it, at 100, 150 and 250%, and no part of one may leave the screen. The settings windows
/// stay open while the app size changes and follow it. Run it on a lab VM with a new folder: --selftest-dialog-size.
/// </summary>
internal static class SelfTestDialogSize
{
    internal static bool TryRun(string[] args)
    {
        if (args.Length != 2 || args[0] != "--selftest-dialog-size") return false;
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
            if (Directory.Exists(folder)) throw new InvalidOperationException("Use a new dialog-size test folder.");
            Directory.CreateDirectory(folder);
            Settings.UseFolder(Path.Combine(folder, "settings"));
            CaptureLibrary.UseFolder(Path.Combine(folder, "library"));
            CaptureLibrary.BackgroundWork = false;
            CaptureSettings.OutputFolder = Directory.CreateDirectory(Path.Combine(folder, "pictures")).FullName;
            App.InitializeKit();
            LocaleManager.Apply(Locale.EnUS);
            ThemeManager.Apply(Theme.Dark);
            if (!CaptureLibrary.OpenAuto()) throw new InvalidOperationException("The scratch library did not open.");
            var main = window = new MainWindow { ShowActivated = false, Left = 40, Top = 40, Width = 1000, Height = 700, WindowStartupLocation = WindowStartupLocation.Manual };
            window.Show();
            await Task.Delay(400);

            var picture = BitmapSource.Create(60, 40, 96, 96, PixelFormats.Bgr24, null, new byte[60 * 40 * 3], 180);
            string clip = Path.Combine(folder, "clip.gif");
            using (var file = File.Create(clip))
            {
                var gif = new GifBitmapEncoder();
                gif.Frames.Add(BitmapFrame.Create(picture));
                gif.Save(file);
            }
            var dialogs = new (string Name, Action Open)[]
            {
                ("prompt", () => new PromptDialog("Rename collection", "Its captures stay where they are.", "Rename", "Holiday") { Owner = main }.ShowDialog()),
                ("password", () => new PromptDialog("Set a password", "Type it twice.", "Set", kind: PromptKind.NewPassword) { Owner = main }.ShowDialog()),
                ("question", () => new ConfirmDialog("Delete the capture?", "It can't be brought back.", "Delete", "Cancel") { Owner = main }.ShowDialog()),
                ("question-from-tray", () => new ConfirmDialog("Save failed", "The disk is full.", "Open", "OK").ShowDialog()),
                ("color", () => new ColorPickerDialog(main, Colors.Teal).ShowDialog()),
                ("redact", () => new RedactDialog(main, () => throw new NotSupportedException()).ShowDialog()),
                ("toolbar", main.TestOpenCustomizeToolbar),
                ("recording", () => new RecordingStorageDialog(clip).ShowDialog()),
                ("print", () => new PrintPreviewWindow(main, picture, "Dialog size").ShowDialog()),
                ("file", () => new FileDialog(FileDialogMode.Open) { Title = "Open" }.ShowDialog(main)),
                ("app-settings", main.ShowAppSettings),
                ("capture-settings", main.TestShowCaptureSettings),
                ("video-settings", main.TestShowVideoSettings),
                ("albums", main.TestShowAlbums),
            };
            var faults = new List<string>();
            var full = new Dictionary<string, Size>();
            var room = SystemParameters.WorkArea;
            foreach (double size in new[] { 1, 1.5, 2.5 })
            {
                main.ApplyAppScale(size);
                await Task.Delay(300);
                foreach (var (name, open) in dialogs)
                {
                    string label = $"{name} at {size * 100}%";
                    var before = Application.Current.Windows.Cast<Window>().ToHashSet();
                    _ = main.Dispatcher.BeginInvoke(open);
                    Window? dialog = null;
                    for (int i = 0; i < 100 && dialog == null; i++)
                    {
                        await Task.Delay(50);
                        dialog = Application.Current.Windows.Cast<Window>().FirstOrDefault(w => !before.Contains(w) && w.IsLoaded && w.IsVisible && w.ActualWidth > 100);
                    }
                    if (dialog == null) throw new InvalidOperationException($"{label}: it didn't open.");
                    await Task.Delay(600);
                    Judge(label, name, size, dialog);
                    Render(dialog, Path.Combine(folder, $"{name}-{size * 100}.png"));
                    dialog.Close();
                    for (int i = 0; i < 100 && Application.Current.Windows.Cast<Window>().Contains(dialog); i++) await Task.Delay(50);
                    if (Application.Current.Windows.Cast<Window>().Contains(dialog)) throw new InvalidOperationException($"{label}: it didn't close.");
                }
            }
            // The three that stay open follow a new app size, and the cards go home without it.
            foreach (var (name, open) in dialogs.Where(d => d.Name.EndsWith("-settings")))
            {
                main.ApplyAppScale(1);
                var before = Application.Current.Windows.Cast<Window>().ToHashSet();
                open();
                await Task.Delay(700);
                var dialog = Application.Current.Windows.Cast<Window>().Single(w => !before.Contains(w));
                foreach (double size in new[] { 1.5, 1, 1.25, 1 })
                {
                    main.ApplyAppScale(size);
                    await Task.Delay(400);
                    Judge($"{name}, open, at {size * 100}%", name, size, dialog);
                }
                main.ApplyAppScale(1.5);
                await Task.Delay(300);
                dialog.Close();
                await Task.Delay(700);
            }
            // On a narrow screen the card is drawn smaller before it cuts into its 420 wide column.
            main.SettingsWindowLimit = new Size(1000, 700);
            main.ApplyAppScale(2.5);
            foreach (var (name, open) in dialogs.Where(d => d.Name is "capture-settings" or "video-settings"))
            {
                open();
                await Task.Delay(700);
                var dialog = (SettingsCardWindow)(name == "capture-settings" ? main.TestCaptureSettingsWindow : main.TestVideoSettingsWindow)!;
                var column = Columns(dialog.Card).First();
                var at = column.TransformToAncestor(dialog.Card).TransformBounds(new Rect(column.RenderSize));
                report.Add($"{name} on a narrow screen: the column goes from {at.Left:0.#} to {at.Right:0.#} in a card {dialog.Card.ActualWidth:0.#} wide");
                if (at.Left < 8 || at.Right > dialog.Card.ActualWidth - 8) faults.Add($"{name} on a narrow screen cuts into its column.");
                dialog.Close();
                await Task.Delay(700);
            }
            main.SettingsWindowLimit = null;
            main.ApplyAppScale(1);
            foreach (string card in new[] { "CaptureSettingsCard", "VideoSettingsCard" })
                if (((FrameworkElement)main.FindName(card)).LayoutTransform is { Value.IsIdentity: false }) faults.Add($"{card} went home at another size.");
            main.ApplyAppScale(1);

            report.AddRange(faults.Select(f => "FAIL " + f));
            report.Add(faults.Count == 0 ? "result=ok" : $"result={faults.Count} faults");
            code = faults.Count == 0 ? 0 : 1;

            void Judge(string label, string name, double size, Window dialog)
            {
                double drawn = DialogScale.Drawn(dialog);
                Size now = new(dialog.ActualWidth, dialog.ActualHeight);
                report.Add($"{label}: {now.Width:0.#} by {now.Height:0.#}, drawn at {drawn * 100:0.#}%");
                if (size == 1)
                {
                    if (full.TryAdd(name, now)) { if (drawn != 1) faults.Add($"{label} is drawn at {drawn:0.###}."); }
                    else if (Math.Abs(now.Width - full[name].Width) > 1 || Math.Abs(now.Height - full[name].Height) > 1)
                        faults.Add($"{label} is {now.Width:0.#} by {now.Height:0.#}, not {full[name].Width:0.#} by {full[name].Height:0.#} as it opens.");
                    return;
                }
                Size was = full[name];
                // What the screen holds decides how large it gets. A list or a page gives way, and so does a card that scrolls.
                bool fits = was.Width * size <= room.Width && was.Height * size <= room.Height - 60;
                if (fits && Math.Abs(drawn - size) > 0.01) faults.Add($"{label} fits, but it is drawn at {drawn * 100:0.#}%.");
                if (drawn <= 1.01 && was.Width * 1.1 < room.Width && was.Height * 1.1 < room.Height) faults.Add($"{label} hasn't grown.");
                // Every line of text rounds to whole pixels at 100% and not above it, so a tall card adds up a few more.
                if (fits && (Math.Abs(now.Width - was.Width * size) > 3 || Math.Abs(now.Height - was.Height * size) > Math.Max(6, was.Height * size * 0.02)))
                    faults.Add($"{label} is {now.Width:0.#} by {now.Height:0.#}, not {was.Width * size:0.#} by {was.Height * size:0.#}.");
                if (now.Width > room.Width + 1 || now.Height > room.Height + 1 || dialog.Top < room.Top - 1 || dialog.Top + now.Height > room.Bottom + 1
                    || dialog.Left < room.Left - 1 || dialog.Left + now.Width > room.Right + 1)
                    faults.Add($"{label} leaves the screen ({dialog.Left:0},{dialog.Top:0} {now.Width:0} by {now.Height:0} in {room}).");
            }
        }
        catch (Exception ex) { report.Add(ex.ToString()); }
        finally
        {
            File.WriteAllLines(Path.Combine(folder, "dialog-size-report.txt"), report);
            window?.Close();
            App.Current.Shutdown(code);
        }
    }

    /// <summary>The columns of a settings card that never get narrower.</summary>
    private static IEnumerable<FrameworkElement> Columns(DependencyObject at)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++)
        {
            var child = VisualTreeHelper.GetChild(at, i);
            if (child is FrameworkElement { Width: 420 } column) yield return column;
            foreach (var inside in Columns(child)) yield return inside;
        }
    }

    private static void Render(Window dialog, string path)
    {
        var root = (FrameworkElement)VisualTreeHelper.GetChild(dialog, 0);
        var shot = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth), (int)Math.Ceiling(root.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        shot.Render(root);
        ImageOutput.SavePng(shot, path);
    }
}
