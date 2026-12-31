using System.Windows;
using KillerShot.Services;

namespace KillerShot.Shell
{
    /// <summary>The language menu's window half, and putting strings that were set from code back
    /// after a live language change.</summary>
    public partial class MainWindow
    {
        private Controls.LanguageMenu _languageMenu = null!;

        private void InitLanguageMenu()
        {
            // LangButton: a flyout hangs off its own button (family rule).
            _languageMenu = new Controls.LanguageMenu(LangMenu, LangButton, FlyoutCorner, RelocalizeDynamicUi);
            SaySharedKeys();
        }

        /// <summary>The tooltips of the buttons with a key every Killer app has (Shortcuts.cs). One that belongs to a capture isn't named.</summary>
        private void SaySharedKeys()
        {
            string Tip(string key, string keys) => KillerFamily.Layout.ShortcutHints.WithHint(Loc(key), SharedKeys(keys));
            LangButton.ToolTip = Tip("Str_TT_Language", "Alt+Shift+J");
            ThemeButton.ToolTip = Tip("Str_TT_Theme", "Alt+Shift+K");
            AboutVersionBlock.ToolTip = Tip("Str_KS_ReleaseNotes", "Shift+F12");
        }

        private void LangButton_Click(object sender, RoutedEventArgs e) => _languageMenu.Open();

        /// <summary>Look up a localized string.</summary>
        private string Loc(string key) => LocaleManager.Loc(key);

        /// <summary>Re-applies strings that were set from code. {DynamicResource Str_*} in XAML
        /// refreshes itself; this is the remainder.</summary>
        private void RelocalizeDynamicUi()
        {
            SaySharedKeys();
            RelocalizeToolbar();
            RefreshPortableBadge();
            BuildCaptureMenu();
            RefreshDocumentUi();
            RelocalizeSettingsWindows();
            RelocalizeAppSettings();
            if (CaptureSettingsOpen) SyncCaptureOptions();
            if (VideoSettingsOpen) SyncVideoOptions();
            if (CaptureSettingsOpen || VideoSettingsOpen) BuildShortcutRows();
            if (_albumsDialog != null || LibrarySettingsPopup.IsOpen) RefreshAlbumManager();
            StatusText.Text = "";
            App.Instance.Tray?.Relocalize();
        }
    }
}
