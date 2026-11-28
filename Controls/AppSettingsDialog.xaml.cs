using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShot.Services;

namespace KillerShot.Controls;

/// <summary>
/// App Settings: the app-wide choices (start with Windows, the update check, What's new, close to
/// tray, the Print Screen key, shortcut hints and rendering) in the family dialog frame. A modeless
/// window owned by the main window, so it never sits in a capture as a modal would, and it hides
/// with the main window. The window only lays the boxes out; Shell/AppSettings.cs binds them to the
/// values they stand for and sends every click to the existing handler.
/// </summary>
public partial class AppSettingsDialog : Window
{
    public AppSettingsDialog(Window owner)
    {
        InitializeComponent();
        // A self-test may build the window under a main window that was never shown; WPF only
        // accepts an owner that has a window handle.
        if (PresentationSource.FromVisual(owner) != null) Owner = owner;
        TaskbarIdentity.Track(this);
        var titleFrames = BitmapDecoder.Create(new Uri("pack://application:,,,/Resources/kst-icon.ico"),
            BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames;
        TitleIcon.Source = titleFrames[0];
        Relocalize();
        Loaded += (_, _) => Anim.FadeIn(RootBorder);
        Loaded += (_, _) => KillerFamily.Windowing.WorkAreaFit.Fit(this, keepMargin: true);
        PreviewKeyDown += Dialog_PreviewKeyDown;
    }

    /// <summary>Puts the window title in the current language.</summary>
    public void Relocalize() => Title = "KillerShot - " + LocaleManager.Loc("Str_Settings_Title");

    /// <summary>Esc closes the window, after an open drop-down has taken its own Esc. Ctrl+, closes
    /// it as well, since the same keys opened it.</summary>
    private void Dialog_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.OemComma && e.KeyboardDevice.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            Close();
            return;
        }
        if (e.Key != Key.Escape) return;
        if (RenderModeBox.IsDropDownOpen) return;
        if (Keyboard.FocusedElement is DependencyObject focused && DropDownOpenAround(focused)) return;
        e.Handled = true;
        Close();
    }

    private static bool DropDownOpenAround(DependencyObject node)
    {
        if (ItemsControl.ItemsControlFromItemContainer(node) is ComboBox { IsDropDownOpen: true }) return true;
        for (DependencyObject? at = node; at is Visual; at = VisualTreeHelper.GetParent(at))
            if (at is ComboBox { IsDropDownOpen: true }) return true;
        return false;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DialogChrome.Drag(this, e);
}
