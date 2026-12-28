using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KillerShot.Services;

namespace KillerShot.Controls;

/// <summary>
/// Capture Settings and Video Settings each open in one of these: a modeless window, so the main
/// window stays usable while it is open, free to move past the main window's edge. The card itself
/// (chrome and controls) lives in MainWindow.xaml, where its handlers are; MainWindow lends it to
/// this window while it is open and takes it back when it closes, as it does for the album manager.
/// </summary>
public sealed class SettingsCardWindow : Window
{
    private readonly string _titleKey;
    private readonly Grid _frame = new();   // takes the app size, so the card goes home without it
    internal FrameworkElement Card { get; }
    private bool _leaving;   // fading out
    internal bool Leaving => _leaving;

    public SettingsCardWindow(Window owner, FrameworkElement card, string titleKey)
    {
        _titleKey = titleKey;
        // A self-test may lay the card out under a main window that was never shown; WPF only
        // accepts an owner that has a window handle.
        if (PresentationSource.FromVisual(owner) != null) Owner = owner;
        Relocalize();
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        UseLayoutRounding = true;
        this.SnapsToDevicePixels = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
        TaskbarIdentity.Track(this);
        Card = card;
        _frame.Children.Add(card);
        Content = _frame;
        Loaded += (_, _) => Anim.FadeIn(card);
        Closing += (_, e) => { if (!e.Cancel && Anim.FadeOutAndClose(this, ref _leaving)) e.Cancel = true; };
        Loaded += (_, _) => KillerFamily.Windowing.WorkAreaFit.Fit(this, keepMargin: true);
    }

    /// <summary>Puts the window title in the current language.</summary>
    public void Relocalize() => Title = "KillerShot - " + LocaleManager.Loc(_titleKey);

    /// <summary>Draws the card at the app's size. Called again when that changes, as this window stays open meanwhile.</summary>
    internal void FitAppSize(double scale) => KillerFamily.Windowing.DialogScale.Apply(this, _frame, scale);

    /// <summary>Takes the card out again so MainWindow can put it back where it lives.</summary>
    public void Release() => _frame.Children.Clear();

#if WINDOWS
    /// <summary>Closes an open tooltip before the card goes back to MainWindow. WPF keeps the area around a tooltip in the
    /// coordinates of the window it opened in, and lets go of it when the tooltip's control has no window. A card that
    /// goes back has one again at once, so the next mouse move asked for a point in the closed window and ended the app.
    /// Here the card is out while its window still exists, and WPF looks at the mouse once.</summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel) return;
        SizeToContent = SizeToContent.Manual;   // without its card it would shrink away from under the pointer
        Release();
        UpdateLayout();
        Mouse.Synchronize();
    }
#endif

    /// <summary>Moves the window by its top band, like a title bar.</summary>
    public void DragFrom(MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || e.ButtonState != MouseButtonState.Pressed) return;
        try { DragMove(); } catch (InvalidOperationException) { }
    }
}
