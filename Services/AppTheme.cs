using System.IO;
using System.Windows;
using System.Windows.Media;

namespace KillerShot.Services
{
    /// <summary>
    /// KillerShot's side of the family theme engine. ThemeManager.cs is the KillerUI template and
    /// is never edited here; everything particular to KillerShot comes in through its hooks: the
    /// saved settings, the Dark/Teal first run, the values in Themes/App, and the tokens
    /// KillerShot's own views derive.
    /// </summary>
    internal static class AppTheme
    {
        /// <summary>Call once before ThemeManager.Initialize.</summary>
        internal static void Configure()
        {
            ThemeManager.GetSetting = Settings.Get;
            ThemeManager.SetSetting = Settings.Set;
            ThemeManager.SetDefaults(Theme.Dark, dark: Accent.Teal, light: Accent.Green, black: Accent.Teal, se98: Accent.Blue);
            ThemeManager.AppTokens = AppTokens;
            ThemeManager.AppDerivedTokens = AppDerivedTokens;

            // Trash Polka's background ink on every dialog, picker and preview window, not just the main window.
            // Capture surfaces never take it: the region overlay paints plain black and the capture chrome windows are
            // transparent, so neither matches a palette brush; the main window and print preview mark their own parts.
            Controls.ThemeMotif.EnableForAllWindows();
            // Dialog captions (Controls/DialogChrome.cs) and their title icon.
            Controls.DialogChrome.AppName = "KillerShot";
            Controls.DialogChrome.WordmarkSplit = 6;
            Controls.DialogChrome.IconUri = new Uri("pack://application:,,,/Resources/kst-icon.ico");
            Controls.AppMark.Art = KillerFamily.Controls.WordmarkArt.Own;   // the icon and the name in one piece

            // KillerShot has no switch for a translator's external strings file, so the kit's
            // live-reload hook stays off. Stated here so the compiler knows it is deliberate.
            LocaleManager.ExternalFile = null;
        }

        private static string FileName(Theme theme) => theme == Theme.SE98 ? "98SE" : theme.ToString();

        // Before the family contract: KillerShot's per-theme values, then its accent values, then
        // its defaults for whatever a theme left unsaid.
        private static void AppTokens(ResourceDictionary d, Theme theme, Accent accent)
        {
            Merge(d, $"Themes/App/{FileName(theme)}.xaml", overwrite: true);
            if (ThemeManager.SupportsAccents(theme))
                Merge(d, $"Themes/App/Accents/{FileName(theme)}/{accent}.xaml", overwrite: true);
            Merge(d, "Themes/App/Defaults.xaml", overwrite: false);
            // No FileNameTransform or TitleLogoMargin here: the title bar keeps KillerPDF's block from ThemeManager.
        }

        // After the family contract: tokens built from family ones.
        private static void AppDerivedTokens(ResourceDictionary d, Theme theme, Accent accent)
        {
            // The password and album unlock fields sit on the field surface.
            ThemeManager.Mirror(d, "InputFieldBrush", "SurfaceBrush");

            // 98SE's raised frame around About, Shortcuts and the dialogs takes the window frame's
            // outer pair and the family bevel's inner pair; the other themes draw none.
            bool square = theme == Theme.SE98;
            var clear = Frozen(Colors.Transparent);
            ThemeManager.SetIfAbsent(d, "OverlayBevelOuterLightBrush", square ? d["FrameOuterLightBrush"] : clear);
            ThemeManager.SetIfAbsent(d, "OverlayBevelOuterDarkBrush", square ? d["FrameOuterDarkBrush"] : clear);
            ThemeManager.SetIfAbsent(d, "OverlayBevelInnerLightBrush", square ? d["BevelLightBrush"] : clear);
            ThemeManager.SetIfAbsent(d, "OverlayBevelInnerDarkBrush", square ? d["BevelDarkBrush"] : clear);

            // The album manager's rows, as in the KillerNotes and Killendar database dialogs
            // (Services/DatabaseRowPalette.cs, copied from KillerNotes).
            DatabaseRowPalette.Complete(d);

            // The close button's red hover stops one row short of the bar's foot, so it never touches the page
            // or the title bar tabs under it. 98SE's bevelled 18px button is already shorter.
            double closeFull = d["CaptionButtonHeight"] is double closeHeight ? closeHeight : 29.0;
            double closeRoom = (d["TitleBarHeight"] is double closeBar ? closeBar : 29.0) - 1;
            ThemeManager.SetIfAbsent(d, "CaptionCloseHeight", Math.Min(closeFull, closeRoom));
            ThemeManager.SetIfAbsent(d, "CaptionCloseAlignment", closeFull < closeRoom ? VerticalAlignment.Center : VerticalAlignment.Top);
            // The Files tab template's placement transform (FilesWorkspace.xaml). No theme
            // moves the tabs, so it stays the identity until one does.
            d["TabPlacementTransform"] = Transform.Identity;
        }

        private static void Merge(ResourceDictionary d, string path, bool overwrite)
        {
            ResourceDictionary source;
            try { source = new ResourceDictionary { Source = new Uri($"pack://application:,,,/{path}") }; }
            catch (IOException) { return; }   // no file for this theme or accent
            foreach (object key in source.Keys)
                if (overwrite || !d.Contains(key)) d[key] = source[key];
        }

        private static SolidColorBrush Frozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }
}
