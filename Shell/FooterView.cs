using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Shapes;
using KillerFamily.Layout;
using KillerShot.Services;

// The footer's view cell, as KillerPDF has it: icon radio buttons with the accent underline on the
// one in use. They pick the library's view (F5 to F9) and its grouping, and with a picture open
// they bring the library up in that view. Strip placement lives on the sidebar's and the carousel's
// right-click cards. Scenes (F10) is on the rail, not here.
namespace KillerShot.Shell
{
    public partial class MainWindow
    {
        private static readonly double[] ZoomMenuSteps = [0.25, 0.5, 0.75, 1, 1.5, 2, 4];
        private static readonly (DockSide Side, string Key, string Arrow)[] StripSides =
        [
            (DockSide.Left, "Str_Dock_Left", "Left"), (DockSide.Top, "Str_Dock_Top", "Up"),
            (DockSide.Right, "Str_Dock_Right", "Right"), (DockSide.Bottom, "Str_Dock_Bottom", "Down"),
        ];

        private readonly List<(RadioButton Button, string View)> _footerViews = [];
        private readonly List<(RadioButton Button, string Group)> _footerGroups = [];
        private readonly List<(RadioButton Button, string View)> _footerStripViews = [];
        private bool _footerSyncing;

        private void InitFooterView()
        {
            // The glyph is 98SE's and the contrast themes', the name is the cut icon's.
            foreach (var (view, glyph, icon, key, keys) in new[]
            {
                ("shelves", "\uECA5", "footer-album", "Str_Lib_ViewShelves", "F5"),
                ("grid", "\uE80A", "footer-list", "Str_Lib_ViewGrid", "F7"),
                ("timeline", "\uE823", "footer-timeline", "Str_Lib_ViewTimeline", "F8"),
                ("files", "\uE8B7", "footer-folder", "Str_Lib_ViewFiles", "F6"),
            })
            {
                string target = view;
                var button = FooterRadio("FooterLibraryView", glyph, key, keys, () => ShowLibraryView(target));
                KillerFamily.Controls.CutIcon.SetNamed(button, icon);
                _footerViews.Add((button, view));
                FooterLibraryViews.Children.Add(button);
            }
            Library.ViewChanged += SyncFooterView;
            StripDock.LayoutChanged += SyncFooterView;
            NavigationDock.LayoutChanged += SyncFooterView;
            FooterBar.LayoutUpdated += SyncPortableFooterLayout;
            PortableDivider.Beside = PortableBadge;
            DressFooterTexts();
            ThemeManager.ThemeChanged += DressFooterTexts;
            Closed += (_, _) => ThemeManager.ThemeChanged -= DressFooterTexts;
            SyncFooterView();
        }

        // 98SE's texts are at full strength, on a gray that swallows a paler one, as in the kit's FooterCorner.
        private void DressFooterTexts()
        {
            FooterBar.Resources["FooterButtonHeight"] = TryFindResource("CutPaper") is true ? 24.0 : 20.0;
            foreach (var text in new[] { VersionLabel, PortableBadge, FooterCopyright })
                KillerFamily.Controls.FooterLink.SetRest(text, ThemeManager.Current == Services.Theme.SE98 ? 1 : 0.75);
        }

        private void SyncPortableFooterLayout(object? sender, EventArgs e)
        {
            // Keep the interactive controls readable before secondary attribution at narrow widths. FooterParts counts in the
            // footer's own units, which the app size draws larger.
            var copyright = PortableBadge.IsVisible && FooterParts.ActualWidth < 900 ? Visibility.Collapsed : Visibility.Visible;
            if (FooterCopyright.Visibility != copyright)
            {
                FooterCopyright.Visibility = copyright;
                // The copyright only hides beside PORTABLE, which is then the last text, so it takes the
                // copyright's 25px trailing space and stays 8px clear of the corner grip.
                PortableBadge.Margin = new Thickness(0, 0, copyright == Visibility.Collapsed ? 25 : 0, 0);
                // The line between the two is there only while both are.
                PortableDivider.Beside = copyright == Visibility.Collapsed ? FooterCopyright : PortableBadge;
                return;
            }
            var controls = FooterViewCell.Children.OfType<StackPanel>().Single();
            double controlsWidth = controls.Margin.Left + controls.Margin.Right + controls.Children.OfType<FrameworkElement>()
                .Where(child => child.IsVisible).Sum(child => child.ActualWidth + child.Margin.Left + child.Margin.Right);
            if (Math.Abs(FooterViewCell.MinWidth - controlsWidth) > .5)
            {
                FooterViewCell.MinWidth = controlsWidth;
                return;
            }
            // PORTABLE lives in the branding cell, so that cell's width already makes room for it.
            double informationWidth = Math.Max(0, FooterParts.ActualWidth - FooterViewCell.DesiredSize.Width
                - FooterBrandingCell.DesiredSize.Width - 60);
            if (Math.Abs(ImageInfoText.MaxWidth - informationWidth) > .5)
                ImageInfoText.MaxWidth = informationWidth;
        }

        /// <summary>A tooltip that follows the language, with its shortcut after it.</summary>
        private static StackPanel RailTip(string labelKey, string? keys)
        {
            var label = new TextBlock();
            label.SetResourceReference(TextBlock.TextProperty, labelKey);
            var tip = new StackPanel { Orientation = Orientation.Horizontal };
            tip.Children.Add(label);
            if (keys != null) tip.Children.Add(new TextBlock { Text = " (" + keys + ")" });
            return tip;
        }

        /// <summary>One radio button: a glyph, a tooltip that follows the language with its shortcut
        /// after it, and the same name for a screen reader. Click, not Checked, so the one already
        /// in use still brings the library up over a picture.</summary>
        private RadioButton FooterRadio(string group, object content, string labelKey, string? keys, Action pick)
        {
            var button = new RadioButton { GroupName = group, Content = content };
            button.SetResourceReference(StyleProperty, "FooterModeButton");
            button.SetResourceReference(AutomationProperties.NameProperty, labelKey);
            button.ToolTip = RailTip(labelKey, keys);
            button.Click += (_, _) => { if (!_footerSyncing) pick(); };
            return button;
        }

        /// <summary>A view from the footer or F5 to F9, with the library brought up over a picture.</summary>
        private void ShowLibraryView(string view)
        {
            Library.SetView(view);
            if (_scenesShown || _doc != null && !_libraryShown) ToggleLibrary();
            SyncFooterView();
        }

        private void ShowLibraryGroup(string group)
        {
            Library.SetGroup(group);
            if (_scenesShown || _doc != null && !_libraryShown) ToggleLibrary();
            SyncFooterView();
        }

        private static Border FooterSeparator()
        {
            var line = new Border { Width = 1, Height = 14, Margin = new Thickness(5, 0, 5, 0) };
            line.SetResourceReference(Border.BackgroundProperty, "CardBorderBrush");
            return line;
        }

        /// <summary>Shows the buttons that apply and marks the ones in use.</summary>
        private void SyncFooterView()
        {
            bool library = Library.Visibility == Visibility.Visible;
            bool picture = !library && !_scenesShown && _doc != null;
            FooterZoomControls.Visibility = picture ? Visibility.Visible : Visibility.Collapsed;
            _footerSyncing = true;
            try
            {
                string stripView = StripDock.Side.ToString();
                foreach (var (button, view) in _footerStripViews) button.IsChecked = stripView == view;
                // Over a picture none is underlined: the library is not what is showing.
                foreach (var (button, view) in _footerViews) button.IsChecked = library && Library.CurrentView == view;
                // The timeline is a line of days, so it is always by date.
                bool grouped = Library.CurrentView != "timeline" && !Library.FilesActive;
                foreach (var (button, group) in _footerGroups)
                {
                    button.IsEnabled = grouped;
                    button.IsChecked = library && !Library.FilesActive && Library.CurrentGroup == group;
                }
            }
            finally { _footerSyncing = false; }
        }

        private void ZoomOutBtn_Click(object sender, RoutedEventArgs e) => ZoomStep(-1);
        private void ZoomInBtn_Click(object sender, RoutedEventArgs e) => ZoomStep(+1);

        /// <summary>The zoom level opens a menu of Fit and the common sizes, the current one checked.</summary>
        private void ZoomLevelBtn_Click(object sender, RoutedEventArgs e)
        {
            ZoomMenu.Items.Clear();
            var fit = new MenuItem { Header = Loc("Str_Btn_Fit"), InputGestureText = "Ctrl+0", IsCheckable = true, IsChecked = _fitMode };
            fit.Click += (_, _) => ZoomToFit();
            ZoomMenu.Items.Add(fit);
            ZoomMenu.Items.Add(new Separator());
            foreach (double z in ZoomMenuSteps)
            {
                double level = z;
                var item = new MenuItem
                {
                    Header = Services.NumberText.Percent((int)Math.Round(z * 100)),
                    InputGestureText = z == 1 ? "Ctrl+1" : "",
                    IsCheckable = true,
                    IsChecked = !_fitMode && Math.Abs(Editor.Zoom - z) < 0.001,
                };
                item.Click += (_, _) => SetZoom(level);
                ZoomMenu.Items.Add(item);
            }
            ZoomMenu.PlacementTarget = ZoomLevelBtn;
            ZoomMenu.Placement = PlacementMode.Top;
            ZoomMenu.IsOpen = true;
        }
    }
}
