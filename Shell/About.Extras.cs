using System.Windows;
using KillerShot.Features.About;
using KillerShot.Services;
using System.Windows.Controls;
using System.Windows.Media;

namespace KillerShot.Shell
{
    /// <summary>
    /// APP-OWNED: KillerShot's additions to the shared About core (Shell/About.cs), and the handlers
    /// behind the App Settings boxes (Shell/AppSettings.cs): Start with Windows (which starts in the
    /// tray), Close to system tray (on by default, kept in KillerShot's own settings), the Print
    /// Screen key and the rendering mode. Also dims the classic frame behind an open overlay.
    /// </summary>
    public partial class MainWindow : IAboutStartup, IAboutExtras
    {
        bool IAboutStartup.StartWithWindows { set => AboutStartWithWindows.IsChecked = value; }

        /// <summary>Runs as the About card is filled: one overlay at a time, and the App Settings
        /// values read their current state.</summary>
        void IAboutExtras.SyncExtraRows()
        {
            if (ShortcutsOverlay.Visibility == Visibility.Visible) ShortcutsOverlay.Visibility = Visibility.Collapsed;
            // The 98SE title bar: the rail button's tooltip without its key.
            AboutCaptionText.Text = Loc("Str_TT_About").Replace(" (F12)", "");
            SyncRenderModeRadios();
            _syncingCloseToTray = true;
            CloseToTrayCheck.IsChecked = App.CloseToTray;
            _syncingCloseToTray = false;
            SyncPrintScreenKey();
        }

        // ---- What's new (Shell/WhatsNew.cs) ----

        // One overlay at a time: the F1 card and About step aside before the card fades in. The
        // card's wordmark and grain are in its markup, as on the About card.
        partial void ShowingWhatsNew()
        {
            if (ShortcutsOverlay.Visibility == Visibility.Visible) FadeOverlayOut(ShortcutsOverlay);
            if (AboutOverlay.Visibility == Visibility.Visible) FadeOverlayOut(AboutOverlay);
            if (!_whatsNewClipFollowsTheme)
            {
                // The clip is a local value cut to one theme's corner, so a theme change cuts it again.
                _whatsNewClipFollowsTheme = true;
                Services.ThemeManager.ThemeChanged += () => Dispatcher.BeginInvoke(new System.Action(() => { SpaceWhatsNewNotes(); ClipWhatsNewNotes(); }),
                    System.Windows.Threading.DispatcherPriority.Background);
            }
            SpaceWhatsNewNotes();
            ClipWhatsNewNotes();
        }

        /// <summary>The About card's tagline is beside the icon under the name in letters, or below the icon and name in one piece.
        /// The mark changes its size with every change between the two.</summary>
        private void AboutMark_SizeChanged(object sender, SizeChangedEventArgs e) =>
            AboutMarkTagline.Visibility = AboutMark.HasPiece ? Visibility.Visible : Visibility.Collapsed;

        private bool _whatsNewClipFollowsTheme;

        /// <summary>KillerPDF's header: it copies the title bar, whose 27px icon sits 4px down and hangs
        /// past the 29px bar into the toolbar. The card has no toolbar, so the notes pane drops to leave
        /// the same gap under the icon as over it. 98SE names the card in its caption band and hides
        /// the logo with the title bar's wordmark (WordmarkVisibility), so the pane needs no drop.
        /// The icon and name in one piece (AppMark.cs) fills the bar, and the same drop leaves room for its border's shadow.</summary>
        private void SpaceWhatsNewNotes()
        {
            double top = 0;
            if (TryFindResource("UseDialogCaption") is not true)
            {
                double bar = TryFindResource("TitleBarHeight") is double b ? b : 29;
                double icon = TryFindResource("TitleIconSize") is double s ? s : 27;
                double shift = TryFindResource("TitleLogoTransform") is TranslateTransform t ? t.Y : 0;
                double above = (bar - icon) / 2 + shift;
                top = System.Math.Max(0, System.Math.Round(above + icon + above - bar));
            }
            WhatsNewNotes.Margin = new Thickness(4, top, 4, 4);
            // The choice and Got it center on the whole band down to the notes, not on the bar alone.
            WhatsNewActions.Margin = new Thickness(0, 0, 0, -top);
        }

        private void WhatsNewNotesClip_SizeChanged(object sender, SizeChangedEventArgs e) => ClipWhatsNewNotes();

        /// <summary>A Border's CornerRadius never clips its children, and the notes' ScrollViewer
        /// clips square, so lines scrolling under the top and bottom edges painted over the rounded
        /// corners. The clip follows the pane's inner edge: the theme's corner less the 1px border.</summary>
        private void ClipWhatsNewNotes()
        {
            double width = WhatsNewNotesClip.ActualWidth, height = WhatsNewNotesClip.ActualHeight;
            if (width <= 0 || height <= 0) return;
            double corner = TryFindResource("ControlCornerRadius") is CornerRadius r ? r.TopLeft : 0;
            double radius = System.Math.Max(0, corner - 1);
            WhatsNewNotesClip.Clip = new RectangleGeometry(new Rect(0, 0, width, height), radius, radius);
        }

        // Self-tests and the demo leave the card alone, and record nothing, so a real start after
        // an update still shows it. Settings.Set writes at once, so WhatsNewRemembered is not needed.
        partial void SkipWhatsNew(ref bool skip)
        {
            string[] args = Environment.GetCommandLineArgs();
            skip |= DemoMode.IsDemo
                || args.Skip(1).Any(a => a.StartsWith("--selftest", StringComparison.OrdinalIgnoreCase));
        }

        // ---- Use KillerShot for the Print Screen key ----

        private bool _syncingOptionsPrintScreen;

        private void PrintScreenKey_Click(object? sender, RoutedEventArgs e) => SetPrintScreenKey(PrintScreenKeyToggle.IsChecked == true);

        /// <summary>The tray menu changed it: App Settings shows the new state if it is open.</summary>
        internal void PrintScreenKeyChangedElsewhere() => SyncPrintScreenKey();

        /// <summary>The Print Screen checkbox, with what it does in its tooltip.</summary>
        private void SyncPrintScreenKey()
        {
            bool was = _syncingOptionsPrintScreen;
            _syncingOptionsPrintScreen = true;
            PrintScreenKeyToggle.IsChecked = PrintScreenKey.Enabled;
            PrintScreenKeyToggle.ToolTip = Loc("Str_CS_PrintScreenKeyHint");
            _syncingOptionsPrintScreen = was;
        }

        /// <summary>Turns the Print Screen switch on or off, then claims the shortcuts again, which
        /// puts the hook on or takes it off (Native/PrintScreenHook.cs).</summary>
        private void SetPrintScreenKey(bool on)
        {
            try { PrintScreenKey.Enabled = on; }
            catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
            {
                StatusText.Text = error.Message;
            }
            _shortcutHost?.RegisterShortcuts();
            BuildShortcutRows();
            SyncPrintScreenKey();
            if (on) App.OfferPrintScreenHelper();   // so it works over admin windows too
        }


        partial void OnOverlayShowing(UIElement overlay)
        {
            ClassicFrameChrome.Opacity = 0.42;
            OpenTip.Close(this);   // it has a window of its own and would stay above the card
        }

        // A fade that lands after another overlay took its place (Esc on Capture settings, then
        // F1 inside the fade) leaves the frame dimmed behind the overlay now showing.
        partial void OnOverlayHidden(UIElement overlay)
        {
            if (!AnyOverlayOpen) ClassicFrameChrome.Opacity = 1;
        }

        // ---- Start with Windows ----

        /// <summary>Writes the Run value with the tray argument, then shows what the registry
        /// actually holds, so a refused write unchecks the box again.</summary>
        private void AboutStartWithWindows_Click(object? sender, RoutedEventArgs e)
        {
            KillerFamily.Deployment.StartupRegistration.Set(Services.AppInfo.DisplayName,
                AboutStartWithWindows.IsChecked == true, AboutController.StartArgument);
            AboutStartWithWindows.IsChecked =
                KillerFamily.Deployment.StartupRegistration.IsEnabled(Services.AppInfo.DisplayName);
        }

        // ---- Close to system tray ----

        private bool _syncingCloseToTray;

        private void CloseToTray_Changed(object sender, RoutedEventArgs e)
        {
            if (!_syncingCloseToTray) App.CloseToTray = CloseToTrayCheck.IsChecked == true;
        }

        // ---- Rendering mode ----

        private bool _syncingRenderMode;

        private void SyncRenderModeRadios()
        {
            _syncingRenderMode = true;
            string mode = Services.RenderModeService.Choice.ToString();
            RenderModeCombo.SelectedItem = RenderModeCombo.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(item => (string?)item.Tag == mode);
            _syncingRenderMode = false;
        }

        private void RenderMode_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (_syncingRenderMode || RenderModeCombo.SelectedItem is not ComboBoxItem { Tag: string tag }) return;
            if (System.Enum.TryParse<Services.RenderChoice>(tag, out var choice))
                Services.RenderModeService.Set(choice);
        }
    }
}
