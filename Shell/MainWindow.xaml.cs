using System.Windows;
using System.Windows.Input;
using KillerShot.Features.About;

// The main window's constructor and the handlers that belong to no feature. The rest of MainWindow
// is split by surface: Chrome.cs (caption buttons, placement, grain), ThemeFlyout.cs, About.cs,
// EditorHost.cs (the editor and its toolbar), CaptureSettingsPanel.cs, FooterView.cs, Shortcuts.cs
// and ShortcutsOverlay.cs.
namespace KillerShot.Shell
{
    public partial class MainWindow : Window
    {
        private readonly TrayHost? _shortcutHost;

        public MainWindow() : this(App.Instance.Tray) { }

        /// <summary>The key that runs a capture now, or null when it is off or another program has it.</summary>
        private string? KeyOf(Capture.ShortcutAction action) => _shortcutHost != null ? _shortcutHost.KeyOf(action) : Services.CaptureSettings.ShortKey(action);

        private void OnKeysChanged()
        {
            Library.KeysChanged();
            SyncSceneActions();
            SaySharedKeys();
            ShowWaylandKeys();
        }
        partial void ShowWaylandKeys();

        internal MainWindow(TrayHost? shortcutHost)
        {
            _shortcutHost = shortcutHost;
            InitializeComponent();
            if (shortcutHost != null)
            {
                shortcutHost.KeysChanged += OnKeysChanged;
                Closed += (_, _) => shortcutHost.KeysChanged -= OnKeysChanged;
            }
            InitAppSettingsValues();
            InitChromeExtras();
            new KillerFamily.Accessibility.OverlayFocus(this)
                .Track(ShortcutsOverlay, AboutOverlay, WhatsNewOverlay);
            this.IsVisibleChanged += FollowOwnerVisibility;
            var titleFrames = System.Windows.Media.Imaging.BitmapDecoder.Create(
                new System.Uri("pack://application:,,,/Resources/kst-icon.ico"),
                System.Windows.Media.Imaging.BitmapCreateOptions.None,
                System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames;
            foreach (var icon in new[] { WordmarkTitleIcon, PlainTitleIcon, WhatsNewTitleIcon })
            {
                icon.Source = titleFrames[0];
            }

            RestoreWindowPlacement();
            InitAppScale();
            SourceInitialized += MainWindow_SourceInitialized;
            ApplyGrainTexture();
            Loaded += (_, _) =>
            {
                FadeInContent();
                ZoomToFit();
                Editor.Focus();
                // Once after an update, the new version's changelog (Shell/WhatsNew.cs). Loaded runs
                // when the editor first shows, so a start in the tray waits for the editor to open.
                Dispatcher.BeginInvoke(new Action(ShowWhatsNewAfterUpdate),
                    System.Windows.Threading.DispatcherPriority.Background);
                _about.CheckOnStartup();
            };

            Controls.FlyoutPlacement.UsePane(FlyoutCorner);
            // Back from the tray: the same window, faded in as on first open.
            this.IsVisibleChanged += (_, e) => { if (e.NewValue is true && IsLoaded) FadeInContent(); };
#if WINDOWS
            // The editor can be picked in Window mode like any other app's window.
            SourceInitialized += (_, _) => Capture.WindowCapture.AllowOwnWindow(new System.Windows.Interop.WindowInteropHelper(this).Handle, true);
            Closed += (_, _) => Capture.WindowCapture.AllowOwnWindow(new System.Windows.Interop.WindowInteropHelper(this).Handle, false);
#endif

            InitThemePicker();
            InitLanguageMenu();
            // After InitLanguageMenu: the toolbar captions are read through Loc(). The layout
            // places the buttons first, then the style builds their content.
            InitToolbarLayout();
            InitToolbarStyle();
            InitEditor();
            InitQrReader();
            Services.CardColors.Apply();   // the card brushes the library and the strip draw on
            InitLibrary();
            InitStrip();
            InitFooterView();
            InitWorkspaceMenus();
            InitImageDrop();
            RefreshPortableBadge();

            _about = new AboutController(this);
            VersionLabel.Text = "v" + Services.AppInfo.Version;
            // In code, not XAML: the markup compiler drops kfc:FooterLink.Click on a static class.
            KillerFamily.Controls.FooterLink.AddClickHandler(VersionLabel, VersionLabel_Click);
#if WINDOWS
            // Installing a portable copy is Windows only; a Linux package installs KillerShot.
            KillerFamily.Controls.FooterLink.AddClickHandler(PortableBadge, Install_Click);
#endif
        }
    }
}
