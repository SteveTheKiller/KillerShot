using System.IO;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShot.Capture;
using KillerShot.Editor;
using KillerShot.Native;
using KillerShot.Services;

namespace KillerShot.Shell;

/// <summary>Runs one capture at a time: freeze the desktop, pick the pixels for the mode,
/// then copy to the clipboard. A cancelled capture produces no output and no clipboard change.</summary>
internal sealed partial class CaptureController
{
    private readonly TrayHost _tray;
    private readonly VideoController? _video;
    private bool _busy;
    internal bool IsBusy => _busy;

    public BitmapSource? Last { get; private set { field = value; _tray.MenuChanged(); } }

    /// <summary>Raised on the UI thread with each finished capture and when it was taken. With
    /// Scan every capture on, the last argument is the scanned document, its redaction boxes
    /// already in place, so the editor opens it as is instead of scanning again.</summary>
    public event Action<BitmapSource, DateTime, string?, bool, EditorDocument?>? Captured;

    /// <summary>How Scan every capture reads a new capture. Self-tests supply a reader they control.</summary>
    internal Func<BitmapSource, Task<IReadOnlyList<IReadOnlyList<OcrWord>>?>> ReadWordsAsync { get; set; } = TextRecognition.ReadWordsAsync;

    /// <summary>Self-tests only: receives the picture in place of the system clipboard.</summary>
    internal Action<BitmapSource, string?>? CopyForTest { get; set; }

    /// <summary>The file the last capture was saved to, when saving to the folder is on.</summary>
    public string? LastSavedPath { get; private set; }

    /// <summary>Hides the editor before the desktop is frozen; returns how to bring it back.</summary>
    public Func<Task<Action?>>? HideEditor { get; set; }

    /// <summary>How the desktop is frozen for a selection. Self-tests supply a synthetic desktop
    /// so they do not depend on the machine's display or its screen-capture stack.</summary>
    internal Func<bool, FrozenDesktop> Freeze { get; set; } = FrozenDesktop.Capture;

    private static string Loc(string key) => LocaleManager.Loc(key);

    public CaptureController(TrayHost tray, VideoController? video = null)
    {
        _tray = tray;
        _video = video;
        _tray.CaptureRequested += (action, mode, fg) =>
        {
            if (action == ShortcutAction.Video) App.Instance.Video?.Toggle(fromShortcut: true);
            else if (action == ShortcutAction.RepeatRegion) _ = RepeatRegion(fromShortcut: true);
            else if (action == ShortcutAction.Interval) ToggleInterval();
            else if (action == ShortcutAction.ScenePicture) App.Instance.TakeScenePicture();
            else if (action is { } shortcut) _ = StartFromShortcut(shortcut, fg);
            else _ = RunAsync(null, mode, fg);
        };
        _tray.SaveLastRequested += SaveLast;
        _tray.PrintLastRequested += PrintLast;
        _tray.HasLastCapture = () => Last != null;
        _tray.RegionItems = RegionTiles;
        RegionMemory.Changed += _tray.MenuChanged;
        IntervalChanged += _tray.MenuChanged;
        // Once startup settles, so the first Print Screen opens the selector as fast as later ones.
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(RegionSelector.Warm));
    }

    /// <summary>Starts a capture from the editor or the tray menu.</summary>
    public Task Start(CaptureMode? mode = null) => RunAsync(null, mode, IntPtr.Zero);

    public Task StartFromShortcut(ShortcutAction action, IntPtr foreground) => RunAsync(action, null, foreground);

    public Task StartVideo(bool fromShortcut) => RunAsync(fromShortcut ? ShortcutAction.Video : null, CaptureMode.Region, IntPtr.Zero, video: true);

    internal static CaptureMode Resolve(ShortcutAction? action, CaptureMode? mode)
    {
        var wanted = mode ?? action switch
        {
            ShortcutAction.Window => CaptureMode.Window,
            ShortcutAction.Monitor => CaptureMode.Monitor,
            ShortcutAction.AllMonitors => CaptureMode.AllMonitors,
            _ => CaptureSettings.LastMode is CaptureMode.Qr ? CaptureMode.Region : CaptureSettings.LastMode,
        };
        return CaptureChoices.Offered(wanted) ? wanted : CaptureMode.Region;
    }

    private Action? _drop;
    private bool _leaving;

    /// <summary>Exit ends a capture first. One that still waits for its delay or for the user is dropped, and one that
    /// is already taken goes where it should. A question it asks, such as where to save, stays open past the wait and Exit
    /// can be chosen again.</summary>
    internal async Task EndForExitAsync()
    {
        _leaving = true;
        try
        {
            StopInterval();
            _drop?.Invoke();
            for (long until = Environment.TickCount64 + 30_000; _busy && Environment.TickCount64 < until;) await Task.Delay(50);
        }
        finally { _leaving = false; }
    }

    /// <summary>Waits for something Exit can call off with <paramref name="drop"/>.</summary>
    private async Task<T> Waiting<T>(Task<T> answer, Action drop)
    {
        _drop = drop;
        if (_leaving) drop();
        try { return await answer; }
        finally { _drop = null; }
    }

    private async Task RunAsync(ShortcutAction? action, CaptureMode? requested, IntPtr foreground, bool video = false,
        Win32.RECT? fixedRegion = null, bool interval = false)
    {
        if (_busy || (_video ?? App.Instance.Video)?.IsRecording == true) return;
        _busy = true;
        Action? restore = null;
        try
        {
            var mode = Resolve(action, requested);
            // A global shortcut preserves the desktop, including the editor's open menus.
            // Commands started inside the editor hide it before capturing other applications.
            if (action == null && !interval && HideEditor != null) restore = await HideEditor();
            int delay = interval ? 0 : CaptureSettings.DelaySeconds;
            if (delay > 0)
            {
                var dropped = new TaskCompletionSource();
                if (await Waiting(Task.WhenAny(Task.Delay(delay * 1000), dropped.Task), () => dropped.TrySetResult()) == dropped.Task) return;
            }
            var frozen = Freeze(CaptureSettings.IncludeCursor);
            BitmapSource? result;
            // The window the picture came from, for the library's search: the picked or active
            // window, or the topmost window under the middle of a region or under the pointer.
            IntPtr source = IntPtr.Zero;
            if (fixedRegion is { } region)
            {
                // A repeated or saved region: the same pixels again, no selector.
                var clipped = Win32.RECT.Intersect(region, frozen.Bounds);
                if (clipped.IsEmpty) return;
                mode = CaptureMode.Region;
                result = frozen.Crop(clipped);
                source = frozen.WindowAt(Center(clipped))?.Handle ?? IntPtr.Zero;
            }
            else if (video || action == ShortcutAction.LastMode || action == null && requested == null || mode is CaptureMode.Region or CaptureMode.Qr
                || mode == CaptureMode.Window && (CaptureSettings.PickWindow || foreground == IntPtr.Zero))
            {
                var picker = new RegionSelector(frozen, showBar: true, mode: mode, video: video);
                var picked = await Waiting(picker.RunAsync(), picker.Cancel);
                if (picked == null) return;
                mode = picker.Mode;
                if (picker.IsVideo)
                {
                    if ((_video ?? App.Instance.Video) is { } recorder)
                    {
                        var completed = restore;
                        restore = null;
                        await recorder.StartAsync(picked.Value, completed,
                            window: mode == CaptureMode.Window ? frozen.Recorded(WindowCapture.CapturableRoot(picker.PickedWindow)) : null);
                    }
                    return;
                }
                source = picker.PickedWindow != IntPtr.Zero ? picker.PickedWindow
                    : frozen.WindowAt(Center(picked.Value))?.Handle ?? IntPtr.Zero;
                if (mode == CaptureMode.Window && WindowCapture.CapturableRoot(picker.PickedWindow) is var window && window != IntPtr.Zero)
                {
                    var capture = await WindowCapture.CaptureAsync(window, frozen);
                    result = capture.Bitmap;
                    if (!capture.UsedGraphicsCapture && result != null) WarnWindowFallback();
                    source = window;
                }
                else
                {
                    // A region keeps the visible desktop, including menus and overlaps.
                    result = frozen.Crop(picked.Value);
                    if (mode == CaptureMode.Region) RegionMemory.Remember(picked.Value, frozen.Monitors);
                }
            }
            else switch (mode)
            {
                case CaptureMode.Window:
                    // A dialog in front brings the window it belongs to, unless dialogs are captured alone.
                    var target = frozen.DialogOwner(WindowCapture.CapturableRoot(foreground));
                    if (target == IntPtr.Zero)
                    {
                        // Nothing capturable in front (desktop, taskbar, our own window): use the monitor.
                        Win32.GetCursorPos(out var cp);
                        result = frozen.Crop(frozen.MonitorAt(cp).Bounds);
                    }
                    else
                    {
                        var capture = await WindowCapture.CaptureAsync(target, frozen);
                        result = capture.Bitmap;
                        if (!capture.UsedGraphicsCapture && result != null) WarnWindowFallback();
                        source = target;
                    }
                    break;
                case CaptureMode.Monitor:
#if !WINDOWS
                    // Wayland doesn't say which monitor the pointer is on, so a click picks one.
                    if (DesktopSession.IsWayland && frozen.Monitors.Count > 1)
                    {
                        var monitors = new RegionSelector(frozen, mode: mode) { WholeDesktop = true };
                        if (await Waiting(monitors.RunAsync(), monitors.Cancel) is not { } clicked) return;
                        result = frozen.Crop(clicked);
                        break;
                    }
#endif
                    Win32.GetCursorPos(out var p);
                    result = frozen.Crop(frozen.MonitorAt(p).Bounds);
                    source = frozen.WindowAt(p)?.Handle ?? IntPtr.Zero;
                    break;
                default:
                    result = frozen.Crop(frozen.Bounds);
                    source = foreground;
                    break;
            }

            if (result == null) return;   // cancelled: no output, last mode unchanged
            await DeliverAsync(result, mode, source, interval);
        }
        catch (Exception ex)
        {
            _tray.ShowWarning(Loc("Str_Tray_FailedTitle"), ex.Message);
        }
        finally
        {
            _busy = false;
            restore?.Invoke();
        }
    }

    /// <summary>A finished capture: the shutter, the album, then review or the chosen outputs.
    /// With Scan every capture on, the redaction scan runs first and only the redacted picture
    /// reaches the album, folder, clipboard and editor; a scan that finds nothing lets the original
    /// out as before, and one that fails lets it out with a tray warning that it was not checked.</summary>
    /// <param name="title">What the album files it under, for a picture that comes from no window.</param>
    internal async Task DeliverAsync(BitmapSource result, CaptureMode mode, IntPtr source, bool interval, string? title = null)
    {
        if (CaptureSettings.PlaySound) ShutterSound.Play();
        if (mode is not (CaptureMode.Qr or CaptureMode.Scene)) CaptureSettings.LastMode = mode;
        var taken = DateTime.Now;
        // The source window can close or retitle during the scan, so its name is read first.
        if (source != IntPtr.Zero) title = Win32.WindowTitle(source);
        string? process = Win32.ProcessName(source);
        // Every new capture, interval and Review first included, is scanned before the album,
        // folder or clipboard gets it, so nothing goes out until the boxes are in the picture.
        EditorDocument? scanned = null;
        if (mode != CaptureMode.Qr && RedactSettings.ScanEveryCapture)
        {
            scanned = new EditorDocument(result, null, taken);
            int found = await RedactBoxes.ScanNewCaptureAsync(scanned, result, ReadWordsAsync);
            if (found > 0) result = scanned.Render();
            // The original still goes out, but it was not checked, so the user hears about it.
            else if (found < 0) _tray.ShowWarning(Loc("Str_Redact_ScanFailedTitle"), Loc("Str_Redact_ScanFailed"));
        }
        // A locked or failing album holds only so much; past that the capture still goes to
        // the clipboard, folder and editor, but the album keeps what it already holds.
        if (!CaptureLibrary.Add(result, taken, ModeKey(mode), title, process))
            _tray.ShowWarning(Loc("Str_Lib_PendingFullTitle"), string.Format(Loc("Str_Lib_PendingFull"), CaptureLibrary.PendingCount));

        if (CaptureSettings.ReviewFirst && !interval)
        {
            // Nothing leaves KillerShot until the reviewed picture is accepted.
            ReviewRequested?.Invoke(result, taken, mode, scanned);
            return;
        }
        Publish(result, taken, mode, interval, scanned: scanned);
    }

    /// <summary>A picture taken on the Scenes page goes where every capture goes. False when it failed, which the tray says.</summary>
    internal async Task<bool> DeliverSceneAsync(BitmapSource picture, string scene)
    {
        // Exit waits for it. A capture that is under way ends that wait itself.
        bool wasBusy = _busy;
        _busy = true;
        try
        {
            await DeliverAsync(picture, CaptureMode.Scene, IntPtr.Zero, interval: false, scene);
            return true;
        }
        catch (Exception ex)
        {
            _tray.ShowWarning(Loc("Str_Tray_FailedTitle"), ex.Message);
            return false;
        }
        finally { if (!wasBusy) _busy = false; }
    }

    /// <summary>Lets the user draw a region and returns it, without taking a capture. Null when they
    /// changed their mind.</summary>
    internal async Task<Win32.RECT?> PickRegionAsync()
    {
        if (_busy || (_video ?? App.Instance.Video)?.IsRecording == true) return null;
        _busy = true;
        Action? restore = null;
        try
        {
            if (HideEditor != null) restore = await HideEditor();
            var picker = new RegionSelector(Freeze(false));
            return await Waiting(picker.RunAsync(), picker.Cancel) is { Width: >= 8, Height: >= 8 } region ? region : null;
        }
        finally
        {
            _busy = false;
            restore?.Invoke();
        }
    }

    /// <summary>Scrolling capture: pick a region, scroll it, and the stitched page is delivered like
    /// any capture. Nothing is sent to the scrolled program.</summary>
    public async Task ScrollingCapture()
    {
        if (_busy || (_video ?? App.Instance.Video)?.IsRecording == true) return;
        _busy = true;
        Action? restore = null;
        try
        {
            if (HideEditor != null) restore = await HideEditor();
            var frozen = FrozenDesktop.Capture(false);
            var picker = new RegionSelector(frozen);
            if (await Waiting(picker.RunAsync(), picker.Cancel) is not { } region || region.Width < 8 || region.Height < 8) return;
            var source = frozen.WindowAt(Center(region))?.Handle ?? IntPtr.Zero;
            // Where the desktop can put its windows in the picture, the card gives the steps instead.
            if (!Video.CaptureChromeWindows.BarIsRecorded) _tray.ShowInfo(Loc("Str_Scroll_Title"), Loc("Str_Scroll_Start"));
            var session = new ScrollCaptureSession(region);
            var stitched = await Waiting(session.RunAsync(), session.Cancel);
            if (stitched != null) await DeliverAsync(stitched, CaptureMode.Region, source, interval: false);
        }
        catch (Exception ex)
        {
            _tray.ShowWarning(Loc("Str_Tray_FailedTitle"), ex.Message);
        }
        finally
        {
            _busy = false;
            restore?.Invoke();
        }
    }

    /// <summary>A capture opened for review; <see cref="Publish"/> runs when it is accepted. The
    /// document is the scanned capture with its redaction boxes as marks, or null when no scan ran.</summary>
    public event Action<BitmapSource, DateTime, CaptureMode, EditorDocument?>? ReviewRequested;

    /// <summary>Sends a finished capture to the chosen places, in order: the folder, the save
    /// dialog, the clipboard (with the file's path when chosen), then programs and email. A
    /// reviewed capture comes back here with <paramref name="openEditor"/> off, since it is open.</summary>
    public string? Publish(BitmapSource result, DateTime taken, CaptureMode mode, bool interval = false, bool openEditor = true, EditorDocument? scanned = null)
    {
        // The tray's Save last and Print last only ever reach a picture that was allowed out: with
        // review first, that is the accepted, edited one.
        Last = result;
        // Interval captures go to the album and folder only: no clipboard churn, editor or prompts.
        bool wantCopy = CaptureSettings.CopyToClipboard && !interval;
        bool copied = false;
        string? error = null;

        string? saved = null;
        if (CaptureSettings.SaveToFolder)
        {
            try
            {
                string ext = CaptureSettings.Format;
                string name = OutputFiles.FileName(CaptureSettings.FileNamePattern, taken, mode, result.PixelWidth, result.PixelHeight, ext);
                saved = ImageOutput.SaveUnique(result, CaptureSettings.OutputFolder, name, CaptureSettings.JpegQuality);
                LastSavedPath = saved;
            }
            catch (Exception ex)
            {
                saved = null;
                _tray.ShowWarning(Loc("Str_Tray_SaveFailedTitle"), ex.Message);
            }
        }

        if (interval) { IntervalCaptured(); return saved; }
        if (CaptureSettings.AskToSave)
        {
            var asked = AskAndSave(result, taken, mode);
            if (asked != null) saved = asked;
        }

        // The picture goes to the clipboard after saving, so the saved path can ride along.
        if (wantCopy && CopyForTest != null) { CopyForTest(result, CaptureSettings.CopyFilePath ? saved : null); copied = true; }
        else if (wantCopy) copied = ImageOutput.TryCopy(result, CaptureSettings.CopyFilePath ? saved : null, out error);
        HandOn(result, saved);
        if (openEditor) Captured?.Invoke(result, taken, saved, mode == CaptureMode.Qr, scanned);
        if (wantCopy && !copied)
            _tray.ShowWarning(Loc("Str_Tray_ClipboardBusyTitle"), string.Format(Loc("Str_Tray_ClipboardBusy"), error));
        else if (CaptureSettings.Notify && (copied || saved != null))
        {
            string title = copied && saved != null ? Loc("Str_Tray_CopiedSavedTitle")
                : copied ? Loc("Str_Tray_CopiedTitle") : Loc("Str_Tray_SavedTitle");
            string body = string.Format(Loc("Str_Tray_Copied"), result.PixelWidth, result.PixelHeight);
            if (saved != null) body += "\n" + Path.GetFileName(saved);
            _tray.ShowInfo(title, body);
        }
        return saved;
    }

    /// <summary>Open with and email, for a capture that just finished.</summary>
    private void HandOn(BitmapSource result, string? saved)
    {
        bool apps = CaptureSettings.OpenWithApps && Handoff.Apps.Count > 0, mail = CaptureSettings.EmailCapture;
        if (!apps && !mail) return;
        string file;
        try { file = Handoff.FileFor(result, saved); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _tray.ShowWarning(Loc("Str_Handoff_Title"), ex.Message); return; }
        if (apps)
            foreach (var app in Handoff.Apps)
                if (Handoff.OpenWith(app, file) is { } failed) _tray.ShowWarning(Loc("Str_Handoff_Title"), failed);
        if (mail)
            _ = Handoff.EmailAsync(file).ContinueWith(t =>
            {
                if (t.Result is { } failed) _tray.ShowWarning(Loc("Str_Handoff_Title"), failed);
            }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private static Win32.POINT Center(Win32.RECT r) => new() { X = r.Left + r.Width / 2, Y = r.Top + r.Height / 2 };

    private void WarnWindowFallback() => _tray.ShowWarning(Loc("Str_Mode_Window"), Loc("Str_Tray_WindowFallback"));

    /// <summary>The mode as the library and the command line name it.</summary>
    internal static string ModeKey(CaptureMode mode) => mode switch
    {
        CaptureMode.Region => "region",
        CaptureMode.Window => "window",
        CaptureMode.Monitor => "monitor",
        CaptureMode.Qr => "qr",
        CaptureMode.Scene => "scene",
        _ => "all",
    };

    /// <summary>The save dialog for one capture, starting in the output folder with the pattern's name.</summary>
    private string? AskAndSave(BitmapSource bmp, DateTime taken, CaptureMode mode)
    {
        var dlg = new Controls.FileDialog(Controls.FileDialogMode.Save)
        {
            Title = Loc("Str_Dlg_SaveTitle"),
            Filter = Loc("Str_Dlg_ImageFilter"),
            FilterIndex = CaptureSettings.Format == "jpg" ? 2 : 1,
            DefaultExt = "." + CaptureSettings.Format,
            FileName = OutputFiles.FileName(CaptureSettings.FileNamePattern, taken, mode, bmp.PixelWidth, bmp.PixelHeight, CaptureSettings.Format),
            InitialDirectory = CaptureSettings.OutputFolder,
        };
        if (dlg.ShowDialog(null) != true) return null;
        try
        {
            ImageOutput.Save(bmp, dlg.FileName, CaptureSettings.JpegQuality);
            LastSavedPath = dlg.FileName;
            return dlg.FileName;
        }
        catch (Exception ex)
        {
            _tray.ShowWarning(Loc("Str_Tray_SaveFailedTitle"), ex.Message);
            return null;
        }
    }

    /// <summary>Prints the last capture from the tray.</summary>
    public void PrintLast()
    {
        if (Last == null) return;
        try { PrintOutput.Print(Last, "KillerShot"); }
        catch (Exception ex) { _tray.ShowWarning(Loc("Str_Tray_PrintFailedTitle"), ex.Message); }
    }

    private void SaveLast()
    {
        // Hold this capture: a global shortcut can take another one while the dialog is open.
        if (Last is not { } image) return;
        var dlg = new Controls.FileDialog(Controls.FileDialogMode.Save)
        {
            Title = Loc("Str_Dlg_SaveTitle"),
            Filter = Loc("Str_Dlg_ImageFilter"),
            DefaultExt = ".png",
            FileName = "KillerShot " + DateTime.Now.ToString("yyyy-MM-dd HHmmss", System.Globalization.CultureInfo.InvariantCulture) + ".png",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        if (dlg.ShowDialog(null) != true) return;
        try
        {
            ImageOutput.Save(image, dlg.FileName);
            _tray.ShowInfo(Loc("Str_Tray_SavedTitle"), dlg.FileName);
        }
        catch (Exception ex)
        {
            _tray.ShowWarning(Loc("Str_Tray_SaveFailedTitle"), ex.Message);
        }
    }
}
