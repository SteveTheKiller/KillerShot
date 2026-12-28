using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShot.Scenes;
using KillerShot.Services;

namespace KillerShot.Shell;

/// <summary>A source that reaches past the edge of its scene, with a real mouse: its frame stays off the panels and bars, its
/// handles stay in reach, and a drag from one goes as far as the mouse. Then the list of scenes in four themes: it fades where it
/// goes on, and its button ends where the scene area does. It needs a desktop of its own.</summary>
internal static class SelfTestSceneFrame
{
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, int dx, int dy, uint data, IntPtr extra);

    internal static bool TryRun(string[] args)
    {
        if (args.Length != 2 || args[0] != "--selftest-scene-frame") return false;
        _ = RunAsync(Path.GetFullPath(args[1]));
        return true;
    }

    private static async Task Settled(int milliseconds)
    {
        await Task.Delay(milliseconds);
        await Application.Current.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
    }

    /// <summary>From one point on the screen by this many of its pixels.</summary>
    internal static async Task Drag(Point from, double x, double y)
    {
        SetCursorPos((int)from.X, (int)from.Y); await Settled(60);
        mouse_event(2, 0, 0, 0, IntPtr.Zero); await Settled(60);
        for (int i = 1; i <= 4; i++) { SetCursorPos((int)from.X + (int)(x * i / 4), (int)from.Y + (int)(y * i / 4)); await Settled(30); }
        mouse_event(4, 0, 0, 0, IntPtr.Zero); await Settled(60);
    }

    private static async Task RunAsync(string folder)
    {
        int failed = 0;
        var report = new List<string>();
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
            ThemeManager.Apply(Theme.Dark);
            ThemeManager.ApplyAccent(Theme.Dark, Accent.Teal);
            var window = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = 10, Top = 10, Width = 1240, Height = 790 };
            window.Show();
            window.Activate();
            await Task.Delay(800);
            void Say(string what, bool ok) { report.Add((ok ? "PASS " : "FAIL ") + what); if (!ok) failed++; }
            await window.TestSceneFrame(folder, Say);
            window.Close();
        }
        catch (Exception error) { failed++; report.Add("FAIL " + error); }
        try { File.WriteAllLines(Path.Combine(folder, "report.txt"), report); }
        finally { Application.Current.Shutdown(failed == 0 ? 0 : 1); }
    }
}

public partial class MainWindow
{
    internal async Task TestSceneFrame(string folder, Action<string, bool> say)
    {
        static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is T found) yield return found;
                foreach (var inside in All<T>(child)) yield return inside;
            }
        }
        var root = (FrameworkElement)Content;
        Rect In(FrameworkElement part) => new(part.TranslatePoint(new Point(0, 0), root), part.TranslatePoint(new Point(part.ActualWidth, part.ActualHeight), root));
        void Save(string name)
        {
            var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(TestRenderScene()) } };
            using var file = File.Create(Path.Combine(folder, name + ".png"));
            png.Save(file);
        }
        int[] Pixels(out int wide)
        {
            var picture = TestRenderScene();
            wide = picture.PixelWidth;
            var pixels = new int[picture.PixelWidth * picture.PixelHeight];
            picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);
            return pixels;
        }

        ShowScenes();
        for (int i = 0; i < 4; i++) Studio.Set.Add(CreateScene(SceneLayoutNames[0].Item1, "Scene " + (i + 1)));
        var scene = Studio.Set.Current!;
        // One source without a picture, so nothing moves on the page by itself.
        while (scene.Sources.Count > 1) scene.Sources.RemoveAt(0);
        var source = scene.Sources[0];
        Studio.Edited();
        var page = _scenesPage!;
        page.Select(source.Id);
        for (int i = 0; i < 100 && !page.Plate.Drawn; i++) await Task.Delay(100);
        var stage = page.Stage;
        var panel = (FrameworkElement)VisualTreeHelper.GetParent(page.Plate);

        async Task Put(double x, double y, double wide, double high)
        {
            source.Place = new(x, y, wide, high);
            Studio.Moved();
            stage.InvalidateVisual();
            await Task.Delay(120);
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        }
        foreach (double size in new[] { 1, 1.1, 1.25 })
            foreach (bool folded in new[] { false, true })
            {
                string at = $"{size * 100:0}%{(folded ? " folded" : "")}";
                ApplyAppScale(size);
                NavigationDock.IsMinimized = folded;
                await Task.Delay(900);
                var picture = In(stage);
                var gray = new Rect(In(ContentPane).TopLeft, new Point(In(panel).Left, In(ContentPane).Bottom));
                double zoom = VisualTreeHelper.GetDpi(this).DpiScaleX;
                await Put(.2, .2, .3, .3);
                var inside = Pixels(out int across);
                // The dial is drawn again after a new size, and a slow PC takes a while for that.
                await Task.Delay(2000);
                for (int i = 0; i < 20; i++)
                {
                    await Task.Delay(300);
                    var next = Pixels(out across);
                    bool still = next.AsSpan().SequenceEqual(inside);
                    inside = next;
                    if (still) break;
                }
                foreach (var (side, x, y) in new[] { ("right and bottom", .56, .58), ("left and top", -.27, -.25) })
                {
                    await Put(x, y, .7, .7);
                    var past = Pixels(out _);
                    Save($"{at.Replace("%", "")} {side}");
                    int strange = 0, caught = 0;
                    for (int i = 0; i < past.Length; i++)
                    {
                        double px = i % across / zoom, py = i / across / zoom;
                        // The list of scenes shows the scene itself, so it is left out.
                        if (px < gray.Left - 32 || (px >= gray.Left - 1 && px < gray.Right + 1 && py >= gray.Top - 1 && py < gray.Bottom + 1)) continue;
                        if (Enumerable.Range(0, 3).Any(c => Math.Abs((past[i] >> c * 8 & 255) - (inside[i] >> c * 8 & 255)) > 12)) strange++;
                    }
                    for (double px = 2; px < root.ActualWidth; px += 7)
                        for (double py = 2; py < root.ActualHeight; py += 7)
                            if (!gray.Contains(px, py) && ReferenceEquals(root.InputHitTest(new Point(px, py)), stage)) caught++;
                    say($"{at}: past the {side}, nothing of the frame is over a panel or a bar ({strange} pixels, caught at {caught} places)", strange == 0 && caught == 0);
                }

                async Task<double[]> Drag(double x, double y, double dx, double dy)
                {
                    var was = source.Place;
                    await SelfTestSceneFrame.Drag(root.PointToScreen(new Point(x, y)), dx * zoom, dy * zoom);
                    var now = source.Place;
                    return [(now.X - was.X) * picture.Width, (now.Y - was.Y) * picture.Height, (now.Width - was.Width) * picture.Width, (now.Height - was.Height) * picture.Height];
                }
                void Same(string what, double[] got, params double[] want) =>
                    say($"{at}: {what} ({string.Join(", ", got.Select(v => v.ToString("0.0")))})", got.Zip(want, (a, b) => Math.Abs(a - b) < 1.5).All(ok => ok));
                double right = gray.Right - 6, bottom = gray.Bottom - 6, left = gray.Left + 6, middle = picture.Top + picture.Height / 2, center = picture.Left + picture.Width / 2;
                await Put(.56, .3, .7, .4); Same("the right edge past the panel gets smaller by as much as the mouse moves", await Drag(right, middle, -60, 0), 0, 0, -60, 0);
                await Put(.56, .3, .7, .4); Same("and larger", await Drag(right, middle, 40, 0), 0, 0, 40, 0);
                await Put(.3, .56, .4, 1.4); Same("the bottom edge below the gray area", await Drag(center, bottom, 0, -48), 0, 0, 0, -48);
                await Put(-.4, .3, .75, .4); Same("the left edge past the gray area", await Drag(left, middle, 48, 0), 48, 0, -48, 0);
                await Put(.56, .58, .7, .7); Same("a source past both edges moves with the mouse", await Drag(picture.Left + picture.Width * .8, picture.Top + picture.Height * .8, 44, 12), 44, 12, 0, 0);
                await Put(.56, .56, .8, 1.4);
                var corner = await Drag(right, bottom, -40, -40);
                say($"{at}: the corner past both edges keeps the shape and doesn't jump ({string.Join(", ", corner.Select(v => v.ToString("0.0")))})",
                    corner[0] == 0 && corner[1] == 0 && corner[2] < 0 && corner[2] > -80 && corner[3] < 0 && corner[3] > -80);

                await Put(.56, .1, 1.2, 1.1);
                var slider = All<Slider>(panel).Where(s => s.IsVisible && s.Maximum > 1 && !page.Plate.IsAncestorOf(s))
                    .FirstOrDefault(s => root.InputHitTest(new Point(In(s).Left + In(s).Width * .8, In(s).Top + In(s).Height / 2)) is DependencyObject hit && s.IsAncestorOf(hit));
                if (slider == null) { say($"{at}: a slider under the frame is there to click", false); continue; }
                var place = source.Place;
                slider.Value = slider.Minimum;
                await Task.Delay(100);
                double least = slider.Value;
                await SelfTestSceneKeys.Click(slider, slider.ActualWidth * .8, slider.ActualHeight / 2);
                say($"{at}: a click on a slider under the frame moves it ({least:0} to {slider.Value:0}) and leaves the source alone", slider.Value > least && source.Place == place);
            }

        ApplyAppScale(1);
        NavigationDock.IsMinimized = false;
        Height = 560;
        foreach (Theme theme in new[] { Theme.Dark, Theme.Light, Theme.TrashPolka, Theme.SE98 })
        {
            ThemeManager.Apply(theme);
            if (theme != Theme.TrashPolka) ThemeManager.ApplyAccent(theme, theme == Theme.Light ? Accent.Magenta : Accent.Teal);
            await Task.Delay(900);
            double button = In(_sceneSidebar!.NewButton).Bottom, area = In(ContentPane).Bottom;
            say($"{theme}: New scene ends where the scene area does ({button:0.0}, {area:0.0})", Math.Abs(button - area) < .6);
            var scroll = All<ScrollViewer>(_sceneSidebar).First();
            say($"{theme}: the scenes scroll in a low window ({scroll.ScrollableHeight:0})", scroll.ScrollableHeight > 60);
            foreach (var (name, to) in new[] { ("top", 0.0), ("middle", scroll.ScrollableHeight / 2), ("end", scroll.ScrollableHeight) })
            {
                scroll.ScrollToVerticalOffset(to);
                await Task.Delay(300);
                Save($"list {theme} {name}");
                var stops = (((UIElement)scroll.Template.FindName("PART_ScrollContentPresenter", scroll)).OpacityMask as LinearGradientBrush)?.GradientStops;
                bool above = stops is { Count: > 0 } && stops[0].Color.A == 0, below = stops is { Count: > 0 } && stops[^1].Color.A == 0, fades = theme != Theme.SE98;
                say($"{theme}, {name}: the list of scenes fades only where it goes on", above == (fades && name != "top") && below == (fades && name != "end"));
            }
        }
    }
}
