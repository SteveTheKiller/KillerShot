using System.IO;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShot.Controls;
using KillerShot.Capture;
using KillerShot.Editor;
using KillerShot.Services;
using Microsoft.Data.Sqlite;

namespace KillerShot.Shell;

internal static class SelfTestReleaseSafety
{
    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    internal static bool TryRun(string[] args)
    {
        if (SelfTestFooterLayout.TryRun(args)) return true;
        if (SelfTestDialogSize.TryRun(args)) return true;
        if (SelfTestWhatsNewCard.TryRun(args)) return true;
        if (SelfTestAlbumSurfaces.TryRun(args)) return true;
        if (SelfTestAlbumLayout.TryRun(args)) return true;
        if (SelfTestViewCards.TryRun(args)) return true;
        if (SelfTestCards.TryRun(args)) return true;
        if (SelfTestWindowLifetime.TryRun(args)) return true;
        if (args.Length < 2 || args[0] != "--selftest-release-safety") return false;
        _ = RunAsync(Path.GetFullPath(args[1]));
        return true;
    }

    private static async Task RunAsync(string folder)
    {
        int code = 1;
        var report = new List<string>();
        try
        {
            if (Directory.Exists(folder)) throw new InvalidOperationException("Use a new release safety test folder.");
            Directory.CreateDirectory(folder);
            Settings.UseFolder(Path.Combine(folder, "settings"));
            SqlCipherBootstrap.UseCacheFolderForTests(Path.Combine(folder, "native"));
            CaptureLibrary.UseFolder(Path.Combine(folder, "library"));
            CaptureLibrary.BackgroundWork = false;
            FolderCaptures.UseFolder(Path.Combine(folder, "Screenshots"));
            FolderCaptures.Enabled = false;
            App.InitializeKit();
            App.CloseToTray = true;
            if (!CaptureLibrary.OpenAuto()) throw new InvalidOperationException("Synthetic album did not open.");
            var image = BitmapSource.Create(4, 4, 96, 96, PixelFormats.Bgra32, null,
                Enumerable.Repeat((byte)255, 64).ToArray(), 16);
            image.Freeze();
            await ExitRechecksChangesAsync(image, report);
            var original = new EditorDocument(image);
            App.Instance.SetDocument(original);
            App.Instance.ShowEditor();
            await Task.Delay(150);
            original.Crop(new Int32Rect(0, 0, 2, 2));
            Task<bool>? exitAttempt = null;
            bool exitPrompted = RespondToConfirmation(false, () => exitAttempt = App.Instance.CanExitAsync(),
                renderPath: Path.Combine(folder, "unsaved-exit.png"));
            Check(exitPrompted && !await exitAttempt! && ReferenceEquals(App.Instance.Document, original) && original.Dirty,
                "Canceling exit preserves the open editor and unsaved crop.");
            report.Add("exit_cancel_preserves_unsaved_crop=True");
            exitPrompted = RespondToConfirmation(false, () => exitAttempt = App.Instance.CanExitAsync(), alternative: true);
            Check(exitPrompted && await exitAttempt! && ReferenceEquals(App.Instance.Document, original),
                "Discard permits exit without replacing the document.");
            bool held = false;
            App.Instance.EditorWindow!.Hide();
            exitPrompted = RespondToConfirmation(false, () =>
            {
                held = App.Instance.HoldsSignOut();
                // The question comes after Windows has its answer.
                var frame = new DispatcherFrame();
                var enough = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                enough.Tick += (_, _) => { enough.Stop(); frame.Continue = false; };
                enough.Start();
                Dispatcher.PushFrame(frame);
            }, renderPath: Path.Combine(folder, "sign-out.png"));
            Check(held && exitPrompted && App.Instance.EditorWindow is { IsVisible: true } && original.Dirty && !App.Instance.IsExiting,
                "A Windows sign-out waits for an unsaved crop: the window comes out of the tray and asks, and Cancel keeps both.");
            report.Add("sign_out_asks_about_unsaved_edits=True");
            bool updateGoes = true;
            exitPrompted = RespondToConfirmation(false, () => updateGoes = Features.About.AboutController.AllowsShutdown());
            Check(exitPrompted && !updateGoes && original.Dirty, "Canceling keeps an update from closing the app over an unsaved crop.");
            exitPrompted = RespondToConfirmation(false, () => updateGoes = Features.About.AboutController.AllowsShutdown(), alternative: true);
            Check(exitPrompted && updateGoes, "Discard lets an update close the app.");
            report.Add("update_asks_about_unsaved_edits=True");
            // The update can take seconds to get ready after that answer, and the person can go on drawing.
            original.Add(new ShapeAnnotation(ShapeKind.Rectangle, new Point(0, 0), new Point(1, 1), Colors.Red, 1));
            exitPrompted = RespondToConfirmation(false, () => App.Instance.ExitForUpdate(),
                renderPath: Path.Combine(folder, "edited-while-updating.png"));
            Check(exitPrompted && !App.Instance.IsExiting && original.Dirty,
                "An edit made while an update gets ready is asked about, and Cancel keeps KillerShot open with it.");
            report.Add("update_asks_about_edits_made_while_it_got_ready=True");
            string exitSave = Path.Combine(folder, "exit-save.png");
            ImageOutput.Save(image, exitSave);
            original.FilePath = exitSave;
            exitPrompted = RespondToConfirmation(true, () => exitAttempt = App.Instance.CanExitAsync());
            Check(exitPrompted && await exitAttempt! && !original.Dirty && ImageOutput.Load(exitSave).PixelWidth == 2,
                "Save before exit writes the cropped image and clears dirty state.");
            report.Add("exit_save_and_discard_choices=True");
            original.Add(new ShapeAnnotation(ShapeKind.Rectangle, new Point(0, 0), new Point(1, 1), Colors.Red, 1));
            bool prompted = RespondToConfirmation(false, () => App.Instance.SetDocument(new EditorDocument(image)));
            Check(prompted && ReferenceEquals(App.Instance.Document, original) && original.Dirty,
                "Cancel preserves the unsaved document and its edits.");
            report.Add("unsaved_cancel_preserves_document=True");

            var replacement = new EditorDocument(image);
            prompted = RespondToConfirmation(true, () => App.Instance.SetDocument(replacement));
            Check(prompted && ReferenceEquals(App.Instance.Document, replacement), "Discard opens the selected document.");
            report.Add("unsaved_discard_opens_document=True");
            replacement.Crop(new Int32Rect(0, 0, 2, 2));
            replacement.MarkSaved();
            var savedReplacement = new EditorDocument(image);
            prompted = RespondToConfirmation(false, () => App.Instance.SetDocument(savedReplacement));
            Check(!prompted && ReferenceEquals(App.Instance.Document, savedReplacement),
                "A saved document with undo history opens another image without a discard prompt.");
            report.Add("saved_undo_history_does_not_prompt=True");
            for (int n = 0; n < 120; n++) CaptureLibrary.AddNow(image, DateTime.Now.AddSeconds(n), "region", "Retention " + n, null);
            var window = App.Instance.EditorWindow!;
            // The settings button opens the album manager as a modal dialog; the test drives it modelessly.
            window.TestUseModelessAlbums();
            ((Button)window.FindName("LibrarySettingsButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var keep = (ComboBox)window.FindName("LibraryKeepCombo");
            keep.SelectedIndex = 1;
            await Task.Delay(300);
            Check(CaptureLibrary.Keep == "all" && CaptureLibrary.Count == 120,
                "Browsing retention choices must not change the saved policy or delete captures.");
            report.Add("retention_browse_preserves_captures=True");
            window.TestCloseAlbums();
            ((Button)window.FindName("LibrarySettingsButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(keep.SelectedIndex == 0, "Closing the settings card cancels an unapplied retention choice.");
            keep.SelectedIndex = 1;
            var keepSave = (Button)window.FindName("LibraryKeepSaveBtn");
            prompted = RespondToConfirmation(false, () => keepSave.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
            await Task.Delay(300);
            Check(prompted && CaptureLibrary.Keep == "all" && CaptureLibrary.Count == 120,
                "A retention choice that deletes captures asks first, and Cancel keeps them.");
            prompted = RespondToConfirmation(true, () => keepSave.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
            await Task.Delay(300);
            Check(prompted &&CaptureLibrary.Keep == "count:100" && CaptureLibrary.Count == 100,
                "Saving the selected retention choice applies that exact limit.");
            report.Add("retention_save_applies_selected_limit=True");
            Render(window.TestAlbumsCard!, Path.Combine(folder, "retention-settings.png"));
            window.TestCloseAlbums();
            long target = CaptureLibrary.CreateCollection("Move target");
            var item = CaptureLibrary.Items().First();
            string key = Encoding.UTF8.GetString(ProtectedData.Unprotect(
                File.ReadAllBytes(Path.Combine(folder, "library", "Library.key")), "KillerShot.Library.v1"u8.ToArray(), DataProtectionScope.CurrentUser));
            using var fault = new SqliteConnection(new SqliteConnectionStringBuilder
                { DataSource = CaptureLibrary.FilePath, Mode = SqliteOpenMode.ReadWrite, Password = key, Pooling = false }.ToString());
            fault.Open();
            using var command = fault.CreateCommand();
            command.CommandText = "CREATE TRIGGER fail_move BEFORE UPDATE ON captures BEGIN SELECT RAISE(ABORT, 'Synthetic move failure'); END;";
            command.ExecuteNonQuery();
            var view = window.TestLibrary;
            string? error = null;
            view.StatusMessage += message => error = message;
            // The view lists its albums off the UI thread, so it must finish before the menu offers the new one.
            view.Reload();
            await view.ListingTask;
            view.ShowItemMenu(item, (FrameworkElement)window.FindName("LibrarySettingsButton"), null, "");
            await Task.Delay(50);
            var menu = PresentationSource.CurrentSources.Cast<PresentationSource>().Where(s => s.RootVisual != null)
                .SelectMany(s => Visuals(s.RootVisual)).OfType<ContextMenu>().Single(m => m.IsOpen);
            SelfTestCards.CheckCard(menu, "capture");
            SelfTestCards.CheckHeaderDelete(menu, LocaleManager.Loc("Str_Lib_Delete"), "capture");
            var destination = SelfTestCards.Row(menu, LocaleManager.Loc("Str_Lib_MoveTo"), "Move target");
            destination.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(error?.Contains("Synthetic move failure") == true && CaptureLibrary.Items().Single(i => i.Id == item.Id).CollectionId == null,
                "A failed album action reports the error and preserves the capture.");
            command.CommandText = "DROP TRIGGER fail_move;";
            command.ExecuteNonQuery();
            destination.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(CaptureLibrary.Items().Single(i => i.Id == item.Id).CollectionId == target,
                "The same album action succeeds after the database failure is removed.");
            menu.IsOpen = false;
            report.Add("album_action_failure_is_contained_and_retry_succeeds=True");
            foreach (ShortcutAction action in Enum.GetValues<ShortcutAction>()) CaptureSettings.SetShortcutText(action, "");
            CaptureSettings.SetShortcutText(ShortcutAction.LastMode, "Ctrl+Alt+Shift+F24");
            using var tray = new TrayHost();
            tray.RegisterShortcuts();
            Check(!tray.IsFailed(ShortcutAction.LastMode), "The synthetic shortcut could not be registered.");
            int shortcuts = 0;
            tray.CaptureRequested += (_, _, _) => shortcuts++;
            SendMessage(tray.Handle, 0x0312, (IntPtr)1, IntPtr.Zero);
            Check(shortcuts == 1, "The synthetic shortcut must reach the live tray host.");
            var shortcutWindow = new MainWindow(tray) { Left = -30000, Top = -30000, ShowInTaskbar = false };
            shortcutWindow.Show();
            // This build runs from the scratch folder, so it is a portable copy and offers to install.
            Check(App.IsPortable() && shortcutWindow.FindName("PortableBadge") is TextBlock { Visibility: Visibility.Visible },
                "A portable copy must show the install link.");
            Check(System.Windows.Automation.AutomationProperties.GetName((TextBlock)shortcutWindow.FindName("PortableBadge"))
                    .StartsWith(LocaleManager.Loc("Str_Portable"), StringComparison.Ordinal),
                "The install badge's spoken name must start with its visible text.");
            report.Add("portable_badge=True");
            ((Button)shortcutWindow.FindName("CaptureSettingsButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var recorder = ((Grid)shortcutWindow.FindName("ShortcutRows")).Children.OfType<Button>()
                .Single(b => Equals(b.Tag, ShortcutAction.LastMode));
            recorder.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            SendMessage(tray.Handle, 0x0312, (IntPtr)1, IntPtr.Zero);
            Check(shortcuts == 1, "Listening must suspend the shortcut.");
            var closed = new TaskCompletionSource();
            shortcutWindow.Closed += (_, _) => closed.TrySetResult();
            shortcutWindow.Opacity = 0;
            shortcutWindow.Close();
            await closed.Task.WaitAsync(TimeSpan.FromSeconds(3));
            SendMessage(tray.Handle, 0x0312, (IntPtr)1, IntPtr.Zero);
            Check(shortcuts == 2, "Closing the listening window must restore global shortcuts.");
            report.Add("window_close_restores_shortcuts=True");
            CaptureLibrary.Keep = "all";
            command.CommandText = "CREATE TRIGGER fail_capture BEFORE INSERT ON captures BEGIN SELECT RAISE(ABORT, 'Synthetic save failure'); END;";
            command.ExecuteNonQuery();
            CaptureLibrary.Add(image, DateTime.Now, "region", "Pending capture", null);
            await CaptureLibrary.RetryPendingAsync();
            view.Reload();
            Check(CaptureLibrary.PendingCount == 1 && view.FindName("PendingBar") is FrameworkElement { Visibility: Visibility.Visible },
                "Failed captures must remain visible while the album is open.");
            report.Add("pending_captures_are_visible=True");
            App.Instance.SetDocument(null);
            App.Instance.ShowEditor();
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
            for (int attempt = 0; attempt < 100 && (!view.IsVisible
                || !((FrameworkElement)view.FindName("PendingBar")).IsVisible); attempt++) await Task.Delay(20);
            window.UpdateLayout();
            Check(view.IsVisible && ((FrameworkElement)view.FindName("PendingBar")).IsVisible,
                "The pending-capture screenshot must show the notice in the visible album.");
            Render(window, Path.Combine(folder, "pending-captures.png"));
            var originalTheme = ThemeManager.Current;
            foreach (var theme in new[] { Theme.Light, Theme.SE98 })
            {
                ThemeManager.Apply(theme);
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                Render(window, Path.Combine(folder, "pending-captures-" + theme + ".png"));
            }
            ThemeManager.Apply(originalTheme);
            var exitTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
            bool exitPrompt = false;
            exitTimer.Tick += (_, _) =>
            {
                var dialog = Application.Current.Windows.OfType<ConfirmDialog>().FirstOrDefault(w => w.IsVisible);
                if (dialog == null) return;
                exitPrompt = true;
                exitTimer.Stop();
                Render(dialog, Path.Combine(folder, "pending-exit.png"));
                ((Button)dialog.FindName("CancelButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            };
            exitTimer.Start();
            bool canExit;
            try { canExit = await App.Instance.CanExitAsync(); }
            finally { exitTimer.Stop(); }
            Check(exitPrompt && !canExit && CaptureLibrary.PendingCount == 1,
                "Canceling exit must retain the pending capture and running application.");
            command.CommandText = "DROP TRIGGER fail_capture;";
            command.ExecuteNonQuery();
            ((Button)view.FindName("RetryPendingBtn")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (int attempt = 0; attempt < 100 && CaptureLibrary.PendingCount > 0; attempt++) await Task.Delay(20);
            view.Reload();
            Check(CaptureLibrary.PendingCount == 0 && CaptureLibrary.Items().Any(i => i.Window == "Pending capture")
                && ((FrameworkElement)view.FindName("PendingBar")).Visibility == Visibility.Collapsed,
                "Retry saves the pending capture and clears the notice.");
            Check(await App.Instance.CanExitAsync(), "Exit may proceed once all captures are saved.");
            report.Add("pending_exit_cancel_and_retry_preserve_capture=True");
            // Last, as it really closes the app.
            App.Instance.Document?.MarkSaved();
            exitPrompted = RespondToConfirmation(false, () =>
            {
                if (Features.About.AboutController.AllowsShutdown()) App.Instance.ExitForUpdate();
            });
            Check(!exitPrompted && App.Instance.IsExiting, "With nothing new to ask about, an update closes the app without a question.");
            report.Add("update_closes_app_without_new_edits=True");
            code = 0;
        }
        catch (Exception ex) { report.Add(ex.ToString()); }
        finally
        {
            if (Directory.Exists(folder)) File.WriteAllLines(Path.Combine(folder, "release-safety-report.txt"), report);
            App.Instance.Document?.MarkSaved();
            CaptureLibrary.Close();
            Application.Current.Shutdown(code);
        }
    }

    private static async Task ExitRechecksChangesAsync(BitmapSource image, List<string> report)
    {
        object writer = typeof(CaptureLibrary).GetField("PendingWriter",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
        foreach (string change in new[] { "edit", "replacement", "text" })
        {
            var document = new EditorDocument(image);
            App.Instance.Document?.MarkSaved();
            App.Instance.SetDocument(document);
            App.Instance.ShowEditor();
            using var release = new ManualResetEventSlim();
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Task blocker = Task.Run(() =>
            {
                lock (writer)
                {
                    entered.SetResult();
                    if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException("Exit test did not release album writer.");
                }
            });
            await entered.Task;
            Task<bool> exit = App.Instance.CanExitAsync();
            try
            {
                Check(!exit.IsCompleted, "Exit must wait for the held album writer.");
                if (change == "replacement") App.Instance.SetDocument(new EditorDocument(image));
                if (change == "text")
                {
                    var canvas = (EditorCanvas)App.Instance.EditorWindow!.FindName("Editor");
                    canvas.SetTool(ToolKind.Text);
                    Check(canvas.PlaceMark(), "The pending text fixture did not start editing.");
                    canvas.Children.OfType<TextBox>().Single().Text = "Keep this text";
                }
                else App.Instance.Document!.Add(new ShapeAnnotation(ShapeKind.Rectangle,
                    new Point(0, 0), new Point(2, 2), Colors.Red, 1));
            }
            finally { release.Set(); }
            await blocker;
            bool permitted = await exit.WaitAsync(TimeSpan.FromSeconds(5));
            report.Add($"exit after {change}: permitted={permitted}, dirty={App.Instance.Document!.Dirty}");
            Check(!permitted && App.Instance.Document.Dirty,
                "Exit discarded changes made while the album writer was draining.");
        }
        App.Instance.Document!.MarkSaved();
        Check(await App.Instance.CanExitAsync(), "An unchanged saved document should still permit exit.");
        report.Add("exit rechecks document identity and revision after asynchronous work PASS");
        var approval = App.Instance.CaptureExitApproval();
        App.Instance.Document.Add(new ShapeAnnotation(ShapeKind.Rectangle,
            new Point(0, 0), new Point(3, 3), Colors.Blue, 1));
        bool relaunched = false;
        bool completed = await Task.Run(() => App.Instance.TryCompleteRelaunch(approval, () => { relaunched = true; return true; }));
        Check(!completed && !relaunched && App.Instance.Document.Dirty,
            "An install relaunch used an exit approval from before a later edit.");
        App.Instance.Document.MarkSaved();
        approval = App.Instance.CaptureExitApproval();
        Check(await Task.Run(() => App.Instance.TryCompleteRelaunch(approval, () => true)),
            "An unchanged document must allow the approved install relaunch.");
        var pendingText = (EditorCanvas)App.Instance.EditorWindow!.FindName("Editor");
        pendingText.SetTool(ToolKind.Text);
        pendingText.PlaceMark();
        pendingText.Children.OfType<TextBox>().Single().Text = "Keep install-time text";
        relaunched = false;
        Check(!await Task.Run(() => App.Instance.TryCompleteRelaunch(approval, () => { relaunched = true; return true; })) && !relaunched
            && App.Instance.Document.Dirty, "Install relaunch discarded an uncommitted text buffer.");
        App.Instance.Document.MarkSaved();
        report.Add("install completion rechecks exit approval before relaunch PASS");
    }

    private static bool RespondToConfirmation(bool accept, Action action, bool alternative = false, string? renderPath = null)
    {
        bool seen = false;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        timer.Tick += (_, _) =>
        {
            var dialog = Application.Current.Windows.OfType<ConfirmDialog>().FirstOrDefault(w => w.IsVisible);
            if (dialog == null) return;
            seen = true;
            timer.Stop();
            if (renderPath != null) Render(dialog, renderPath);
            // The family dialog adds extra choices as unnamed buttons just before OK.
            var row = (Panel)dialog.FindName("ButtonRow");
            var target = alternative
                ? row.Children.OfType<Button>().Last(b => b.Name is not ("OkButton" or "CancelButton"))
                : (Button)dialog.FindName(accept ? "OkButton" : "CancelButton");
            target.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        timer.Start();
        try { action(); }
        finally { timer.Stop(); }
        return seen;
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static IEnumerable<DependencyObject> Visuals(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Visuals(VisualTreeHelper.GetChild(root, i))) yield return child;
    }

    internal static void Render(FrameworkElement element, string path)
    {
        if (element is Window window) element = (FrameworkElement)window.Content;
        element.UpdateLayout();
        Check(element.IsVisible && element.ActualWidth > 0 && element.ActualHeight > 0,
            "Screenshots require a visible element with a completed layout.");
        var bounds = new Rect(0, 0, element.ActualWidth, element.ActualHeight);
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
            drawing.DrawRectangle(new VisualBrush(element), null, bounds);
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(bounds.Width),
            (int)Math.Ceiling(bounds.Height), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        ImageOutput.SavePng(bitmap, path);
    }
}
