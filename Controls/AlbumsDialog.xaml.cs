using System.Windows;
using System.Windows.Input;
using KillerShot.Services;

namespace KillerShot.Controls;

/// <summary>
/// The album manager, the KillerShot counterpart of the KillerNotes and Killendar database
/// dialogs, in the family dialog frame (AlbumsDialog.xaml). The album and library controls
/// themselves stay in MainWindow, where their handlers live; the window lends them to this card
/// while it is open and takes them back when it closes.
/// </summary>
internal partial class AlbumsDialog : Window
{
    private bool _leaving;   // fading out
    internal bool Leaving => _leaving;

    public AlbumsDialog(Window owner, FrameworkElement body)
    {
        InitializeComponent();
        Owner = owner;
        TaskbarIdentity.Track(this);
        Title = "KillerShot - " + LocaleManager.Loc("Str_Album_Title");
        BodyHost.Content = body;
        Loaded += (_, _) => Anim.FadeIn(RootBorder);
        Closing += (_, e) =>
        {
            if (e.Cancel || !Anim.FadeOutAndClose(this, ref _leaving)) return;
            e.Cancel = true;
            RootBorder.IsHitTestVisible = false;   // its buttons open prompts, which would go with it
        };
        Loaded += (_, _) => KillerFamily.Windowing.WorkAreaFit.Fit(this, keepMargin: true);
        KeyDown += (_, e) => { if (e.Key == Key.Escape && !e.Handled) { e.Handled = true; Close(); } };
    }

    /// <summary>Takes the body out again so MainWindow can put it back where it lives.</summary>
    public void Release() => BodyHost.Content = null;

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();
}
