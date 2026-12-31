using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using KillerShot.Editor;
using KillerShot.Services;
using KillerShot.Shell;

namespace KillerShot;

// Windows startup, the single-instance claim and second launches. The open picture, the editor and
// leaving the app are shared with the Linux build in App.Documents.cs.
public partial class App : Application
{
    private Mutex? _instance;
    private EventWaitHandle? _wake;
    private RegisteredWaitHandle? _wakeWait;

    /// <summary>Set by KillerShot.Cli.exe before it runs the application, so the console build
    /// takes the command line path without needing the --cli switch.</summary>
    internal static string[]? PendingCli { get; set; }

    /// <summary>Atomic, individually acknowledged image requests from secondary launches.</summary>
    private static readonly ImageOpenRequests OpenRequests = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "KillerShot", "OpenRequests"));

    protected override void OnStartup(StartupEventArgs e)
    {
        // The deferred uninstall helper and the install relaunch helper run before anything else,
        // so neither touches settings, the album or the single-instance claim.
        // The elevated machine-update helper (Services/TrustedUpdate.cs) runs headless and exits.
        if (e.Args.Length > 0 && string.Equals(e.Args[0], Services.TrustedUpdate.HelperArgument, StringComparison.OrdinalIgnoreCase))
        {
            Shutdown(Services.TrustedUpdate.Apply(e.Args));
            return;
        }
        // The new version's copy, which finishes an update (Services/FinishUpdate.cs).
        if (Services.FinishUpdate.Run(e.Args, new Services.UpdateComputer()) is int updated)
        {
            Shutdown(updated);
            return;
        }
        string runningExe = Environment.ProcessPath ?? "";
        if (DeferredUninstall.IsHelperRequest(e.Args, runningExe, MachineInstallDir, UninstallStagingRoot(false)))
        {
            Shutdown(e.Args.Length > 0 && e.Args[0] == DeferredUninstall.HelperArgument
                ? RunUninstallHelper(e.Args) : KillerFamily.Deployment.InstallerExitCodes.SecurityRejected);
            return;
        }
        if (new InstallRelaunch().TryRunHelper(e.Args, runningExe, out int helperExit))
        {
            Shutdown(helperExit);
            return;
        }

        KillerFamily.Accessibility.AccessibleControls.Initialize();
        KillerFamily.Theming.AccentShadow.Initialize();
        Controls.AltDrag.Register();   // Alt+drag moves any window (Controls/AltDrag.cs)
        KillerFamily.Controls.WheelScroll.Register();   // Controls/WheelScroll.cs - the family wheel step
        AppTheme.Configure();
        base.OnStartup(e);
        // Right-to-left languages turn every window, menu and tooltip around (LayoutDirection.cs).
        Services.LayoutDirection.Install();

        // The motif cache builder: a windowless child the editor starts at idle priority (Controls/ThemeMotif.cs).
        // Nobody would end one that a hung graphics driver keeps from drawing, so it tries that out first.
        if (e.Args.Length > 0 && e.Args[0] == Controls.ThemeMotif.CacheBuilderArgument) KillerFamily.Shell.DrawingGuard.TryOut();
        if (Controls.ThemeMotif.TryRunCacheBuilder(e.Args, Services.AppInfo.DisplayName) is int builderExit)
        {
            Shutdown(builderExit);
            return;
        }

        // The command line runs in its own process without the tray, the shortcuts or the
        // single-instance claim, so scripts and KillerMCP can use it beside a running KillerShot.
        string[]? cli = PendingCli ?? KillerFamily.CommandLine.CommandLineEntry.GetArguments(e.Args,
            Cli.Program.Commands);
        if (cli != null)
        {
            Cli.Program.Start(cli, attachConsole: PendingCli == null, Shutdown);
            return;
        }

        // Self-tests never share the real native cache: a running KillerShot of the same version
        // holds its e_sqlcipher.dll open, so a test build with a different engine could not
        // replace it. Suites that pick their own cache folder still override this one.
        if (e.Args.Length > 0 && e.Args[0].StartsWith("--selftest", StringComparison.Ordinal))
        {
            Services.SqlCipherBootstrap.UseCacheFolderForTests(Path.Combine(Path.GetTempPath(), "KillerShot-selftest-native"));
            // Nor the real profile: settings and the motif disk cache stay out of %APPDATA% and %LOCALAPPDATA%
            // unless a suite points them somewhere itself (SelfTestThemeMotif reads KS_MOTIF_CACHE).
            Settings.UseFolder(Path.Combine(Path.GetTempPath(), "KillerShot-selftest-settings"));
            Controls.MotifDiskCache.Root = null;
        }

        if (SelfTestSceneKeys.TryRun(e.Args)) return;
        if (SelfTestSceneFrame.TryRun(e.Args)) return;
        if (SelfTestScenePanel.TryRun(e.Args)) return;
        if (SelfTestThemeDump.TryRun(e.Args)) return;
        if (SelfTestThemeMotif.TryRun(e.Args)) return;
        if (SelfTestNovemberInstall.TryRun(e.Args)) return;
        if (SelfTestShortcutRecorder.TryRun(e.Args)) return;
        if (SelfTestCrashLog.TryRun(e.Args)) return;
        if (SelfTestAppLifetime.TryRun(e.Args)) return;
        if (SelfTestEditorLifetime.TryRun(e.Args)) return;
        if (SelfTestAudioLatency.TryRun(e.Args)) return;
        if (SelfTestNovemberCapture.TryRun(e.Args)) return;
        if (SelfTestNovemberStorage.TryRun(e.Args)) return;
        if (SelfTestNovemberUi.TryRun(e.Args)) return;
        if (SelfTestNovemberLibrary.TryRun(e.Args)) return;
        if (SelfTestNovemberEditor.TryRun(e.Args)) return;
        if (SelfTestNovemberVisuals.TryRun(e.Args)) return;
        if (SelfTestVideoOutput.TryRun(e.Args)) return;
        if (SelfTestWindowRecording.TryRun(e.Args)) return;
        if (SelfTestFilesCore.TryRun(e.Args)) return;
        if (SelfTestFilesTabs.TryRun(e.Args)) return;
        if (SelfTestMouseHistory.TryRun(e.Args)) return;
        if (SelfTestCollectionTabs.TryRun(e.Args)) return;
        if (SelfTestFilesView.TryRun(e.Args)) return;
        if (SelfTestFilesInteraction.TryRun(e.Args)) return;
        if (SelfTestFilesIntegration.TryRun(e.Args)) return;
        if (SelfTestFilesVerification.TryRun(e.Args)) return;
        if (SelfTestFilesSafety.TryRun(e.Args)) return;
        if (SelfTestKsfg.TryRun(e.Args)) return;
        if (SelfTestFilesNativeMessages.TryRun(e.Args)) return;
        if (SelfTestFilesWatchRefresh.TryRun(e.Args)) return;
        if (SelfTestReview120.TryRun(e.Args)) return;
        if (SelfTestNativeCacheLock.TryRun(e.Args)) return;
        if (SelfTestCaptureLatency.TryRun(e.Args)) return;
        if (SelfTestRedactionFinder.TryRun(e.Args)) return;
        if (SelfTestAutoRedact.TryRun(e.Args)) return;
        if (SelfTestMakePdf.TryRun(e.Args)) return;
        if (SelfTestSqlCipherCompat.TryRun(e.Args)) return;
        if (SelfTest.TryRun(e.Args, out int code)) { Shutdown(code); return; }
        if (SelfTestPrivacyRecovery.TryRun(e.Args)) return;
        if (SelfTestRecognitionPrivacy.TryRun(e.Args)) return;
        if (SelfTestAlbumActionIdentity.TryRun(e.Args)) return;
        if (SelfTestFailedFrames.TryRun(e.Args)) return;
        if (SelfTestAlbumImageAdmission.TryRun(e.Args)) return;
        if (SelfTestAlbumModalIdentity.TryRun(e.Args)) return;
        // The interface self-test runs without the tray, the shortcuts or the single-instance
        // claim, so it can run beside a working copy of KillerShot.
        if (SelfTestUi.TryRun(e.Args)) return;
        if (SelfTestLibraryMenu.TryRun(e.Args)) return;
        if (SelfTestPrintScreenKey.TryRun(e.Args)) return;
        if (SelfTestContextMenus.TryRun(e.Args)) return;
        if (SelfTestChromeInteraction.TryRun(e.Args)) return;
        if (SelfTestReleaseSafety.TryRun(e.Args)) return;
        if (SelfTestUpdate.TryRun(e.Args)) return;
        if (SelfTestInstallation.TryRun(e.Args)) return;
        if (SelfTestInstallationIntegration.TryRun(e.Args)) return;
        if (SelfTestExternalAlbumChanges.TryRun(e.Args)) return;
        if (SelfTestAccessiblePickers.TryRun(e.Args)) return;
        if (SelfTestEditorSafety.TryRun(e.Args)) return;
        if (SelfTestRecordingSafety.TryRun(e.Args)) return;
        if (SelfTestShellReview.TryRun(e.Args)) return;
        if (SelfTestRecordings.TryRun(e.Args)) return;
        if (SelfTestLibrary.TryRun(e.Args)) return;
        if (SelfTestQr.TryRun(e.Args)) return;
        if (SelfTestQrUi.TryRun(e.Args)) return;
        if (SelfTestCarousel.TryRun(e.Args)) return;
        if (SelfTestImageMenus.TryRun(e.Args)) return;
        if (SelfTestCaptureMenus.TryRun(e.Args)) return;
        if (SelfTestOutputFiles.TryRun(e.Args)) return;
        if (SelfTestSidebarSelection.TryRun(e.Args)) return;
        if (SelfTestCaptureDrop.TryRun(e.Args)) return;
        if (SelfTestMenuOverflow.TryRun(e.Args)) return;
        if (SelfTestFlyoutScale.TryRun(e.Args)) return;
        if (SelfTestFlyoutSide.TryRun(e.Args)) return;
        if (SelfTestRightToLeftArrows.TryRun(e.Args)) return;
        if (SelfTestThemeText.TryRun(e.Args)) return;
        if (SelfTestTitleTabs.TryRun(e.Args)) return;
        if (SelfTestCarouselCard.TryRun(e.Args)) return;
        if (SelfTestTray.TryRun(e.Args)) return;
        if (SelfTestPrintScreenHelper.TryRun(e.Args)) return;
        if (SelfTestGifDuration.TryRun(e.Args)) return;
        if (SelfTestRedaction.TryRun(e.Args)) return;
        if (SelfTestOutputIdentity.TryRun(e.Args)) return;
        if (SelfTestImageImport.TryRun(e.Args)) return;
        if (SelfTestGestureLifetime.TryRun(e.Args)) return;
        if (SelfTestEditorKeyboard.TryRun(e.Args)) return;
        if (SelfTestCarouselAutomation.TryRun(e.Args)) return;
        if (SelfTestAlbumResponsive.TryRun(e.Args)) return;
        if (SelfTestEditorTools.TryRun(e.Args)) return;
        if (SelfTestEditorObjects.TryRun(e.Args)) return;
        if (SelfTestAlbumMarks.TryRun(e.Args)) return;
        if (SelfTestEditorTransforms.TryRun(e.Args)) return;
        if (SelfTestPasteImages.TryRun(e.Args)) return;
        if (SelfTestRegions.TryRun(e.Args)) return;
        if (SelfTestTextRecognition.TryRun(e.Args)) return;
        if (SelfTestReviewFirst.TryRun(e.Args)) return;
        if (SelfTestRedactBeforePublish.TryRun(e.Args)) return;
        if (SelfTestScrollStitch.TryRun(e.Args)) return;
        if (SelfTestScrollCapture.TryRun(e.Args)) return;
        if (SelfTestGdiLifetime.TryRun(e.Args)) return;
        if (SelfTestCursorOverride.TryRun(e.Args)) return;
        if (SelfTestDragCleanup.TryRun(e.Args)) return;
        if (SelfTestElevatedKit.TryRun(e.Args)) return;
        if (SelfTestWorkspaceAreas.TryRun(e.Args)) return;
        if (SelfTestFileDialog.TryRun(e.Args)) return;
        if (SelfTestReviewFixes.TryRun(e.Args)) return;
        if (SelfTestPileEdges.TryRun(e.Args)) return;
        if (SelfTestDemo.TryRun(e.Args)) return;
        if (SelfTestGallery.TryRun(e.Args)) return;

        // Install switches. /silent installs without UI (machine-wide with admin rights, for the
        // current user without); Add/Remove Programs runs /uninstall and package managers
        // /uninstall-silent. These run beside a live KillerShot, so they come before the
        // single-instance claim.
        if (e.Args.Length > 0 && TryRunInstallSwitch(e.Args, out int installExit))
        {
            Shutdown(installExit);
            return;
        }
        // From here on this is the app itself: an exception nobody caught is logged and survived.
        CrashLog.Install(this);
        // After a start that a hung graphics driver kept from drawing, this waits until that one is gone and its claim below with it.
        _ = KillerFamily.Shell.DrawingGuard.Again;
        // --demo: a scratch library of real app screenshots (DemoMode.cs), beside a working copy.
        bool demo = DemoMode.TryEnter(e.Args);

        // One instance per user session. A second launch asks the first to open its editor.
        bool first = true;
        if (!demo) _instance = new Mutex(true, @"Local\KillerShot-SingleInstance", out first);
        string? openPath = OpenArgument(e.Args);
        if (!first)
        {
            _instance!.Dispose();
            _instance = null;
            _ = DeliverSecondaryOpenAsync(openPath);
            return;
        }
        if (!demo)
        {
            _wake = new EventWaitHandle(false, EventResetMode.AutoReset, WakeName);
            // Only the requests: the ones that want the window show it, and "scroll" or "recording pause" must not put it in the picture.
            _wakeWait = ThreadPool.RegisterWaitForSingleObject(_wake, (_, _) => Dispatcher.BeginInvoke(OpenRequested), null, Timeout.Infinite, false);
        }

        // The first drawing. A start that a hung graphics driver keeps from it ends and is tried once more without the graphics
        // card (Shell/DrawingGuard.cs). Down here a second launch hands over without loading the driver.
        KillerFamily.Shell.DrawingGuard.Watch(e.Args, "--open", KillerShot.Features.About.AboutController.StartArgument, "--demo", "/demo",
            Services.FinishUpdate.FailedArgument);
        InitializeKit();
        var update = demo ? null : Features.About.UpdateResult.Take(e.Args);
        if (!demo) OfferInstallConflictRepair();
        ImageDrag.Initialize();
        // The encrypted library opens with the Windows-account key without a prompt, off this
        // thread so the editor paints first. With a password set it stays locked until the
        // library screen unlocks it.
        // Decrypted playback and Make PDF copies left by a session that did not close cleanly go
        // first, on the open's own background task before the album opens: a wipe racing the open
        // could otherwise delete this session's fresh copies, or leave plaintext behind. Anything
        // still held open is retried on a timer while KillerShot runs.
        if (demo) DemoMode.BeginSeed();
        else CaptureLibrary.BeginOpenAfter(VideoCaptures.WipePlayback);

        // The first Print Screen switch changed Windows' own setting; put it back once, before the
        // tray claims the shortcuts (Services/PrintScreenKey.cs). Best effort.
        try { PrintScreenKey.RestoreLegacy(); }
        catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException or IOException) { }
        Tray = new TrayHost();
        CrashLog.Warn = message => Dispatcher.BeginInvoke(new Action(() => Tray?.ShowWarning(AppInfo.DisplayName, message)));
        CaptureLibrary.WriteFailed += error => Dispatcher.BeginInvoke(new Action(() =>
            Tray?.ShowWarning(LocaleManager.Loc("Str_Tray_SaveFailedTitle"), error)));
        Capture = new CaptureController(Tray) { HideEditor = HideEditorForCapture };
        Capture.Captured += OnCaptured;
        Capture.ReviewRequested += OnReviewRequested;
        Video = new VideoController(Tray);
        Tray.RecordRequested += () => Video.Toggle();
        Tray.OpenEditorRequested += ShowEditor;
        Tray.PrintScreenKeyChanged += () => _editor?.PrintScreenKeyChangedElsewhere();
        Tray.BalloonClicked += ShowEditor;
        // A capture hides the window for a while and brings it back itself, and a recording has its own bar.
        Tray.InSight = () => _editor?.IsVisible == true || Capture.IsBusy || Video.IsRecording;
        Tray.IconMissing += ShowEditor;
        // The demo leaves the notification area, the global shortcuts and the Run value to the
        // real KillerShot.
        if (!demo)
        {
            Tray.Start();
            // Start with Windows (App Settings): keep the Run value pointing at this exe.
            KillerFamily.Deployment.StartupRegistration.Refresh(KillerShot.Services.AppInfo.DisplayName,
                                                                KillerShot.Features.About.AboutController.StartArgument);
        }

        // Started with Windows: stay in the notification area. Started by hand or asked to open
        // an image: show the editor.
        if (openPath != null) OpenImage(openPath);
        if (!demo) OpenRequested();
        if (demo || openPath != null ||!e.Args.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase)))
            ShowEditor();
        // Once the editor is on screen, to have a window to belong to.
        if (update != null)
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() => Features.About.UpdateResult.Tell(update, EditorWindow)));
    }

    /// <summary>The path after --open, as a full path, or null.</summary>
    private static string? OpenArgument(string[] args)
    {
        int i = Array.FindIndex(args, a => a.Equals("--open", StringComparison.OrdinalIgnoreCase));
        if (i < 0 || i + 1 >= args.Length || string.IsNullOrWhiteSpace(args[i + 1])) return null;
        if (IsLibraryReference(args[i + 1])) return args[i + 1].Trim();
        try { return Path.GetFullPath(args[i + 1]); } catch { return null; }
    }

    /// <summary>Opens the image a second launch left behind, if there is one.</summary>
    private void OpenRequested()
    {
        try
        {
            OpenRequests.Drain(path =>
            {
                if (path.StartsWith(CommandPrefix, StringComparison.Ordinal)) { RunRemoteCommand(path[CommandPrefix.Length..]); return; }
                if (path.Length > 0) OpenImage(path);
                ShowEditor();
            }, RecordingState);
            if (!OpenRequests.IsDraining && OpenRequests.HasPending)
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(OpenRequested));
        }
        catch (Exception ex) { Tray?.ShowWarning(LocaleManager.Loc("Str_Tray_FailedTitle"), ex.Message); }
    }

    // Command-line requests for the running app share the open-request queue. No full Windows path
    // starts with "cmd:", so a command can never be read as an image to open.
    private const string CommandPrefix = "cmd:";
    private const string WakeName = @"Local\KillerShot-Wake";

    /// <summary>Hands a command to the running KillerShot and waits for it to confirm delivery.</summary>
    internal static async Task<string?> SendCommandAsync(string command)
    {
        if (!EventWaitHandle.TryOpenExisting(WakeName, out var wake)) throw new InvalidOperationException("KillerShot is not running.");
        wake.Dispose();
        return await OpenRequests.SendAsync(CommandPrefix + command, WakeName, TimeSpan.FromSeconds(10));
    }

    private async Task DeliverSecondaryOpenAsync(string? path)
    {
        int code = 0;
        try { await OpenRequests.SendAsync(path ?? "", WakeName, TimeSpan.FromSeconds(10)); }
        catch (Exception ex)
        {
            code = 1;
            InitializeKit();
            bool silent = ex is TimeoutException;
            new Controls.ConfirmDialog(LocaleManager.Loc(silent ? "Str_Tray_NotAnsweringTitle" : "Str_Tray_FailedTitle"),
                silent ? LocaleManager.Loc("Str_Tray_NotAnswering") : ex.Message,
                LocaleManager.Loc("Str_Btn_OK"), LocaleManager.Loc("Str_Btn_Cancel")).ShowDialog();
        }
        Shutdown(code);
    }

    /// <summary>Theme, locale, grain and rendering, in the order the family kit expects, before
    /// any window exists.</summary>
    internal static void InitializeKit()
    {
        // Every window takes the family UI face from the active theme unless it sets its own.
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) =>
        {
            if (s is Window w && DependencyPropertyHelper.GetValueSource(w, System.Windows.Controls.Control.FontFamilyProperty).BaseValueSource == BaseValueSource.Default)
                w.SetResourceReference(System.Windows.Controls.Control.FontFamilyProperty, "UiFont");
        }));
        Controls.SharpEdges.Install();
        RenderModeService.Apply();
        Controls.PointerMenus.Register();
        Shell.OpenTip.Watch();
        Controls.TextFieldCard.Register();   // every text box's right-click tile card
        KillerFamily.Layout.ShortcutHints.Initialize(Settings.Get, Settings.Set);
        ThemeManager.Initialize();
        Shell.RailSizes.Init();
        Controls.AnimationSwitch.Start();
        // A self-test closes a dialog and goes on with the next one, so nothing fades or slides in it.
        if (Environment.GetCommandLineArgs().Skip(1).FirstOrDefault()?.StartsWith("--selftest", StringComparison.Ordinal) == true) Controls.Anim.Enabled = false;
        FilmGrain.Initialize();
        Controls.GrainTexture.Publish();
        LocaleManager.Initialize();
        Controls.MenuIcons.Install();
    }

    /// <summary>Windows is signing out or shutting down, and no window can stop it from ending the app.</summary>
    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        if (!e.Cancel) e.Cancel = HoldsSignOut();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        ReleaseOnExit();
        base.OnExit(e);
    }

    internal void ReleaseOnExit()
    {
        // One that fails must not keep the others from running, or the tray icon would outlive the app.
        static void Try(Action release)
        {
            try { release(); }
            catch (Exception error) { System.Diagnostics.Trace.WriteLine($"KillerShot: quitting: {error.Message}"); }
        }
        Try(() => _camera?.Dispose());
        Try(() => _studio?.Dispose());
        Try(ImageDrag.Cleanup);
        // Only the running app owns the playback copies. A command line call, a second launch or a
        // self-test exits here too and must not delete a clip the running app is playing; the
        // startup wipe still clears copies a crashed session left.
        if (_instance != null || DemoMode.IsDemo) Try(VideoCaptures.WipePlayback);
        _wakeWait?.Unregister(null);
        _wake?.Dispose();
        Try(() => Tray?.Dispose());
        if (_instance != null)
        {
            try { _instance.ReleaseMutex(); } catch { }
            _instance.Dispose();
        }
    }
}
