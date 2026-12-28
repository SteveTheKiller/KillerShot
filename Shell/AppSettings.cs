using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using KillerShot.Controls;

// App Settings (Ctrl+, or the gear under Theme on the rail). The app-wide choices used to sit on
// the About card. The shared About and What's new code (Shell/About.cs, Shell/WhatsNew.cs) still
// reads and writes them by their old names, so those names stay here as controls that are never
// shown: the kit code keeps working unchanged, and the dialog's own boxes bind to these.
namespace KillerShot.Shell
{
    public partial class MainWindow
    {
        // The values behind App Settings, under the names the About and What's new code use.
        private readonly CheckBox AboutStartupUpdateCheck = new();
        private readonly CheckBox AboutStartWithWindows = new();
        private readonly CheckBox AboutWhatsNewCheck = new();
        private readonly CheckBox PrintScreenKeyToggle = new();
        private readonly CheckBox CloseToTrayCheck = new();
        private readonly ComboBox RenderModeCombo = new()
        {
            Items =
            {
                new ComboBoxItem { Tag = "Auto" },
                new ComboBoxItem { Tag = "Hardware" },
                new ComboBoxItem { Tag = "Software" },
            },
        };

        private AppSettingsDialog? _appSettings;

        /// <summary>True while the App Settings window is open.</summary>
        internal bool AppSettingsOpen => _appSettings?.IsVisible == true;

        internal Window? TestAppSettingsWindow => _appSettings;

        /// <summary>The handlers MainWindow.xaml used to wire on these controls.</summary>
        private void InitAppSettingsValues()
        {
            CloseToTrayCheck.Checked += CloseToTray_Changed;
            CloseToTrayCheck.Unchecked += CloseToTray_Changed;
            RenderModeCombo.SelectionChanged += RenderMode_SelectionChanged;
            SettingsButton.ToolTip = AppSettingsTooltip();
        }

        /// <summary>The gear's tooltip: the window's name and its shortcut, which the family
        /// tooltip drops when shortcut hints are off.</summary>
        private string AppSettingsTooltip()
            => KillerFamily.Layout.ShortcutHints.WithHint(Loc("Str_Settings_Title"), "Ctrl+,");

        private void SettingsButton_Click(object sender, RoutedEventArgs e) => ShowAppSettings();

        /// <summary>Opens App Settings, or brings the open window forward. Each box reads its value
        /// fresh as the window opens.</summary>
        internal void ShowAppSettings()
        {
            if (_appSettings is { } open)
            {
                if (open.Leaving) open.Closed += (_, _) => ShowAppSettings();   // asked for again while it fades out
                else open.Activate();
                return;
            }
            // One card at a time: the F1 list and About step aside.
            if (ShortcutsOverlay.Visibility == Visibility.Visible) FadeOverlayOut(ShortcutsOverlay);
            if (AboutOverlay.Visibility == Visibility.Visible) FadeOverlayOut(AboutOverlay);
            SyncAppSettingsValues();

            var dialog = new AppSettingsDialog(this);
            Bind(dialog.StartWithWindowsBox, AboutStartWithWindows);
            Bind(dialog.StartupUpdateCheckBox, AboutStartupUpdateCheck);
            Bind(dialog.WhatsNewBox, AboutWhatsNewCheck);
            Bind(dialog.CloseToTrayBox, CloseToTrayCheck);
            Bind(dialog.PrintScreenKeyBox, PrintScreenKeyToggle);
            BindingOperations.SetBinding(dialog.RenderModeBox, ComboBox.SelectedIndexProperty,
                new Binding(nameof(ComboBox.SelectedIndex)) { Source = RenderModeCombo, Mode = BindingMode.TwoWay });

            // Each click goes to the handler the About card's box used.
            dialog.StartWithWindowsBox.Click += AboutStartWithWindows_Click;
            dialog.StartupUpdateCheckBox.Click += AboutStartupUpdateCheck_Click;
            dialog.WhatsNewBox.Click += AboutWhatsNewCheck_Click;
            dialog.PrintScreenKeyBox.Click += PrintScreenKey_Click;
            dialog.AnimationsBox.IsChecked = AnimationSwitch.On;
            dialog.AnimationsBox.Click += (_, _) => AnimationSwitch.On = dialog.AnimationsBox.IsChecked == true;

            // A self-test window that shows without focus, or invisibly, gets a settings window that does too.
            dialog.ShowActivated = ShowActivated;
            if (Opacity < 1) dialog.Opacity = Opacity;
            dialog.Closed += (_, _) =>
            {
                if (_appSettings != dialog) return;
                _appSettings = null;
                if (IsActive && !TypingInField()) SettingsButton.Focus();   // a text box somebody is typing in keeps the keyboard
            };
            _appSettings = dialog;
            AppSettingsOpening(dialog);
            FitSettingsToAppSize();
            dialog.Show();
        }

        /// <summary>Linux takes out what its desktop can't do.</summary>
        partial void AppSettingsOpening(AppSettingsDialog dialog);

        /// <summary>A shown box follows the value control both ways, so a click lands on the value
        /// before its handler reads it, and a change made elsewhere (the tray menu, the What's new
        /// card) shows at once.</summary>
        private static void Bind(CheckBox shown, CheckBox value)
            => BindingOperations.SetBinding(shown, ToggleButton.IsCheckedProperty,
                new Binding(nameof(ToggleButton.IsChecked)) { Source = value, Mode = BindingMode.TwoWay });

        /// <summary>Reads every value from where it is kept: the About controller, the registry Run
        /// value, App, the rendering service and the Print Screen setting.</summary>
        private void SyncAppSettingsValues()
        {
            AboutStartupUpdateCheck.IsChecked = Features.About.AboutController.StartupCheckEnabled;
            AboutStartWithWindows.IsChecked =
                KillerFamily.Deployment.StartupRegistration.IsEnabled(Services.AppInfo.DisplayName);
            _syncingCloseToTray = true;
            CloseToTrayCheck.IsChecked = App.CloseToTray;
            _syncingCloseToTray = false;
            SyncRenderModeRadios();
            SyncPrintScreenKey();
            SyncWhatsNewChecks();
        }

        /// <summary>The main window hides for a capture and when it goes to the tray. An owned
        /// window does not hide with it, so App Settings follows it by hand.</summary>
        private void AppSettingsFollowOwner()
        {
            if (_appSettings is not { } window) return;
            if (IsVisible) { if (!window.IsVisible) window.Show(); }
            else if (window.IsVisible) window.Hide();
        }

        private void RelocalizeAppSettings()
        {
            SettingsButton.ToolTip = AppSettingsTooltip();
            _appSettings?.Relocalize();
        }
    }
}
