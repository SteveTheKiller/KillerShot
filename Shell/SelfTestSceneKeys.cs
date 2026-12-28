using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShot.Scenes;
using KillerShot.Services;

namespace KillerShot.Shell;

/// <summary>Space and the numbers on the Scenes page with a real mouse and real keys, after a click on each kind of control and
/// after Tab, and the mark around the lever and the release in four themes. It needs a desktop of its own.</summary>
internal static class SelfTestSceneKeys
{
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, int dx, int dy, uint data, IntPtr extra);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, IntPtr extra);

    internal static bool TryRun(string[] args)
    {
        if (args.Length != 2 || args[0] != "--selftest-scene-keys") return false;
        _ = RunAsync(Path.GetFullPath(args[1]));
        return true;
    }

    internal static async Task Click(Visual on, double x, double y)
    {
        var at = on.PointToScreen(new Point(x, y));
        SetCursorPos((int)at.X, (int)at.Y);
        await Task.Delay(80);
        mouse_event(2, 0, 0, 0, IntPtr.Zero);
        mouse_event(4, 0, 0, 0, IntPtr.Zero);
        await Arrived();
    }

    internal static Task Click(FrameworkElement on) => Click(on, on.ActualWidth / 2, on.ActualHeight / 2);

    internal static async Task Press(Key key, params Key[] held)
    {
        // WPF asks which keys are down now, not when the key came. So they stay down until it has been dealt with.
        foreach (var k in held) keybd_event((byte)KeyInterop.VirtualKeyFromKey(k), 0, 0, IntPtr.Zero);
        byte code = (byte)KeyInterop.VirtualKeyFromKey(key);
        keybd_event(code, 0, 0, IntPtr.Zero);
        await Arrived();
        keybd_event(code, 0, 2, IntPtr.Zero);
        foreach (var k in held) keybd_event((byte)KeyInterop.VirtualKeyFromKey(k), 0, 2, IntPtr.Zero);
        await Arrived();
    }

    /// <summary>A slow PC that draws a live scene gets to its keys late. Below input, the queue has none left.</summary>
    private static async Task Arrived()
    {
        await Task.Delay(150);
        await Application.Current.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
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
            var window = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = 60, Top = 40, Width = 1400, Height = 790 };
            window.Show();
            window.Activate();
            await Task.Delay(800);
            void Say(string what, bool ok) { report.Add((ok ? "PASS " : "FAIL ") + what); if (!ok) failed++; }
            await window.TestSceneKeys(folder, Say);
            window.Close();
        }
        catch (Exception error) { failed++; report.Add("FAIL " + error); }
        try { File.WriteAllLines(Path.Combine(folder, "report.txt"), report); }
        finally { Application.Current.Shutdown(failed == 0 ? 0 : 1); }
    }
}

public partial class MainWindow
{
    internal async Task TestSceneKeys(string folder, Action<string, bool> say)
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
        ShowScenes();
        Studio.Set.Add(CreateScene(SceneLayoutNames[0].Item1, "One"));
        Studio.Set.Add(CreateScene(SceneLayoutNames[0].Item1, "Two"));
        Studio.Edited();
        CaptureSettings.SceneDelaySeconds = 10;
        ApplySceneBar();
        var page = _scenesPage!;
        var plate = page.Plate;
        page.Select(Studio.Set.Current!.Sources[^1].Id);
        for (int i = 0; i < 100 && !plate.Drawn; i++) await Task.Delay(100);
        await Task.Delay(400);
        ListBoxItem SceneRow(int at) => All<ListBoxItem>(_sceneSidebar!).ElementAt(at);
        ListBoxItem Source() => All<ListBoxItem>(page).First(r => r.IsVisible);
        CheckBox Box() => All<CheckBox>(page).First(c => c.IsVisible && c.IsEnabled);
        int At() => Studio.Set.Scenes.IndexOf(Studio.Set.Current!) + 1;

        async Task Shoots(string what)
        {
            await SelfTestSceneKeys.Press(Key.Space);
            say($"Space takes the picture after a click on {what} ({Keyboard.FocusedElement?.GetType().Name})", CountingDown);
            await SelfTestSceneKeys.Press(Key.Escape);
        }
        await SelfTestSceneKeys.Click(SceneRow(0)); await Shoots("a scene");
        await SelfTestSceneKeys.Click(Source()); await Shoots("a source");
        var box = Box();
        bool? was = box.IsChecked;
        await SelfTestSceneKeys.Click(box);
        bool? flipped = Box().IsChecked;
        await Shoots("a checkbox");
        say($"and the box stays as the click left it ({was}, {flipped}, {Box().IsChecked})", was != flipped && Box().IsChecked == flipped);
        await SelfTestSceneKeys.Click(plate, 35, 74);
        say($"a click on the dial sets it and takes no keyboard ({CaptureSettings.SceneDelaySeconds})", CaptureSettings.SceneDelaySeconds == 5 && !plate.Timer.IsKeyboardFocused && plate.Marked == null);
        await Shoots("the dial");
        await SelfTestSceneKeys.Click(plate.Release);
        say("a click on the release takes the picture and marks nothing", CountingDown && plate.Marked == null);
        await SelfTestSceneKeys.Press(Key.Space);
        say("Space during the count calls it off and starts no other", !CountingDown);

        await SelfTestSceneKeys.Click(SceneRow(1)); await SelfTestSceneKeys.Press(Key.D1); say("1 after a click on a scene", At() == 1);
        await SelfTestSceneKeys.Click(Source()); await SelfTestSceneKeys.Press(Key.D2); say("2 after a click on a source", At() == 2);
        await SelfTestSceneKeys.Click(plate, 35, 74); await SelfTestSceneKeys.Press(Key.NumPad1); say("1 on the number pad after a click on the dial", At() == 1);
        await SelfTestSceneKeys.Press(Key.D2, Key.LeftCtrl, Key.LeftAlt); say("Ctrl+Alt+2 still works", At() == 2);
        await SelfTestSceneKeys.Press(Key.D9); say("9 does nothing without a ninth scene", At() == 2);
        var typing = new TextBox { Width = 200 };
        page.Actions.Children.Add(typing);
        await Task.Delay(150);
        await SelfTestSceneKeys.Click(typing);
        await SelfTestSceneKeys.Press(Key.D1); await SelfTestSceneKeys.Press(Key.Space);
        say($"a text box gets both ({typing.Text})", typing.Text == "1 " && At() == 2 && !CountingDown);
        page.Actions.Children.Remove(typing);

        async Task<bool> TabTo(Func<bool> there)
        {
            for (int i = 0; i < 80 && !there(); i++) await SelfTestSceneKeys.Press(Key.Tab);
            return there();
        }
        page.Select(Studio.Set.Current!.Sources[^1].Id);
        await Task.Delay(200);
        page.Stage.Focus();
        say("Tab gets to a checkbox", await TabTo(() => Keyboard.FocusedElement is CheckBox));
        if (Keyboard.FocusedElement is CheckBox tabbed)
        {
            was = tabbed.IsChecked;
            await SelfTestSceneKeys.Press(Key.Space);
            say("where Space works the box", tabbed.IsChecked != was && !CountingDown);
        }
        say("Tab gets to the lever and marks it", await TabTo(() => plate.Timer.IsKeyboardFocused) && ReferenceEquals(plate.Marked, plate.Timer));
        async Task Pictures(string part)
        {
            foreach (Theme theme in new[] { Theme.Dark, Theme.Light, Theme.TrashPolka, Theme.SE98 })
            {
                ThemeManager.Apply(theme);
                if (theme != Theme.TrashPolka) ThemeManager.ApplyAccent(theme, Accent.Teal);
                for (int i = 0; i < 100 && !plate.Drawn; i++) await Task.Delay(100);
                await Task.Delay(500);
                var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(TestRenderScene()) } };
                using var file = File.Create(Path.Combine(folder, $"{part}-{theme}.png"));
                png.Save(file);
            }
        }
        await Pictures("lever");
        await SelfTestSceneKeys.Press(Key.Space);
        say("Space on the lever is not the shutter", !CountingDown);
        say("Tab gets to the release and marks it", await TabTo(() => plate.Release.IsKeyboardFocused) && ReferenceEquals(plate.Marked, plate.Release));
        await Pictures("release");
        await SelfTestSceneKeys.Press(Key.Space);
        say("Space on the release presses it once", CountingDown);
        await SelfTestSceneKeys.Press(Key.Escape);
        await SelfTestSceneKeys.Click(Source());
        say("a click takes the mark away", plate.Marked == null);
    }
}
