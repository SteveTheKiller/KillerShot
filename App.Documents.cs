using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using KillerShot.Editor;
using KillerShot.Services;
using KillerShot.Shell;

namespace KillerShot;

// The open picture, the editor window, capture and recording, and leaving the app. Both builds share
// this; how the app starts, claims its single instance and hears from a second launch is in
// App.xaml.cs on Windows and in Linux/Program.cs on Linux.
public partial class App
{
    // Card header lines too long for the card fade, scroll once after the card opens and again under the
    // pointer, like a tab title; set here so the self-tests get it too.
    static App()
    {
        KillerFamily.Controls.SelectedWords.DrawOverSelection();
        KillerFamily.Controls.CardBuilder.LineScroll = clip =>
        {
            Controls.TabTitleScroll.SetHoverSource(clip, clip);
            Controls.TabTitleScroll.PlayWhenShown(clip);
        };
    }

    private MainWindow? _editor;

    internal static App Instance => (App)Current!;
    internal TrayHost? Tray { get; private set; }
    internal CaptureController? Capture { get; private set; }

    /// <summary>For the self-test: a capture controller wired like the app's own.</summary>
    internal CaptureController TestUseCapture(CaptureController capture)
    {
        Capture = capture;
        capture.Captured += OnCaptured;
        capture.ReviewRequested += OnReviewRequested;
        return capture;
    }
    internal VideoController? Video { get; private set; }

    private Scenes.SceneStudio? _studio;
    /// <summary>The scenes and their live picture. They live here, not in the window, so closing the
    /// window does not take the scene off the camera.</summary>
    internal Scenes.SceneStudio Studio => _studio ??= new(Path.Combine(KillerShot.Settings.Folder, "scenes.json"));

    private Scenes.SceneCamera? _camera;
    internal Scenes.SceneCamera Camera => _camera ??= new(Studio);

    private SceneShutter? _shutter;
    internal SceneShutter Shutter
    {
        get
        {
            if (_shutter != null) return _shutter;
            _shutter = new(Studio, () => Capture);
            ShutterCard = new(_shutter, () => _editor is { ShowsSceneInFront: true }, () => Tray);
            return _shutter;
        }
    }
    /// <summary>The count on the screen.</summary>
    internal ShutterCard? ShutterCard { get; private set; }

    /// <summary>The system-wide key for a picture of the scene. The window stays where it is, unless there is no scene
    /// yet: then it opens on the page that makes one.</summary>
    internal void TakeScenePicture()
    {
        if (Studio.Set.Current != null) { Shutter.Press(fromAnywhere: true); return; }
        ShowEditor();
        _editor!.ShowScenes();
    }

    /// <summary>The picture in the editor. It lives here rather than in the window, so closing the
    /// editor keeps the work and its undo history until the next capture replaces it.</summary>
    internal EditorDocument? Document { get; private set; }

    private AlbumMarks? _marks;
    /// <summary>Keeps the open capture's marks in the album; null in self-tests that never show a document.</summary>
    internal AlbumMarks Marks => _marks ??= new AlbumMarks(Dispatcher);
    internal event Action? DocumentChanged;
    internal void DocumentSavedToFile(EditorDocument document) => _marks?.SavedToFile(document);

    /// <summary>What a command from the command line is answered with.</summary>
    private string RecordingState() => Video?.IsRecording == true ? Services.ImageOpenRequests.Recording : Services.ImageOpenRequests.Idle;

    internal void TestRunRemoteCommand(string command) => RunRemoteCommand(command);

    private void RunRemoteCommand(string command)
    {
        var video = Video;
        switch (command)
        {
            case "record-pause": if (video is { IsRecording: true, IsPaused: false }) video.TogglePause(); break;
            case "record-resume": if (video is { IsRecording: true, IsPaused: true }) video.TogglePause(); break;
            case "record-stop": if (video is { IsRecording: true }) _ = video.StopAsync(false); break;
            case "record-cancel": if (video is { IsRecording: true }) _ = video.StopAsync(true); break;
            case "scroll": if (Capture is { } capture) _ = capture.ScrollingCapture(); break;
            // The capture shortcuts as commands, for a desktop that binds its own keys to them. They
            // run exactly as the keys do: the editor stays in the picture when it is open.
            case "capture": Tray?.RequestShortcut(KillerShot.Capture.ShortcutAction.LastMode); break;
            case "capture-window": Tray?.RequestShortcut(KillerShot.Capture.ShortcutAction.Window); break;
            case "capture-monitor": Tray?.RequestShortcut(KillerShot.Capture.ShortcutAction.Monitor); break;
            case "capture-all": Tray?.RequestShortcut(KillerShot.Capture.ShortcutAction.AllMonitors); break;
            case "capture-repeat": Tray?.RequestShortcut(KillerShot.Capture.ShortcutAction.RepeatRegion); break;
            case "capture-interval": Tray?.RequestShortcut(KillerShot.Capture.ShortcutAction.Interval); break;
            case "capture-scene": Tray?.RequestShortcut(KillerShot.Capture.ShortcutAction.ScenePicture); break;
            case "record": Tray?.RequestShortcut(KillerShot.Capture.ShortcutAction.Video); break;
            case "exit": RequestExit(); break;
            case "paste": ShowEditor(); _editor?.PasteFromCommandLine(); break;
            default:
                if (command.StartsWith("print:", StringComparison.Ordinal))
                {
                    // Print only the picture that was asked for: a declined discard prompt or an
                    // unreadable file leaves another picture open, and that one must not print.
                    bool opened = OpenImage(command["print:".Length..]);
                    ShowEditor();
                    if (opened) _editor?.PrintOpenPicture();
                }
                break;
        }
    }

    /// <summary>Loads an image file or an album-qualified capture reference into the editor.
    /// True only when that picture is now the open document.</summary>
    internal bool OpenImage(string path)
    {
        try
        {
            if (IsLibraryReference(path))
            {
                CaptureLibrary.Opening.Wait();
                if (!CaptureLibrary.IsOpen) throw new InvalidOperationException(LocaleManager.Loc("Str_Lib_LockedTitle"));
                var item = CaptureLibrary.ResolveReference(path)
                    ?? throw new InvalidOperationException(LocaleManager.Loc("Str_Lib_Missing"));
                return OpenLibraryCapture(item);
            }
            var bmp = ImageOutput.Load(path);
            return SetDocument(new EditorDocument(bmp, path, File.GetLastWriteTime(path)));
        }
        catch (Exception ex)
        {
            Tray?.ShowWarning(LocaleManager.Loc("Str_Tray_FailedTitle"), ex.Message);
            return false;
        }
    }

    private static bool IsLibraryReference(string text) =>
        text.Trim().StartsWith("library:", StringComparison.OrdinalIgnoreCase);

    /// <summary>Opens a library capture in the editor. It opens as a capture, not a file, so Save
    /// asks where to put it.</summary>
    /// <summary>True when the capture is now the open document (a recording plays instead).</summary>
    internal bool OpenLibraryCapture(CaptureItem item)
    {
        // A recording plays in the viewer's own player; the editor has nothing to edit in it.
        if (VideoCaptures.IsVideo(item))
        {
            VideoCaptures.Play(item, message => Tray?.ShowWarning(LocaleManager.Loc("Str_Rec_PlayFailed"), message));
            return false;
        }
        // A picture from the Screenshots folder opens as the file it is, so Save writes it back.
        if (FolderCaptures.IsFolderId(item.Id) && FolderCaptures.PathOf(item.Id) is { } path)
        {
            _opening = item;
            try { return OpenImage(path); } finally { _opening = null; }
        }
        var document = CaptureLibrary.LoadDocument(item);
        _opening = item;
        return SetDocument(document);
    }

    /// <summary>Called only after the original-content recovery warning was accepted.</summary>
    internal void RecoverLibraryOriginal(CaptureItem item)
    {
        var original = CaptureLibrary.LoadImage(item);
        _opening = item;
        SetDocument(new EditorDocument(original, null, item.Taken) { Recovery = AlbumRecovery.Original });
    }

    /// <summary>The library or Screenshots folder picture in the editor, or null for a new
    /// capture or another file. The collection strip follows it.</summary>
    internal CaptureItem? CurrentItem { get; private set; }
    private CaptureItem? _opening;

    private void OnCaptured(BitmapSource bmp, DateTime taken, string? savedPath, bool readQr, EditorDocument? scanned)
    {
        // A capture saved to the folder opens as that file, so Save in the editor updates it.
        // A capture already scanned for redaction opens with its boxes, which the file holds.
        if (scanned != null)
        {
            scanned.FilePath = savedPath;
            scanned.MarkSaved();
        }
        // With the window open and the editor not asked for, the capture only goes to the album and folder:
        // the library or the picture on screen stays where it is instead of switching to the new shot.
        if (!readQr && !CaptureSettings.OpenEditorAfterCapture && this.Windows.OfType<MainWindow>().Any(w => w.IsVisible)) return;
        SetDocument(scanned ?? new EditorDocument(bmp, savedPath, taken) { ReadQr = readQr, ScanForRedaction = !readQr && RedactSettings.ScanEveryCapture });
        if (readQr || CaptureSettings.OpenEditorAfterCapture) ShowEditor();
    }

    /// <summary>Review first: the capture opens in the editor and waits there to be accepted.</summary>
    private void OnReviewRequested(BitmapSource bmp, DateTime taken, KillerShot.Capture.CaptureMode mode, EditorDocument? scanned)
    {
        // A capture already scanned on arrival opens with its boxes as marks and is not scanned again.
        var doc = scanned ?? new EditorDocument(bmp, null, taken)
        {
            ReadQr = mode == KillerShot.Capture.CaptureMode.Qr,
            ScanForRedaction = mode != KillerShot.Capture.CaptureMode.Qr && RedactSettings.ScanEveryCapture,
        };
        if (!SetDocument(doc)) return;
        ShowEditor();
        _editor?.BeginReview(doc, taken, mode);
    }

    internal bool SetDocument(EditorDocument? doc)
    {
        var opening = _opening;
        _opening = null;
        if (!ReferenceEquals(Document, doc) && !ConfirmDocumentReplacement()) return false;
        if (!Marks.Flush()) return false;
        CurrentItem = doc != null ? opening : null;
        Document = doc;
        Marks.Attach(doc, opening != null && doc != null && !FolderCaptures.IsFolderId(opening.Id) ? opening.Id : null);
        DocumentChanged?.Invoke();
        return true;
    }

    internal Func<Controls.ConfirmDialog, bool>? PresentDocumentReplacement { get; set; }

    internal bool ConfirmDocumentReplacement()
    {
        _editor?.CommitPendingText();
        if (!Marks.Flush()) return false;
        if (Document?.Dirty != true) return true;
        // An album capture keeps its marks in the album, so replacing it loses nothing.
        if (Document.FilePath == null && Marks.CaptureId != null) return true;
        var expectedDocument = Document;
        if (PresentDocumentReplacement == null) ShowEditor();
        var dialog = new Controls.ConfirmDialog(LocaleManager.Loc("Str_Strip_DiscardTitle"),
            LocaleManager.Loc("Str_Strip_DiscardDetail"), LocaleManager.Loc("Str_Strip_Discard"),
            LocaleManager.Loc("Str_Btn_Cancel")) { Owner = _editor };
        dialog.DefaultToCancel();
        bool confirmed;
        if (PresentDocumentReplacement is { } present) confirmed = present(dialog);
        else { dialog.ShowDialog(); confirmed = dialog.Confirmed; }
        return confirmed && ReferenceEquals(Document, expectedDocument);
    }

    internal void CompleteAlbumSwitch()
    {
        CurrentItem = null;
        _opening = null;
        Marks.Attach(null, null);
        Document = null;
        DocumentChanged?.Invoke();
    }

    internal void ShowEditor()
    {
        if (_editor == null)
        {
            _editor = new MainWindow();
#if !WINDOWS
            // The clipboard goes through the main window here; WPF makes the first window the main one by itself.
            if (ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime life) life.MainWindow = _editor;
#endif
            _editor.Closed += (_, _) =>
            {
                _editor = null;
                // With Close to system tray off, closing the window quits. Queued, so an Exit from
                // the tray menu, which closes the window on its way out, is not shut down twice.
                if (!CloseToTray && !IsExiting) Dispatcher.BeginInvoke(new Action(RequestExit));
            };
            _editor.Show();
#if WINDOWS
            // Fills the motif disk cache in the background so a first switch to Trash Polka decodes instead of rendering.
            // The Linux kit's motif draws its ink without that cache.
            Controls.ThemeMotif.PrewarmWhenIdle(_editor);
#endif
        }
        _editor.CancelHideToTray();
#if WINDOWS
        if (_editor.WindowState == WindowState.Minimized) _editor.WindowState = WindowState.Normal;   // Chrome.Extras.cs maximizes it again
        if (!_editor.IsVisible) _editor.Show();
        _editor.Activate();
#else
        _editor.ComeBack();
        if (_editor.WindowState == WindowState.Minimized) return;   // X11 is bringing it back, and the nudge would undo that
#endif
        _editor.Topmost = true;
        _editor.Topmost = false;   // foreground nudge past the focus rules
    }

    internal MainWindow? EditorWindow => _editor;

    /// <summary>Whether closing the editor leaves KillerShot running in the notification area,
    /// which keeps the capture shortcuts working. On unless turned off in About.</summary>
    internal static bool CloseToTray
    {
        get => Settings.GetBool("CloseToTray", true);
        set => Settings.SetBool("CloseToTray", value);
    }

    /// <summary>Hides a visible editor and waits for the desktop to repaint without it.</summary>
    private async Task<Action?> HideEditorForCapture()
    {
        var w = _editor;
        if (w == null || !w.IsVisible || w.WindowState == WindowState.Minimized) return null;
        w.Hide();
        await Task.Delay(220);
        return () =>
        {
            if (_editor != w || w.IsVisible) return;
            w.Show();
            w.Activate();
        };
    }

    private bool _exitRequested;
    internal bool IsExiting { get; private set; }

    internal sealed record ExitApproval(EditorDocument? Document, EditorState? State, long AlbumSession, int Pending);

    internal ExitApproval CaptureExitApproval() => new(Document, Document?.State, CaptureLibrary.Session, CaptureLibrary.PendingCount);

    private bool ExitApprovalIsCurrent(ExitApproval approval, bool checkPending = true)
    {
        _editor?.CommitPendingText();
        return ReferenceEquals(Document, approval.Document) && ReferenceEquals(Document?.State, approval.State) &&
            CaptureLibrary.Session == approval.AlbumSession && Capture?.IsBusy != true && Video?.IsRecording != true &&
            (!checkPending || CaptureLibrary.PendingCount == approval.Pending);
    }

    internal bool TryCompleteRelaunch(ExitApproval approval, Func<bool> relaunch) =>
        TryCompleteRelaunch(approval, relaunch, out _);

    internal bool TryCompleteRelaunch(ExitApproval approval, Func<bool> relaunch, out bool deferred)
    {
        var result = Dispatcher.Invoke(() => ExitApprovalIsCurrent(approval)
            ? (Started: relaunch(), Deferred: false) : (Started: false, Deferred: true));
        deferred = result.Deferred;
        return result.Started;
    }

    /// <param name="marksLost">The marks can't be saved, and the user said to quit without them.</param>
    internal async Task<bool> CanExitAsync(bool marksLost = false)
    {
        if (Capture?.IsBusy == true) return false;
        _editor?.CommitPendingText();
        if (!marksLost && !Marks.Flush()) return false;
        if (!marksLost && Document?.Dirty == true && !(Document.FilePath == null && Marks.CaptureId != null))
        {
            var expected = Document;
            ShowEditor();
            var edits = new Controls.ConfirmDialog(LocaleManager.Loc("Str_Tray_Exit"),
                LocaleManager.Loc("Str_Strip_DiscardDetail"), LocaleManager.Loc("Str_Btn_Save"),
                LocaleManager.Loc("Str_Btn_Cancel")) { Owner = _editor };
            edits.AddChoice("discard", LocaleManager.Loc("Str_Rec_Cancel"));
            edits.ShowDialog();
            if (!ReferenceEquals(Document, expected)) return false;
            if (edits.Confirmed)
            {
                _editor!.SaveDocumentForExit();
                if (Document.Dirty) return false;
            }
            else if (edits.Choice != "discard") return false;
        }
        var approval = CaptureExitApproval();
        if (Video != null && !await Video.PrepareForExitAsync()) return false;
        await CaptureLibrary.RetryPendingAsync();
        if (!ExitApprovalIsCurrent(approval, checkPending: false)) return false;
        if (!marksLost && !Marks.Flush()) return false;
        int pending = CaptureLibrary.PendingCount;
        if (pending == 0) return true;
        ShowEditor();
        var dialog = new Controls.ConfirmDialog(LocaleManager.Loc("Str_Tray_SaveFailedTitle"),
            string.Format(LocaleManager.Loc("Str_Lib_PendingExit"), pending),
            LocaleManager.Loc("Str_Tray_Exit"), LocaleManager.Loc("Str_Btn_Cancel")) { Owner = _editor };
        dialog.DefaultToCancel();
        dialog.ShowDialog();
        return dialog.Confirmed && ExitApprovalIsCurrent(approval, checkPending: false) && CaptureLibrary.PendingCount == pending;
    }

    internal async void RequestExit()
    {
        if (_exitRequested || IsExiting) return;
        _exitRequested = true;
        try
        {
            _shutter?.Cancel();
            if (Capture != null) await Capture.EndForExitAsync();
            _editor?.CommitPendingText();
            // An album that can't be written must not make Exit do nothing.
            bool lost = !Marks.Flush();
            if (lost)
            {
                ShowEditor();
                var dialog = new Controls.ConfirmDialog(LocaleManager.Loc("Str_Tray_SaveFailedTitle"),
                    LocaleManager.Loc("Str_Strip_DiscardDetail"), LocaleManager.Loc("Str_Tray_Exit"),
                    LocaleManager.Loc("Str_Btn_Cancel")) { Owner = _editor };
                dialog.DefaultToCancel();
                dialog.ShowDialog();
                if (!dialog.Confirmed) return;
            }
            if (!await CanExitAsync(marksLost: lost)) return;
            IsExiting = true;
            EndForSure();
            this.Shutdown();
        }
        finally { _exitRequested = false; }
    }

#if WINDOWS
    /// <summary>Whether ending now would lose something. Windows waits only a few seconds for the answer to a sign-out, so
    /// the album gets three to take the last marks.</summary>
    internal bool HasUnsavedWork()
    {
        if (IsExiting) return false;
        if (_exitRequested || Video?.IsRecording == true) return true;
        _editor?.CommitPendingText();
        if (CaptureLibrary.PendingCount > 0 || !Marks.Flush(TimeSpan.FromSeconds(3))) return true;
        return Document?.Dirty == true && !(Document.FilePath == null && Marks.CaptureId != null);
    }

    /// <summary>Stops a sign-out that would lose work, shows the window and asks what Exit asks. Once that is answered the app
    /// closes, and Windows goes on.</summary>
    internal bool HoldsSignOut()
    {
        if (!HasUnsavedWork()) return false;
        ShowEditor();
        Dispatcher.BeginInvoke(new Action(RequestExit));
        return true;
    }
#endif

    /// <summary>Everything is saved by now, so a webcam, a driver or another program that doesn't answer while KillerShot
    /// lets go of it can't keep it running unseen.</summary>
    private static void EndForSure() =>
        new Thread(() => { Thread.Sleep(30_000); Environment.Exit(0); }) { IsBackground = true, Name = "KillerShot quitting" }.Start();

    /// <summary>What Exit asks and saves, for an update, which closes the app itself. The answer comes back
    /// before anything of the update starts, with the windows still running while it waits.</summary>
    internal bool CanExitForUpdate()
    {
        if (_exitRequested || IsExiting) return false;
        _exitRequested = true;
        try
        {
            var asked = CanExitAsync();
#if WINDOWS
            var frame = new System.Windows.Threading.DispatcherFrame();
#else
            var frame = new Avalonia.Threading.DispatcherFrame();
#endif
            _ = asked.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
            if (!asked.IsCompleted)
#if WINDOWS
                System.Windows.Threading.Dispatcher.PushFrame(frame);
#else
                Avalonia.Threading.Dispatcher.UIThread.PushFrame(frame);
#endif
            if (!asked.GetAwaiter().GetResult()) return false;
            _updateApproval = CaptureExitApproval();
            return true;
        }
        finally { _exitRequested = false; }
    }

    private ExitApproval? _updateApproval;

    /// <summary>Closes the app for an update that <see cref="CanExitForUpdate"/> agreed to. The update's helper
    /// can take seconds to get ready, so work done since that answer is asked about too. False when the app stays
    /// open. On Linux the update then goes in once the app does close.</summary>
    internal bool ExitForUpdate()
    {
        if (_updateApproval is { } approval && !ExitApprovalIsCurrent(approval) && !CanExitForUpdate()) return false;
#if WINDOWS
        // That question can stay on screen longer than the new version waits. Closing now would close for nothing.
        if (SelfUpdate.Pending is { StillWaiting: false }) return false;
#endif
        IsExiting = true;
        this.Shutdown();
        return true;
    }
}
