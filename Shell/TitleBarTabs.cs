using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerShot.Services;

// ============================================================
// Files tabs up top, KillerScan's and KillerNotes' "Tabs in title bar" (their Shell/TitleBarTabs.cs).
// The window card's "Tabs in title bar" tile moves the Files folder tabs out of their own row above
// the Files page and into the row right above the page, with their feet tucked into the page's top
// edge, so the active tab still runs into its folder. On unless turned off on the card, as in
// KillerScan.
//
// KillerShot keeps its toolbar in a row of its own between the title bar and the page, so "the row
// right above the page" depends on the toolbar (Steve 2026-11-30):
//   - Toolbar hidden: the title bar, right-aligned before the caption buttons, leaving at least
//     TitleTabGrab of empty bar after the search to drag the window by, as in KillerNotes.
//   - Toolbar showing: the toolbar row's right end. The toolbar gives the tabs up to half its row
//     and lays its buttons out in the rest, sending what no longer fits to its More menu.
//   - 98SE: a navy Win98 caption has no tabs in it, so only the toolbar row takes them, as
//     KillerScan's 98SE puts them in its scan row.
// Either way the strip stays inside the page's rounded top corners. When the room is too short
// for TitleTabsShown tabs at TitleTabMin, the tabs sit in their own row as before; the setting
// stays on and they come back up once there is room again.
//
// The band lives in RootGrid while it is up, across the title bar and content rows and above
// both, so one placement serves either row. It keeps the title bar's fixed size at any app size,
// as the wordmark and caption buttons do. KillerShot's tabs carry a folder icon, so they take
// KillerScan's widths (150 to 120), not KillerNotes' narrower note tabs.
// ============================================================
namespace KillerShot.Shell
{
    public partial class MainWindow
    {
        private const string TabsInTitleBarSetting = "TabsInTitleBar";
        internal const double TitleTabMax = 150, TitleTabMin = 120, TitleTabGrab = 120, TitleTabGap = 8;
        internal const int TitleTabsShown = 3;
        private const double ToolbarRightMargin = 18;

        private enum TitleTabRow { Own, TitleBar, Toolbar }

        private bool _tabsInTitleSetting;
        private TitleTabRow _titleTabRow = TitleTabRow.Own;
        private double _titleTabLeft, _titleTabWidth, _titleTabTop, _toolbarTabReserve;
        private bool _titleTabsQueued;

        private Files.FilesWorkspace TitleTabWorkspace => Library.FilesWorkspace;

        /// <summary>InitLibrary's hook: reads the setting and re-runs the fit whenever an input to it changes.</summary>
        private void InitTitleBarTabs()
        {
            _tabsInTitleSetting = Settings.Get(TabsInTitleBarSetting) != "0";
            var workspace = TitleTabWorkspace;
            workspace.TabLayoutChanged += QueueTitleTabs;
            RootGrid.SizeChanged += (_, _) => QueueTitleTabs();
            TitleLead.SizeChanged += (_, _) => QueueTitleTabs();
            if (CloseBtn.Parent is FrameworkElement captionButtons) captionButtons.SizeChanged += (_, _) => QueueTitleTabs();
            ToolbarGrid.IsVisibleChanged += (_, _) => QueueTitleTabs();
            if (ToolbarGrid.Parent is FrameworkElement toolbarRows) toolbarRows.SizeChanged += (_, _) => QueueTitleTabs();
            WorkspaceGrid.SizeChanged += (_, _) => QueueTitleTabs();
            ContentPane.SizeChanged += (_, _) => QueueTitleTabs();
            Library.IsVisibleChanged += (_, _) => QueueTitleTabs();
            Library.ViewChanged += QueueTitleTabs;
            NavigationDock.LayoutChanged += QueueTitleTabs;
            Loaded += (_, _) => QueueTitleTabs();
            DpiChanged += (_, _) => QueueTitleTabs();
            ThemeManager.ThemeChanged += QueueTitleTabsForTheme;
            Closed += (_, _) => ThemeManager.ThemeChanged -= QueueTitleTabsForTheme;
        }

        private void QueueTitleTabsForTheme() => Dispatcher.BeginInvoke(
            new Action(() => UpdateTitleTabs(force: true)), DispatcherPriority.Loaded);

        private void QueueTitleTabs()
        {
            if (_titleTabsQueued) return;
            _titleTabsQueued = true;
            Dispatcher.BeginInvoke(new Action(() => { _titleTabsQueued = false; UpdateTitleTabs(); }), DispatcherPriority.Loaded);
        }

        internal bool TabsInTitleBar => _tabsInTitleSetting;

        /// <summary>Self-test hook: hides or shows the toolbar at once, without the glide.</summary>
        internal void TestSetToolbarHidden(bool hidden) => SetToolbarHidden(hidden, announce: false);
        internal void SetTabsInTitleBar(bool on)
        {
            _tabsInTitleSetting = on;
            Settings.Set(TabsInTitleBarSetting, on ? "1" : "0");
            UpdateTitleTabs(force: true);
        }

        /// <summary>Puts the tabs in the title bar, the toolbar row or their own row, whichever applies now.</summary>
        private void UpdateTitleTabs(bool force = false)
        {
            var row = TitleTabsFit(out double left, out double width, out double top, out double reserve);
            bool moved = row != TitleTabRow.Own && (Math.Abs(left - _titleTabLeft) > 0.25 || Math.Abs(width - _titleTabWidth) > 0.01
                || Math.Abs(top - _titleTabTop) > 0.01 || Math.Abs(reserve - _toolbarTabReserve) > 0.25);
            if (!force && row == _titleTabRow && !moved) return;
            _titleTabRow = row;
            _titleTabLeft = left;
            _titleTabWidth = width;
            _titleTabTop = top;
            _toolbarTabReserve = row == TitleTabRow.Toolbar ? reserve : 0;
            PlaceTitleTabBand();
            // Moving the band moves the page under it (its own row closes or opens), so fit once more after that
            // layout; the second pass finds nothing moved and stops.
            QueueTitleTabs();
        }

        /// <summary>
        /// Which row the strip goes in, by the rule in the header. Left, width and top place the band in RootGrid;
        /// reserve is how much of the toolbar's right end the band takes, in the toolbar's own units.
        /// </summary>
        private TitleTabRow TitleTabsFit(out double left, out double width, out double top, out double reserve)
        {
            left = width = top = reserve = 0;
            var workspace = TitleTabWorkspace;
            if (!_tabsInTitleSetting || !IsLoaded || Library.Visibility != Visibility.Visible || !Library.FilesActive
                || !workspace.TabsShown)
                return TitleTabRow.Own;
            var card = workspace.ActiveTab.FootEdge;
            if (card == null || !card.IsVisible || card.ActualWidth <= 0 || !card.IsDescendantOf(RootGrid)) return TitleTabRow.Own;

            bool toolbar = ToolbarGrid.IsVisible && ToolbarGrid.ActualHeight > 0.5 && ToolbarGrid.Parent is FrameworkElement;
            bool retro = ThemeManager.Current == Theme.SE98;
            if (!toolbar && retro) return TitleTabRow.Own;

            var radius = TryFindResource("PanelCornerRadius") is CornerRadius r ? r : new CornerRadius(0);
            double cardLeft = card.TranslatePoint(new Point(radius.TopLeft, 0), RootGrid).X;
            double cardRight = card.TranslatePoint(new Point(card.ActualWidth - radius.TopRight, 0), RootGrid).X;
            double from, to;
            FrameworkElement? rows = toolbar ? (FrameworkElement)ToolbarGrid.Parent : null;
            if (rows != null)
            {
                // The toolbar row: up to its right half, ending where the toolbar ends today.
                double rowLeft = rows.TranslatePoint(new Point(0, 0), RootGrid).X;
                double rowRight = rows.TranslatePoint(new Point(rows.ActualWidth - ToolbarRightMargin, 0), RootGrid).X;
                from = Math.Max(rowLeft + (rowRight - rowLeft) / 2, cardLeft);
                to = Math.Min(rowRight, cardRight);
            }
            else
            {
                double titleEnd = TitleLead.TranslatePoint(new Point(TitleLead.ActualWidth, 0), RootGrid).X;
                double buttons = CloseBtn.Parent is FrameworkElement caption && caption.IsVisible
                    ? caption.TranslatePoint(new Point(0, 0), RootGrid).X : RootGrid.ActualWidth;
                from = Math.Max(titleEnd + TitleTabGrab, cardLeft);
                to = Math.Min(buttons - TitleTabGap, cardRight);
            }
            if (!FitTitleTabs(from, to, workspace.TabCount, out left, out width)) return TitleTabRow.Own;

            // The band's foot ends one stroke of the page's top border below the page's top edge, and one
            // stroke more off whole device rows (KillerUI TabTuck), as the tab row tucks the page under it.
            Point edge = card.TranslatePoint(new Point(0, 0), RootGrid);
            double stroke = card.TranslatePoint(new Point(0, card.BorderThickness.Top), RootGrid).Y - edge.Y;
            bool offRows = KillerFamily.Windowing.TabTuck.OffWholeRows(workspace.TabBand)
                || KillerFamily.Windowing.TabTuck.OffWholeRows(card);
            double tuck = stroke + KillerFamily.Windowing.TabTuck.Extra(offRows, stroke);
            var band = workspace.TabBand;
            // The band's laid-out height is the same in every row; measuring it here instead flips with the
            // constraint its last parent gave it, and the fit never settles.
            double height = !double.IsNaN(band.Height) ? band.Height
                : band.ActualHeight > 0 ? band.ActualHeight : band.DesiredSize.Height;
            top = edge.Y + tuck - height;

            if (rows != null)
            {
                // The toolbar stops TitleTabGap short of the band, in its own (scaled) units.
                double bandLeftInRow = RootGrid.TranslatePoint(new Point(left - TitleTabGap, 0), rows).X;
                reserve = Math.Max(0, rows.ActualWidth - ToolbarRightMargin - bandLeftInRow);
                return TitleTabRow.Toolbar;
            }
            return TitleTabRow.TitleBar;
        }

        /// <summary>
        /// KillerNotes' fit arithmetic. From and to bound the stretch, tabs is the open tab count. Width is the band's
        /// whole width, the tabs plus the new tab button (and the overflow button when not all fit), right-aligned on
        /// <paramref name="to"/>.
        /// </summary>
        internal static bool FitTitleTabs(double from, double to, int tabs, out double left, out double width)
        {
            left = width = 0;
            double room = to - from;
            double button = Files.FilesWorkspace.TabButtonRoom;
            if (!(room >= TitleTabsShown * TitleTabMin + 2 * button)) return false;
            int count = Math.Max(1, tabs);
            if (count * TitleTabMin + button <= room)
                width = Math.Min(TitleTabMax, (room - button) / count) * count + button;
            else
            {
                double strip = room - 2 * button;
                int shown = Math.Max(1, (int)(strip / TitleTabMin));
                width = Math.Min(TitleTabMax, strip / shown) * shown + 2 * button;
            }
            left = to - width;
            return true;
        }

        /// <summary>Moves the band between its row above the Files page and RootGrid, and makes room in the toolbar.</summary>
        private void PlaceTitleTabBand()
        {
            var workspace = TitleTabWorkspace;
            var band = workspace.TabBand;
            bool up = _titleTabRow != TitleTabRow.Own;
            if (up)
            {
                if (!ReferenceEquals(band.Parent, RootGrid))
                {
                    (band.Parent as Panel)?.Children.Remove(band);
                    RootGrid.Children.Add(band);
                }
                Grid.SetRow(band, 0);
                Grid.SetRowSpan(band, 2);
                Grid.SetColumnSpan(band, 1);
                Panel.SetZIndex(band, 5);
                band.HorizontalAlignment = HorizontalAlignment.Left;
                band.VerticalAlignment = VerticalAlignment.Top;
                // The tabs are clickable inside the caption; the rest of the bar stays the window's to drag.
                System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(band, true);
                if (double.IsNaN(band.Width) || Math.Abs(band.Width - _titleTabWidth) > 0.01) band.Width = _titleTabWidth;
                var margin = new Thickness(_titleTabLeft, _titleTabTop, 0, 0);
                if (band.Margin != margin) band.Margin = margin;
                workspace.SetTitleTabs(true, TitleTabMin, TitleTabMax);
            }
            else
            {
                workspace.ReturnTabBand();
                band.ClearValue(WidthProperty);
                band.ClearValue(Grid.RowSpanProperty);
                band.HorizontalAlignment = HorizontalAlignment.Stretch;
                band.ClearValue(VerticalAlignmentProperty);
                band.SetResourceReference(MarginProperty, "TabBarMargin");
                System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(band, false);
                workspace.SetTitleTabs(false, 0, 0);
            }
            var toolbarMargin = new Thickness(0, 2, ToolbarRightMargin + _toolbarTabReserve, 2);
            if (ToolbarGrid.Margin != toolbarMargin)
            {
                ToolbarGrid.Margin = toolbarMargin;
                QueueToolbarReflow();
            }
        }

        /// <summary>
        /// The window card's tile, beside the toolbar's (SystemMenu.Extras.cs). It dims on 98SE with the toolbar
        /// hidden, where the tabs keep their own row. E737 is KillerScan's glyph for the same tile.
        /// </summary>
        private KillerFamily.Controls.CardTile TabsInTitleTile()
        {
            bool enabled = ThemeManager.Current != Theme.SE98 || !_toolbarHidden;
            return new KillerFamily.Controls.CardTile(char.ConvertFromUtf32(0xE737), Loc("Str_Sys_TabsInTitle"), null,
                () => SetTabsInTitleBar(!_tabsInTitleSetting), false, enabled)
            { Checked = _tabsInTitleSetting, Id = "TabsInTitle" };
        }
    }
}
