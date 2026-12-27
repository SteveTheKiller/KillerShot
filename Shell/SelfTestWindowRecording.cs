using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using KillerShot.Capture;
using KillerShot.Native;
using KillerShot.Services;
using KillerShot.Video;
using CaptureMode = KillerShot.Capture.CaptureMode;

namespace KillerShot.Shell;

/// <summary>Records a real red window with a green one lying over it, through the picker and on its own, and
/// looks at the frames while the window is covered, moved, resized, minimized, hidden and closed.</summary>
internal static class SelfTestWindowRecording
{
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);

    private static readonly Color Red = Color.FromRgb(230, 20, 20), Green = Color.FromRgb(20, 230, 20), Blue = Color.FromRgb(20, 20, 230), Yellow = Color.FromRgb(230, 230, 20);
    private static readonly List<string> Report = [];
    private static bool _failed;

    internal static bool TryRun(string[] args)
    {
        if (args.Length != 3 || args[0] != "--selftest-window-recording") return false;
        _ = RunAsync(Path.GetFullPath(args[1]), args[2]);
        return true;
    }

    private static async Task RunAsync(string folder, string scenario)
    {
        Directory.CreateDirectory(folder);
        try
        {
            Settings.UseFolder(Path.Combine(folder, "settings"));
            VideoSettings.OutputFolder = Path.Combine(folder, "videos");
            App.InitializeKit();
            LocaleManager.Apply(Locale.EnUS);
            VideoSettings.Sound = SoundSource.None;
            VideoSettings.Countdown = VideoSettings.CopyFile = VideoSettings.Notify = VideoSettings.IncludeCursor = false;
            VideoSettings.Format = "mp4";
            CaptureSettings.DelaySeconds = 0;
            SetCursorPos(5, 5);
            switch (scenario)
            {
                case "picked": await PickedAsync(); break;
                case "itself": await ItselfAsync(); break;
                case "chrome": await ChromeAsync(); break;
                case "scene": await SceneAsync(); break;
                default: throw new ArgumentException("Unknown window recording scenario.");
            }
        }
        catch (Exception error) { Check("the checks ran", false, error.ToString()); }
        Report.Insert(0, (_failed ? "FAIL: " : "PASS: ") + scenario);
        File.WriteAllLines(Path.Combine(folder, "window-recording-report.txt"), Report);
        App.Instance.Shutdown(_failed ? 1 : 0);
    }

    private static void Check(string what, bool ok, string detail = "")
    {
        Report.Add((ok ? "  ok    " : "  FAIL  ") + what + (detail.Length > 0 ? ": " + detail : ""));
        _failed |= !ok;
    }

    private static Window Plain(string title, Color color, double left, double top, double width, double height) => new()
    {
        Title = title, Left = left, Top = top, Width = width, Height = height, ShowActivated = false,
        Content = new Border { Background = new SolidColorBrush(color) },
    };

    /// <summary>A red window with a green one over most of it, as another program's window would lie there.</summary>
    private static async Task<(Window Target, Window Cover, IntPtr Handle)> CoveredAsync()
    {
        var target = Plain("KillerShot recording target", Red, 120, 120, 600, 420);
        target.Show();
        var cover = Plain("KillerShot recording cover", Green, 220, 220, 640, 420);
        cover.Topmost = true;
        cover.Show();
        await Task.Delay(600);
        return (target, cover, new WindowInteropHelper(target).Handle);
    }

    /// <summary>Keeps the last frame and counts how much of it is one color.</summary>
    private sealed class Frames : IVideoSink
    {
        private byte[] _last = [];
        internal int Width, Height, Count;
        internal bool Finished;
        public Task StartAsync(int width, int height, int fps) { (Width, Height) = (width, height); return Task.CompletedTask; }
        public void AddFrame(byte[] bgra, TimeSpan timestamp) { lock (this) { _last = (byte[])bgra.Clone(); Count++; } }
        public Task FinishAsync(TimeSpan duration) { Finished = true; return Task.CompletedTask; }
        public void Dispose() { }

        internal int Of(Color color)
        {
            lock (this)
            {
                int found = 0;
                for (int i = 0; i < _last.Length; i += 4)
                    if (Math.Abs(_last[i] - color.B) < 40 && Math.Abs(_last[i + 1] - color.G) < 40 && Math.Abs(_last[i + 2] - color.R) < 40) found++;
                return found;
            }
        }

        internal Color At(int x, int y) { lock (this) { int i = (y * Width + x) * 4; return Color.FromRgb(_last[i + 2], _last[i + 1], _last[i]); } }
        internal string Seen => $"red={Of(Red)} green={Of(Green)} blue={Of(Blue)} yellow={Of(Yellow)} of {Width}x{Height}, frame {Count}";
        internal int Size => Width * Height;
    }

    private static async Task Until(Func<bool> done, int milliseconds = 5000)
    {
        for (int i = 0; i < milliseconds / 20 && !done(); i++) await Task.Delay(20);
    }

    // The whole way a person goes: the recording shortcut, Window in the bar, the window, Enter.
    private static async Task PickedAsync()
    {
        var (target, cover, handle) = await CoveredAsync();
        WindowCapture.AllowOwnWindow(handle, true);
        using var tray = new TrayHost();
        var frames = new Frames();
        var warnings = new List<string>();
        var controller = new VideoController(tray, sinkFactory: path => { File.WriteAllText(path, "frames"); return frames; }, showWarning: (_, message) => warnings.Add(message))
        {
            AskStorage = _ => (RecordingStorage.Folder, false)
        };
        var capture = new CaptureController(tray, controller)
        {
            Freeze = cursor =>
            {
                var all = FrozenDesktop.Capture(cursor);
                return new FrozenDesktop(all.Bounds, all.CopyPixels(all.Bounds).Pixels, all.Monitors, all.Windows.Where(w => w.Handle == handle).ToList(), all.TopWindows);
            }
        };
        Task picking = capture.StartVideo(false);
        await Until(() => Application.Current.Windows.OfType<CaptureBar>().Any());
        var bar = Application.Current.Windows.OfType<CaptureBar>().Single();
        var modes = Visuals(bar).OfType<ComboBox>().Single();
        modes.SelectedItem = modes.Items.OfType<ComboBoxItem>().Single(i => Equals(i.Tag, CaptureMode.Window));
        var overlay = Application.Current.Windows.Cast<Window>().First(w => w.GetType().Name.Contains("Overlay"));
        foreach (var key in new[] { Key.Right, Key.Enter })
            overlay.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(overlay), 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        await picking.WaitAsync(TimeSpan.FromSeconds(10));
        Check("recording started", controller.IsRecording, string.Join("; ", warnings));
        await Until(() => frames.Count >= 10);
        Check("the recording shows the window", frames.Of(Red) > frames.Size * 8 / 10, frames.Seen);
        Check("and nothing of the one over it", frames.Of(Green) == 0, frames.Seen);
        await controller.StopAsync(false).WaitAsync(TimeSpan.FromSeconds(10));
        Check("no warning", warnings.Count == 0, string.Join("; ", warnings));
        cover.Close();
        target.Close();
    }

    private static IEnumerable<DependencyObject> Visuals(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Visuals(VisualTreeHelper.GetChild(root, i))) yield return child;
    }
    // A window in a scene is read the same way, but it is looked up by what it was, and it says when it is gone.
    private static async Task SceneAsync()
    {
        var (target, cover, handle) = await CoveredAsync();
        var wanted = new Scenes.WindowTarget(Win32.ProcessName(handle) ?? "", Win32.ClassName(handle), Win32.WindowTitle(handle), handle, Environment.ProcessId);
        using var feed = new Scenes.WindowFeed(wanted.ToString());
        feed.Start();
        string Seen()
        {
            if (feed.Latest() is not { } picture) return $"nothing, {feed.State} {feed.LastError}";
            int red = 0, green = 0, clear = 0;
            for (int i = 0; i < picture.Pixels.Length; i += 4)
            {
                if (picture.Pixels[i + 3] != 255) clear++;
                if (Math.Abs(picture.Pixels[i + 2] - Red.R) < 40 && picture.Pixels[i + 1] < 60) red++;
                if (Math.Abs(picture.Pixels[i + 1] - Green.G) < 40 && picture.Pixels[i + 2] < 60) green++;
            }
            return $"{picture.Width}x{picture.Height} {(red > picture.Width * picture.Height * 0.85 ? "red" : "not red")} green={green} clear={(clear < 200 ? "corners" : clear)}";
        }
        string Whole() => WindowCapture.FrameBounds(handle) is { } frame ? $"{frame.Width}x{frame.Height} red green=0 clear=corners" : "no window";
        await Until(() => Seen() == Whole());
        Check("a window in a scene stays free of what covers it", Seen() == Whole(), Seen());
        (target.Width, target.Height) = (420, 300);
        await Until(() => Seen() == Whole());
        Check("it follows the window's size", Seen() == Whole(), Seen());
        string before = Seen();
        target.WindowState = WindowState.Minimized;
        await Task.Delay(1500);
        Check("minimized, it keeps its picture", Seen() == before && feed.State == Scenes.FeedState.Live, Seen());
        target.WindowState = WindowState.Normal;
        await Until(() => Seen() == Whole());
        target.Close();
        await Until(() => feed.State == Scenes.FeedState.Failed);
        Check("closed, it says so", feed is { State: Scenes.FeedState.Failed, Problem: Scenes.FeedProblem.Missing }, $"{feed.State} {feed.Problem}");
        cover.Close();
    }


    private static async Task<(Recorder Recorder, Frames Frames, WindowGrabber Live)> RecordAsync(IntPtr handle, bool cursor)
    {
        var frame = WindowCapture.FrameBounds(handle)!.Value;
        var video = new Win32.RECT(frame.Left, frame.Top, frame.Left + (frame.Width & ~1), frame.Top + (frame.Height & ~1));
        var live = WindowGrabber.Start(new RecordedWindow(handle, frame, frame), video, cursor);
        var frames = new Frames();
        var recorder = new Recorder(video, frames, 30, cursor, grabberFactory: () => live.WhenReady());
        await recorder.StartAsync();
        return (recorder, frames, live);
    }

    private static async Task ItselfAsync()
    {
        var (target, cover, handle) = await CoveredAsync();
        var (recorder, frames, _) = await RecordAsync(handle, cursor: false);
        int full = 0;
        async Task Look(string what, Func<bool> wanted, int wait = 700)
        {
            int before = frames.Count;
            await Task.Delay(wait);
            Check(what, wanted() && !recorder.HasFailed && frames.Count > before, frames.Seen);
        }
        bool Clean() => frames.Of(Green) == 0;
        await Look("covered", () => { full = frames.Of(Red); return Clean() && full > frames.Size * 8 / 10; });
        async Task Menu(string when)
        {
            var menu = new ContextMenu { Placement = PlacementMode.Absolute, HorizontalOffset = 180, VerticalOffset = 260, PlacementTarget = target };
            menu.Items.Add(new MenuItem { Header = new Border { Background = new SolidColorBrush(Yellow), Width = 200, Height = 80 } });
            target.Activate();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            menu.IsOpen = true;
            await Until(() => frames.Of(Yellow) > 0);
            Report.Add($"        the menu showed after {clock.ElapsedMilliseconds} ms");
            await Look($"a menu it opens {when} is in it", () => Clean() && frames.Of(Yellow) > 200 * 80 * 9 / 10, 1200);
            menu.IsOpen = false;
            await Look("and gone once closed", () => Clean() && frames.Of(Yellow) == 0 && frames.Of(Red) == full);
        }
        await Menu("first");
        await Look("still for longer than the limit for missing frames", () => Clean() && frames.Of(Red) == full, 2500);

        (target.Left, target.Top) = (420, 60);
        await Look("moved", () => Clean() && frames.Of(Red) == full);
        target.Left = -200;
        await Look("partly off the screen", () => Clean() && frames.Of(Red) == full);
        target.Left = 120;

        (target.Width, target.Height) = (320, 240);
        await Look("made smaller", () => Clean() && frames.Of(Red) is > 320 * 180 and < 320 * 240 && frames.At(4, 4) == Colors.Black && frames.Of(Red) > 0 && Near(frames.At(frames.Width / 2, frames.Height / 2 + 10), Red));
        (target.Width, target.Height) = (1100, 500);
        await Look("made larger", () => Clean() && Near(frames.At(frames.Width / 2, frames.Height / 2 + 10), Red) && frames.At(frames.Width / 2, 4) == Colors.Black);
        target.WindowState = WindowState.Maximized;
        await Look("maximized", () => Clean() && Near(frames.At(frames.Width / 2, frames.Height / 2 + 10), Red));
        target.WindowState = WindowState.Normal;
        (target.Left, target.Top, target.Width, target.Height) = (120, 120, 600, 420);
        await Look("back to its size", () => Clean() && frames.Of(Red) == full);

        // Its own menu and dialogs belong to it. They are its windows, not a part of its picture.
        await Menu("after it was resized");

        var dialog = Plain("KillerShot recording dialog", Blue, 200, 200, 260, 180);
        dialog.Owner = target;
        dialog.Show();
        await Look("a dialog it opens is in it", () => Clean() && frames.Of(Blue) > 230 * 130, 1200);
        int blue = frames.Of(Blue);
        dialog.Left = 300;
        await Look("and moves with it", () => Clean() && frames.Of(Blue) == blue);
        target.WindowState = WindowState.Minimized;
        await Look("minimized, it keeps its last picture", () => Clean() && frames.Of(Red) + frames.Of(Blue) > full * 9 / 10, 2500);
        ((Border)target.Content).Background = new SolidColorBrush(Yellow);
        target.WindowState = WindowState.Normal;
        // The icon in its title bar has a few red pixels of its own.
        await Look("restored, it is live again", () => Clean() && frames.Of(Yellow) > frames.Size / 2 && frames.Of(Red) < 200, 1200);
        dialog.Close();
        ((Border)target.Content).Background = new SolidColorBrush(Red);
        await Look("the dialog is gone once closed", () => Clean() && frames.Of(Blue) == 0 && frames.Of(Red) == full);

        // A dialog that draws its own shadow is half see-through around the edge, not framed in black.
        var card = new Window
        {
            Owner = target, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ShowActivated = false,
            Left = 200, Top = 220, Width = 260, Height = 180, ShowInTaskbar = false,
            Content = new Border { Margin = new Thickness(40), Background = new SolidColorBrush(Blue) },
        };
        card.Show();
        await Look("a dialog's clear edge shows the window under it", () => Clean() && frames.Of(Blue) > 170 * 90 && frames.Of(Red) + frames.Of(Blue) == full, 1200);
        card.Close();

        target.Hide();
        await Look("hidden, it keeps its last picture", () => Clean() && frames.Of(Red) > full / 2, 1500);
        target.Show();
        await Look("shown, it is live again", () => Clean() && frames.Of(Red) == full, 1200);

        await recorder.StopAsync();
        Report.Add($"  {frames.Count} frames, {recorder.Dropped} dropped");

        foreach (bool cursor in new[] { true, false })
        {
            var (second, seen, _) = await RecordAsync(handle, cursor);
            await Task.Delay(400);
            var bounds = WindowCapture.FrameBounds(handle)!.Value;
            SetCursorPos(bounds.Left + 40, bounds.Top + 200);
            await Task.Delay(500);
            int off = full - seen.Of(Red);
            Check(cursor ? "the pointer is in it" : "the pointer is left out when it is off", cursor == off > 20, $"{off} pixels");
            // Over the cover, so over another program's window.
            SetCursorPos(bounds.Left + 300, bounds.Top + 300);
            await Task.Delay(500);
            Report.Add($"        over the window that covers it: {full - seen.Of(Red)} pixels");
            await second.StopAsync();
        }
        SetCursorPos(5, 5);

        var (third, last, _) = await RecordAsync(handle, cursor: false);
        await Task.Delay(500);
        int kept = last.Count;
        target.Close();
        await Until(() => third.HasFailed);
        string? said = null;
        try { await third.StopAsync(); }
        catch (InvalidOperationException error) { said = error.Message; }
        Check("closed, the recording ends and is kept", last.Finished && third.IsFinalized && last.Count >= kept && kept > 5, $"{last.Count} frames");
        Check("and says why", said == LocaleManager.Loc("Str_Record_WindowClosed") && said.Contains(' '), said ?? "nothing");
        cover.Close();
    }

    private static bool Near(Color a, Color b) => Math.Abs(a.R - b.R) < 40 && Math.Abs(a.G - b.G) < 40 && Math.Abs(a.B - b.B) < 40;

    // The frame and the bar around it, the countdown and the file, with the real encoder.
    private static async Task ChromeAsync()
    {
        var (target, cover, handle) = await CoveredAsync();
        VideoSettings.Countdown = true;
        using var tray = new TrayHost();
        var warnings = new List<string>();
        var controller = new VideoController(tray, showWarning: (_, message) => warnings.Add(message)) { AskStorage = _ => (RecordingStorage.Folder, false) };
        var own = Application.Current.Windows.Cast<Window>().ToHashSet();
        var frame = WindowCapture.FrameBounds(handle)!.Value;
        var picked = new RecordedWindow(handle, frame, frame);
        Task starting = controller.StartAsync(frame, window: picked);
        await Until(() => Application.Current.Windows.Cast<Window>().Count(w => !own.Contains(w)) >= 2);
        var made = Application.Current.Windows.Cast<Window>().Where(w => !own.Contains(w)).ToList();
        var outline = made.Single(w => w.Content is Border { Child: null });
        var bar = made.Single(w => w != outline);
        Win32.RECT Around(Window w) { Win32.GetWindowRect(new WindowInteropHelper(w).Handle, out var r); return r; }
        void Framed(string what)
        {
            var around = Around(outline);
            var now = WindowCapture.FrameBounds(handle)!.Value;
            int p = CaptureChromeWindows.FramePx;
            Check(what, outline.IsVisible && Math.Abs(around.Left - now.Left + p) <= 1 && Math.Abs(around.Top - now.Top + p) <= 1 && Math.Abs(around.Right - now.Right - p) <= 1 && Math.Abs(around.Bottom - now.Bottom - p) <= 1, $"frame {around}, window {now}, bar {Around(bar)}");
        }
        await Task.Delay(400);
        Framed("the frame is around the window during the countdown");
        (target.Left, target.Top) = (300, 60);
        await Task.Delay(300);
        Framed("and follows it");
        // Minimized before the first frame: the picture from the countdown is what it starts with.
        target.WindowState = WindowState.Minimized;
        await Task.Delay(300);
        Check("the frame is away while the window is minimized", !outline.IsVisible && bar.IsVisible);
        await starting.WaitAsync(TimeSpan.FromSeconds(15));
        Check("a window minimized in the countdown still records", controller.IsRecording && warnings.Count == 0, string.Join("; ", warnings));
        await Task.Delay(1500);
        Check("and keeps recording", controller.IsRecording && !outline.IsVisible, string.Join("; ", warnings));
        target.WindowState = WindowState.Normal;
        await Task.Delay(700);
        Framed("the frame is back with the window");
        (target.Width, target.Height) = (700, 460);
        await Task.Delay(500);
        Framed("and takes its new size");
        var under = Around(bar);
        var place = WindowCapture.FrameBounds(handle)!.Value;
        Check("the bar is under the window", under.Top >= place.Bottom && under.Top < place.Bottom + 40, $"bar {under}, window {place}");
        controller.TogglePause();
        (target.Left, target.Top) = (200, 100);
        await Task.Delay(300);
        Framed("paused, the frame still follows");
        controller.TogglePause();
        await Task.Delay(300);
        target.Close();
        await Until(() => !controller.IsRecording, 15000);
        await Until(() => warnings.Count > 0);
        Check("closing the window ends the recording", !controller.IsRecording);
        Check("the video is saved", controller.LastVideoPath is { } saved && new FileInfo(saved).Length > 1000, controller.LastVideoPath ?? "no file");
        Check("and it says why it ended", warnings is [var only] && only.Contains(LocaleManager.Loc("Str_Record_WindowClosed")), string.Join(" / ", warnings));
        Check("the frame and the bar are gone", !Application.Current.Windows.Cast<Window>().Any(made.Contains));

        // A recording of a part of the screen keeps its frame where it was, whatever moves in it.
        VideoSettings.Countdown = false;
        warnings.Clear();
        own = Application.Current.Windows.Cast<Window>().ToHashSet();
        await controller.StartAsync(new Win32.RECT(100, 100, 500, 400));
        await Task.Delay(500);
        outline = Application.Current.Windows.Cast<Window>().Single(w => !own.Contains(w) && w.Content is Border { Child: null });
        var still = Around(outline);
        Check("a region's frame is around the region", still is { Left: 97, Top: 97, Right: 503, Bottom: 403 }, still.ToString());
        await controller.StopAsync(false).WaitAsync(TimeSpan.FromSeconds(15));
        Check("and it is saved", warnings.Count == 0 && File.Exists(controller.LastVideoPath), string.Join(" / ", warnings));
        cover.Close();
    }
}
