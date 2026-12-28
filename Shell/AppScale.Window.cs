using System;
using System.Windows;
using System.Windows.Input;

namespace KillerShot.Shell
{
    // KillerShot's half of the kit app scale (Shell/AppScale.cs). The kit still scales ScaleHost;
    // this only grows the window's minimum size with the scale, so a larger UI never clips the
    // capture bar or the album below the title bar and footer, which grow with the scale too.
    public partial class MainWindow
    {
        private const double BaseContentMinHeight = 400;
        private const double BaseTitleHeight = 36, BaseFooterHeight = 24;
        private const double BaseMinWidth = 640;

        /// <summary>The footer is outside ScaleHost and takes the app's size the kit's way (TitleBarSize.Footer). Called with
        /// the title bar's own sizing, so it follows the theme and the display too (TitleBarTabs.cs).</summary>
        private void SizeFooter()
        {
            double tall = KillerFamily.Windowing.TitleBarSize.Footer(BaseFooterHeight, _appScale, FooterParts, FooterGrip);
            var row = RootGrid.RowDefinitions[2];
            if (row.Height.Value == tall) return;
            row.Height = new GridLength(tall);
            // Trash Polka pins its ink to the window: a taller footer moves the surfaces over it, so they repaint.
            if (IsLoaded) Dispatcher.BeginInvoke(new Action(KillerShot.Controls.ThemeMotif.Retune), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        /// <summary>The app size a Ctrl+Shift key asks for (Shortcuts.cs), or null for any other key:
        /// Plus and Minus step it by 5%, 0 puts it back to 100%.</summary>
        private double? AppSizeFor(Key key) => key switch
        {
            Key.OemPlus or Key.Add => _appScale + 0.05,
            Key.OemMinus or Key.Subtract => _appScale - 0.05,
            Key.D0 or Key.NumPad0 => 1.0,
            _ => null,
        };

        partial void ApplyAppScaleTo(double scale, ref bool handled)
        {
            // The Files tab tuck depends on the scale. The kit sets the new transform after this hook, and
            // the strip reads its old size until layout runs, so the tuck is measured once the new size is
            // laid out, still before that frame is drawn (KillerUI TabTuck).
            EventHandler? tuck = null;
            tuck = (_, _) => { LayoutUpdated -= tuck; Library.FilesWorkspace.RefreshTabTuck(); };
            LayoutUpdated += tuck;
            GrowTitleBar();   // and the footer (TitleBarTabs.cs)
            KillerFamily.Windowing.WorkAreaFit.SetMinimum(this, BaseMinWidth * Math.Max(1.0, scale),
                (BaseTitleHeight + BaseFooterHeight + BaseContentMinHeight) * scale);
            if (IsLoaded) FitSettingsToAppSize();   // SettingsWindows.cs
        }
    }
}
