using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Navigation;
using KillerShot.Controls;

namespace KillerShot.Shell;

/// <summary>
/// The Linux side of the window chrome. Shell/Chrome.cs and Chrome.Extras.cs drive WPF's
/// WindowChrome and the Win32 caption, so the Linux build leaves them out, as Killendar's does, and
/// this file gives the shared window files the same hooks: placement, grain, the fade-in, the
/// caption buttons, the toolbar drag and the resize grip.
/// </summary>
public partial class MainWindow
{
    /// <summary>The XAML translator drops the names of grid rows and columns, so the toolbar's row is found through its grid.</summary>
    private RowDefinition ToolbarRowDef => ((Grid)ToolbarGrid.Parent!).RowDefinitions[0];

    /// <summary>A Linux copy comes from its package, never from a portable run, so the badge stays collapsed.</summary>
    private void RefreshPortableBadge() { }

    private static readonly string[] GrainBrushNames =
        { "GrainBrush", "TitleGrainBrush", "ToolbarGrainBrush", "StatusGrainBrush", "FlyoutGrainBrush" };

    /// <summary>Call from the constructor after InitializeComponent. The Windows half also hooks the
    /// Win32 system menu, the DWM frame and the snap edges, which Linux window managers own.</summary>
    private void InitChromeExtras()
    {
        // The generated page only declares the window's key, mouse and text events. Without this no shortcut works.
        HookEvents();
        // The family chrome is the frame, so the window manager draws none of its own, as in Killendar.
        WindowDecorations = Avalonia.Controls.WindowDecorations.None;
        Avalonia.Media.TextOptions.SetTextRenderingMode(this, Avalonia.Media.TextRenderingMode.Antialias);   // gray smoothing, as the Windows app draws
        KillerFamily.Compat.WindowShadow.Give(this);
        // The translator drops the page's own WindowChrome, and without it no edge sizes the window.
        System.Windows.Shell.WindowChrome.SetWindowChrome(this, new System.Windows.Shell.WindowChrome { ResizeBorderThickness = new Thickness(8) });
        TitleBarGrid.Background = Avalonia.Media.Brushes.Transparent;   // so its empty parts take the pointer
        TitleBarGrid.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || InChrome(e.Source as Avalonia.Visual)) return;
            if (e.ClickCount == 2) MaximizeBtn_Click(this, new RoutedEventArgs());
            else BeginMoveDrag(e);
        };
        InitializeSystemMenu();   // a right-click on the title bar, or Alt+Space
        // The mouse's back and forward buttons (Shell/MouseHistory.cs), one step as the button comes up, as on Windows.
        AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (e.InitialPressMouseButton is not (Avalonia.Input.MouseButton.XButton1 or Avalonia.Input.MouseButton.XButton2)) return;
            e.Handled = true;
            HistoryStep(e.InitialPressMouseButton == Avalonia.Input.MouseButton.XButton1 ? -1 : 1);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Services.ThemeManager.ThemeChanged += UpdateCaptionGlyphs;
        // Avalonia keeps the page's own binding to a theme color after the code sets another one, so a new theme painted the
        // editor's pane behind the Files tabs, where SyncContentPane had cleared it.
        Services.ThemeManager.ThemeChanged += SyncContentPane;
        PropertyChanged += (_, e) =>
        {
            if (e.Property != WindowStateProperty) return;
            UpdateCaptionGlyphs();
            TakeNormalPlace();
        };
        Opened += (_, _) => UpdateCaptionGlyphs();
        // A shortcut recorder suspends every global shortcut while it listens, so leaving the
        // window ends the recording instead of leaving Print Screen dead until the user returns.
        Deactivated += (_, _) => OnDeactivated(EventArgs.Empty);
        Closed += (_, _) =>
        {
            Services.ThemeManager.ThemeChanged -= UpdateCaptionGlyphs;
            Services.ThemeManager.ThemeChanged -= SyncContentPane;
            StopRecording(apply: null);
            DetachDocument();
            _strip?.Dispose();
            _navigationStrip?.Dispose();
        };
    }

    /// <summary>What leaving the window does. Named like WPF's override so the self-test reaches it.</summary>
    private void OnDeactivated(EventArgs e) => StopRecording(apply: null);

    /// <summary>A press on a caption button, the search box or another chrome control is not a drag.</summary>
    private static bool InChrome(Avalonia.Visual? at)
    {
        for (; at != null; at = Avalonia.VisualTree.VisualExtensions.GetVisualParent(at))
            if (at is Avalonia.StyledElement e && KillerFamily.Compat.Wpf.GetInChrome(e)) return true;
        return false;
    }

    /// <summary>98SE shows Win98's drawn minimize, maximize and restore glyphs; every other theme
    /// keeps the font glyphs.</summary>
    private void UpdateCaptionGlyphs()
    {
        if (ClassicMinimizeGlyph == null) return;
        bool classic = Services.ThemeManager.Current == Services.Theme.SE98;
        bool restored = WindowState == WindowState.Maximized;
        // The maximize glyph turns into the restore glyph while the window fills the screen.
        MaximizeGlyph.Text = restored ? "" : "";
        MinimizeGlyph.IsVisible = MaximizeGlyph.IsVisible = !classic;
        ClassicMinimizeGlyph.IsVisible = classic;
        ClassicMaximizeGlyph.IsVisible = classic && !restored;
        ClassicRestoreGlyph.IsVisible = classic && restored;
    }

    /// <summary>App hook: set <paramref name="save"/> to false to keep the saved bounds as they are.</summary>
    partial void AdjustSaveWindowPlacement(ref bool save);

    /// <summary>Closing the editor puts it in the tray, as on Windows, while Close to system tray is on and the desktop has a
    /// tray (DesktopTray). Everywhere else it is an exit, and so is a logout, which must not find a window that stays. The exit
    /// goes through RequestExit, which asks about unsaved edits and flushes the marks first, and the window closes for real
    /// once the app is on its way out. Any other main window (the self-tests make their own) closes as it does on Windows: for
    /// real, unless Close to system tray is off, which makes every close an exit there too.
    /// It takes WPF's argument, not Avalonia's. An override with Avalonia's would replace the kit's own close
    /// step, and its base.OnClosing(e) would call an empty method, so an open menu or tooltip would outlive the window.</summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        bool editor = ReferenceEquals(App.Instance.EditorWindow, this);
        if (!App.Instance.IsExiting && (editor || !App.CloseToTray))
        {
            e.Cancel = true;
            bool asked = e is Avalonia.Controls.WindowClosingEventArgs { CloseReason: Avalonia.Controls.WindowCloseReason.WindowClosing };
            if (!editor || !asked || !App.CloseToTray || !DesktopTray.Available) Dispatcher.BeginInvoke(new Action(App.Instance.RequestExit));
            // A dialog that waits for an answer would be out of reach. Windows doesn't let the window behind one close either.
            else if (!OwnedWindows.Any(w => w.IsDialog && w.IsVisible)) HideToTray();
            return;
        }
        base.OnClosing(e);
        // Saved here, because a closed window no longer knows where it was. Hide has already saved a
        // hidden one, which may not know either.
        if (!e.Cancel && IsVisible) SavePlacement();
    }

    /// <summary>Hidden to the tray or for a capture, the window can be closed without showing again.</summary>
    public override void Hide()
    {
        if (IsVisible)
        {
            SavePlacement();
            _normalPlace = WindowPlacement.IsMaximized(this) ? _normalPlace ?? RestoreBounds : null;
        }
        base.Hide();
    }

    /// <summary>The place a window that hid while it was maximized goes back to once it isn't maximized anymore.</summary>
    private Rect? _normalPlace;

    /// <summary>Shown again, the window is maximized if it was. An X11 desktop forgets that as the window hides, and reads it again as
    /// the window appears. Under Wayland the window that appears is a new one, which can only ask once it is there.</summary>
    public override void Show()
    {
        InTray = false;
        if (IsVisible || _normalPlace is not { } normal) { base.Show(); return; }
        if (!Capture.DesktopSession.IsWayland)
        {
            // It keeps the size it hid with. One that asks for its normal size just then is drawn smaller than the desktop makes it.
            WindowState = WindowState.Maximized;
            base.Show();
            return;
        }
        _normalPlace = null;
        (Width, Height) = (normal.Width, normal.Height);
        base.Show();
        WindowState = WindowState.Maximized;
    }

    /// <summary>Puts the window in its normal place, which an X11 desktop no longer knows once it was hidden. It moves while it is
    /// hidden, and gets its size back when it stops being maximized.</summary>
    private void TakeNormalPlace()
    {
        if (WindowState != WindowState.Normal || _normalPlace is not { } normal) return;
        if (!IsVisible) { Position = new((int)normal.X, (int)normal.Y); return; }
        _normalPlace = null;
        (Width, Height) = (normal.Width, normal.Height);
    }

    /// <summary>Brings the window to the front, maximized if it was. An X11 desktop restores a minimized window itself once it is
    /// activated, and one told to be Normal first loses its maximizing. A Wayland desktop has no request for an app to raise its own
    /// window and never says that one was minimized, so there a window that isn't in front is put away and shown again.</summary>
    internal void ComeBack()
    {
        bool wayland = Capture.DesktopSession.IsWayland, away = !IsVisible, behind = wayland && !away && !IsActive;
        var state = WindowPlacement.IsMaximized(this) || _normalPlace != null ? WindowState.Maximized : WindowState.Normal;
        if (away) Show();
        if (wayland || away) Restore();
        if (behind && !OwnedWindows.Any(dialog => dialog.IsVisible))   // a dialog would lose the window it belongs to
        {
            Hide();
            Show();
        }
        Activate();
        // A desktop can refuse, and then the app does it after all.
        if (WindowState == WindowState.Minimized) Avalonia.Threading.DispatcherTimer.RunOnce(Restore, TimeSpan.FromSeconds(0.5));

        void Restore() { if (IsVisible && WindowState == WindowState.Minimized) WindowState = state; }
    }

    private void SavePlacement()
    {
        // Maximized ever since it hid, the window still has the place that was saved then.
        bool savePlacement = _normalPlace == null;
        AdjustSaveWindowPlacement(ref savePlacement);
        if (savePlacement) WindowPlacement.Save(this, Services.ThemeManager.SetSetting);
    }

    private bool _hidingToTray;
    private int _hideGeneration;

    /// <summary>Whether closing put the window away. One that hides for a capture comes back by itself.</summary>
    internal bool InTray { get; private set; }

    /// <summary>Fades the window out and hides it, keeping everything in it. It fades back in when
    /// shown again.</summary>
    private void HideToTray()
    {
        if (_hidingToTray) return;
        StopRecording(apply: null);
        _hidingToTray = true;
        CommitPendingText();
        int generation = ++_hideGeneration;
        Anim.FadeOut(RootGrid, () =>
        {
            // Asked to show again during the fade, or the app is going: leave the window be.
            if (generation != _hideGeneration || App.Instance.IsExiting) return;
            Hide();
            _hidingToTray = false;
            InTray = true;
        });
    }

    /// <summary>Show was asked for while the window was still fading out: the hide is called off
    /// and the window fades back in.</summary>
    internal void CancelHideToTray()
    {
        if (!_hidingToTray) return;
        _hidingToTray = false;
        _hideGeneration++;
        FadeInContent();
    }

    /// <summary>Without a tray, closing always quits, so App Settings doesn't offer the choice there.</summary>
    partial void AppSettingsOpening(AppSettingsDialog dialog) =>
        dialog.CloseToTrayBox.IsVisible = dialog.CloseToTrayNote.IsVisible = DesktopTray.Available;

    partial void BeforeWorkAreaFit();
    private bool _opened;

    private void MainWindow_SourceInitialized(object? sender, EventArgs e)
    {
        // Every Show comes here, not only the first as on Windows, and a tall window keeps its height after that.
        if (!_opened) BeforeWorkAreaFit();
        _opened = true;
        // A default or saved size larger than this monitor's work area is shrunk and moved onto it.
        KillerFamily.Windowing.WorkAreaFit.Fit(this);
        foreach (var grip in new[] { ResizeGripDots, ResizeGripLines })
            grip.Cursor = Services.LayoutDirection.GripCursor(grip.FlowDirection);
    }

    private void ApplyGrainTexture() => GrainTexture.Apply(this, GrainBrushNames);

    /// <summary>Content fade-in on open; RootGrid starts at Opacity="0" in XAML.</summary>
    private void FadeInContent() => Anim.FadeIn(RootGrid);

    private void RestoreWindowPlacement() => WindowPlacement.Restore(this, Services.ThemeManager.GetSetting);

    /// <summary>The grip's corner follows the layout: bottom-left in a right-to-left window.</summary>
    private void ResizeGrip_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (WindowState != WindowState.Normal) return;
        e.Handled = true;
        var grip = sender as FrameworkElement ?? this;
        DragEdge(grip.FlowDirection == FlowDirection.RightToLeft ? Avalonia.Controls.WindowEdge.SouthWest : Avalonia.Controls.WindowEdge.SouthEast);
    }

    /// <summary>The toolbar's empty space drags the window like the title bar.</summary>
    private void Toolbar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        DragMove();
    }

    private void MinimizeBtn_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void MaximizeBtn_Click(object sender, RoutedEventArgs e)
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => Close();

    private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        // No handler for the link or a failed launch must not take the window down.
        try { Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        e.Handled = true;
    }
}
