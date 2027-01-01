using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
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
// right above the page" depends on the toolbar:
//   - Toolbar hidden: the title bar, right-aligned before the caption buttons. They may begin right
//     after the search, because the icon and the name are there to drag the window by.
//   - Toolbar showing: their own row under the toolbar. Tabs after the toolbar's buttons, at the
//     right end of its row, read as more toolbar, not as the page's tabs.
//   - 98SE does the same with its own gray tabs, and its caption, which is shorter, grows to them
//     (KillerUI Controls/TitleTabs.cs, FilesWorkspace.DressClassicTabs).
// A wide sidebar pushes the page's edge in under the tabs. Then the row leans after the page, so the open
// tab still stands on it (KillerUI TitleTabs.Lean), and where that leaves the names too little room, a tab
// less shows. In 98SE and a Windows contrast theme nothing leans and the strip stays over the page.
// When the title bar is too short for TitleTabsShown tabs at TitleTabMin, the tabs sit in their own row;
// the setting stays on and they come back up once there is room again.
//
// The band lives in TitleTabHost while it is up, across the title bar and content rows and above
// both. The title bar grows with the app as one piece, the tabs with it (SizeTitleBar).
// KillerShot's tabs carry a folder icon, so they take
// KillerScan's widths (150 to 120), not KillerNotes' narrower note tabs.
// ============================================================
namespace KillerShot.Shell
{
    public partial class MainWindow
    {
        private const string TabsInTitleBarSetting = "TabsInTitleBar";
        internal const double TitleTabMax = 150, TitleTabMin = 120, TitleTabGrab = KillerFamily.Windowing.TitleTabs.Grab, TitleTabGap = 8;
        internal const int TitleTabsShown = 3;

        private enum TitleTabRow { Own, TitleBar }

        private bool _tabsInTitleSetting;
        private TitleTabRow _titleTabRow = TitleTabRow.Own;
        private double _titleTabLeft, _titleTabWidth, _titleTabTop;
        private bool _titleTabsQueued;
        // For a row that leans: how many tabs show (0 for as many as fit), their places, and what they were worked out from.
        private int _titleTabCount;
        private KillerFamily.Windowing.LeaningTab[] _titleTabLean = [];
        private (double From, double To, double PageFrom, double PageTo) _titleTabRoom;

        private Files.FilesWorkspace TitleTabWorkspace => Library.FilesWorkspace;

        /// <summary>InitLibrary's hook: reads the setting and re-runs the fit whenever an input to it changes.</summary>
        private void InitTitleBarTabs()
        {
            _tabsInTitleSetting = Settings.Get(TabsInTitleBarSetting) != "0";
            var workspace = TitleTabWorkspace;
            workspace.TabLayoutChanged += () => { LeanWithTabs(); QueueTitleTabs(); };
            RootGrid.SizeChanged += (_, _) => QueueTitleTabs();
            TitleLead.SizeChanged += (_, _) => QueueTitleTabs();
            if (CloseBtn.Parent is FrameworkElement captionButtons) captionButtons.SizeChanged += (_, _) => QueueTitleTabs();
            ToolbarGrid.IsVisibleChanged += (_, _) => QueueTitleTabs();
            if (ToolbarGrid.Parent is FrameworkElement toolbarRows) toolbarRows.SizeChanged += (_, _) => QueueTitleTabs();
            WorkspaceGrid.SizeChanged += (_, _) => QueueTitleTabs();
            ContentPane.SizeChanged += (_, _) => { LeanWithPage(); QueueTitleTabs(); };
            Library.IsVisibleChanged += (_, _) => QueueTitleTabs();
            Library.ViewChanged += QueueTitleTabs;
            NavigationDock.LayoutChanged += QueueTitleTabs;
            SizeTitleBar();   // from the first frame on: no theme, display scale or app size has to change for it
            Loaded += (_, _) => RefitTitleTabs();
            DpiChanged += (_, _) => RefitTitleTabs();
            ThemeManager.ThemeChanged += RefitTitleTabs;
            Closed += (_, _) => ThemeManager.ThemeChanged -= RefitTitleTabs;
        }

        // A new theme or display scale changes the sizes themselves, so the tabs are placed again even where they are.
        private void RefitTitleTabs()
        {
            SizeTitleBar();   // now, or one frame shows the last theme's height
            Dispatcher.BeginInvoke(new Action(() => UpdateTitleTabs(force: true)), DispatcherPriority.Loaded);
        }

        /// <summary>How much larger the title bar is drawn than it is laid out.</summary>
        private double TitleBarScale => KillerFamily.Windowing.TitleTabs.BarScale(BarSize, ThemeManager.Current == Services.Theme.SE98);

        /// <summary>The size the title bar and the footer are drawn at: the app's, up to where the screen still holds the 640 units
        /// their buttons need. Past that the album's button would lie over the search.</summary>
        private double BarSize
        {
            get
            {
                if (_appScale <= 1) return _appScale;
                double room = (SettingsWindowLimit ?? KillerFamily.Windowing.WorkAreaFit.Room(this))?.Width ?? SystemParameters.WorkArea.Width;
                return Math.Clamp(room / BaseMinWidth, 1, _appScale);
            }
        }

        // How many pixels a unit of a grown bar has, 0 while it has its own size.
        private double TitleBarPixels => TitleBarScale == 1 ? 0 : VisualTreeHelper.GetDpi(this).DpiScaleX * TitleBarScale;

        // The narrowest tab, whole pixels wide in a grown bar.
        private static double NarrowestTab(double pixels) => pixels > 0 ? Math.Ceiling(TitleTabMin * pixels - 0.001) / pixels : TitleTabMin;

        /// <summary>The title bar and everything in it grow with the app size, the kit's way (TitleBarSize.Grow). 98SE's caption
        /// also grows to the tabs in it.</summary>
        private void SizeTitleBar()
        {
            const string key = "TitleBarGridLength";
            TitleTabWorkspace.TitleBarScale = TitleBarScale;
            bool classic = ThemeManager.Current == Services.Theme.SE98;
            Resources.Remove(key);
            double own = TryFindResource(key) is GridLength theme ? theme.Value : 29;
            double tall = classic && _titleTabRow == TitleTabRow.TitleBar ? TitleTabWorkspace.ClassicTitleBar : own;
            double bar = KillerFamily.Windowing.TitleBarSize.Grow(TitleBarHost, tall, BarSize, classic, TitleTabHost);
            if (bar != own) Resources[key] = new GridLength(bar);
            // Close is a row short of the bar, so its red never touches the page. 98SE's is as tall as the two beside it.
            TitleBarHost.Resources["CaptionCloseHeight"] = classic ? TitleBarHost.Resources["CaptionButtonHeight"] : bar / TitleBarScale - 1;
            foreach (var part in new[] { TitleBarHost, TitleTabHost })
            {
                // Letters in a grown bar are gray at the edges, as in the page (AppScale.cs).
                if (TitleBarScale == 1)
                {
                    // WPF hands a visual only a stated value, so clearing alone would leave the letters gray at 100%.
                    TextOptions.SetTextRenderingMode(part, default);
                    part.ClearValue(TextOptions.TextRenderingModeProperty);
                }
                else TextOptions.SetTextRenderingMode(part, TextRenderingMode.Grayscale);
            }
            TitleBarSized();
            SizeFooter();   // the same moments (AppScale.Window.cs)
        }

        // A new app size (AppScale.Window.cs) grows the title bar with the page, and the tabs are fitted to the new bar.
        private void GrowTitleBar()
        {
            if (IsLoaded) RefitTitleTabs();
            else SizeTitleBar();
        }

        /// <summary>Windows drags the window by a strip of its own height, which follows the title bar's (Chrome.Extras.cs).</summary>
        partial void TitleBarSized();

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

        /// <summary>Puts the tabs in the title bar or their own row, whichever applies now.</summary>
        private void UpdateTitleTabs(bool force = false)
        {
            int count = _titleTabCount;
            var lean = _titleTabLean;
            var row = TitleTabsFit(out double left, out double width, out double top);
            bool moved = row != TitleTabRow.Own && (Math.Abs(left - _titleTabLeft) > 0.25 || Math.Abs(width - _titleTabWidth) > 0.01
                || Math.Abs(top - _titleTabTop) > 0.01 || count != _titleTabCount || !SameLean(lean, _titleTabLean));
            if (!force && row == _titleTabRow && !moved) return;
            if (row == TitleTabRow.TitleBar && _titleTabRow == TitleTabRow.Own && ThemeManager.Current == Services.Theme.SE98
                && !StillFitsInTallerBar()) return;
            _titleTabRow = row;
            _titleTabLeft = left;
            _titleTabWidth = width;
            _titleTabTop = top;
            SizeTitleBar();
            PlaceTitleTabBand();
            // Moving the band moves the page under it (its own row closes or opens), so fit once more after that
            // layout; the second pass finds nothing moved and stops.
            QueueTitleTabs();
        }

        /// <summary>98SE and a Windows contrast theme have upright tabs, which stay over the page.</summary>
        private bool TitleTabsLean => TryFindResource("CutPaper") is true && !SystemParameters.HighContrast;

        private static bool SameLean(KillerFamily.Windowing.LeaningTab[] one, KillerFamily.Windowing.LeaningTab[] other) =>
            one.Length == other.Length && one.Zip(other).All(pair => pair.First.Open == pair.Second.Open && Math.Abs(pair.First.Left - pair.Second.Left) < 0.01
                && Math.Abs(pair.First.Width - pair.Second.Width) < 0.01 && Math.Abs(pair.First.Amount - pair.Second.Amount) < 0.001);

        // The queued fit comes a frame late, and a leaning row shows that: the open tab would have a closed one's edges, or stand
        // beside its page. So a row that is up and stays up follows at once, here another open tab and below the page's edge.
        private void LeanWithTabs()
        {
            if (_titleTabRow == TitleTabRow.Own || !TitleTabsLean || !TitleTabWorkspace.TabsShown) return;
            if (!FitLeaningTabs(out double left, out double width)) return;
            (_titleTabLeft, _titleTabWidth) = (left, width);
            PlaceTitleTabBand();
        }

        private void LeanWithPage()
        {
            if (_titleTabRow == TitleTabRow.Own || !TitleTabsLean) return;
            if (TitleTabsFit(out double left, out double width, out _) == TitleTabRow.Own) return;
            (_titleTabLeft, _titleTabWidth) = (left, width);
            PlaceTitleTabBand();
        }

        /// <summary>98SE's bar grows to its tabs, and the icon and the name grow with it. Where that takes the room the tabs need, they
        /// went up and down without end and the app hung. So the taller bar is laid out and measured first, and is gone again
        /// before the next frame if they don't fit in it.</summary>
        private bool StillFitsInTallerBar()
        {
            bool queued = _titleTabsQueued;
            _titleTabsQueued = true;   // the sizes that change here ask for no new fit
            try
            {
                _titleTabRow = TitleTabRow.TitleBar;
                SizeTitleBar();
                RootGrid.UpdateLayout();
                if (TitleTabsFit(out _, out _, out _) == TitleTabRow.TitleBar) return true;
                _titleTabRow = TitleTabRow.Own;
                SizeTitleBar();
                RootGrid.UpdateLayout();
                return false;
            }
            finally { _titleTabsQueued = queued; }
        }

        /// <summary>
        /// Which row the strip goes in, by the rule in the header. Left, width and top place the band in TitleTabHost, in its
        /// units, which the app size draws larger or smaller.
        /// </summary>
        private TitleTabRow TitleTabsFit(out double left, out double width, out double top)
        {
            left = width = top = 0;
            var workspace = TitleTabWorkspace;
            if (!_tabsInTitleSetting || !IsLoaded || Library.Visibility != Visibility.Visible || !Library.FilesActive
                || !workspace.TabsShown)
                return TitleTabRow.Own;
            var card = workspace.ActiveTab.FootEdge;
            if (card == null || !card.IsVisible || card.ActualWidth <= 0 || !card.IsDescendantOf(RootGrid)) return TitleTabRow.Own;

            // A showing toolbar keeps the tabs in their own row under it.
            if (ToolbarGrid.IsVisible) return TitleTabRow.Own;

            var radius = TryFindResource("PanelCornerRadius") is CornerRadius r ? r : new CornerRadius(0);
            double cardLeft = card.TranslatePoint(new Point(radius.TopLeft, 0), TitleTabHost).X;
            double cardRight = card.TranslatePoint(new Point(card.ActualWidth - radius.TopRight, 0), TitleTabHost).X;
            double titleEnd = TitleLead.TranslatePoint(new Point(TitleLead.ActualWidth, 0), TitleTabHost).X;
            double buttons = CloseBtn.Parent is FrameworkElement caption && caption.IsVisible
                ? caption.TranslatePoint(new Point(0, 0), TitleTabHost).X : RootGrid.TranslatePoint(new Point(RootGrid.ActualWidth, 0), TitleTabHost).X;
            double from = Math.Max(titleEnd + TitleTabGrab, cardLeft);
            double to = Math.Min(buttons - ClassicButtonsGrowth() - TitleTabGap, cardRight);
            bool classic = ThemeManager.Current == Services.Theme.SE98;
            double ends = classic ? 2 * workspace.ClassicTabEnd(inTitle: true) : 0;
            (_titleTabCount, _titleTabLean) = (0, []);
            if (TitleTabsLean)
            {
                // The whole room, and the page's own sides: the tabs keep to the page by leaning.
                _titleTabRoom = (titleEnd + TitleTabGrab, buttons - TitleTabGap, card.TranslatePoint(new Point(0, 0), TitleTabHost).X,
                    card.TranslatePoint(new Point(card.ActualWidth, 0), TitleTabHost).X);
                if (!FitLeaningTabs(out left, out width)) return TitleTabRow.Own;
            }
            // In a grown bar layout rounds nothing, so the tabs' sides are put on whole pixels here.
            else if (!FitTitleTabs(from + ends, to, workspace.TabCount, out left, out width, TitleBarPixels)) return TitleTabRow.Own;
            left -= ends;
            width += ends;

            // The band's foot ends one stroke of the page's top border below the page's top edge, and one
            // stroke more off whole device rows (KillerUI TabTuck), as the tab row tucks the page under it.
            Point edge = card.TranslatePoint(new Point(0, 0), TitleTabHost);
            if (classic)
            {
                top = edge.Y - workspace.ClassicTitleBar;
                return TitleTabRow.TitleBar;
            }
            double stroke = card.TranslatePoint(new Point(0, card.BorderThickness.Top), TitleTabHost).Y - edge.Y;
            bool offRows = KillerFamily.Windowing.TabTuck.OffWholeRows(workspace.TabBand)
                || KillerFamily.Windowing.TabTuck.OffWholeRows(card);
            double tuck = stroke + KillerFamily.Windowing.TabTuck.Extra(offRows, stroke);
            var band = workspace.TabBand;
            // The band's laid-out height is the same in every row; measuring it here instead flips with the
            // constraint its last parent gave it, and the fit never settles.
            double height = !double.IsNaN(band.Height) ? band.Height
                : band.ActualHeight > 0 ? band.ActualHeight : band.DesiredSize.Height;
            top = edge.Y + tuck - height;
            return TitleTabRow.TitleBar;
        }

        /// <summary>
        /// The row where it is with the sidebar closed, leaned after the page when that has come in under it. When the names have too
        /// little room then, one more tab goes behind the arrow, down to TitleTabsShown. False when that isn't enough either.
        /// Every tab asks for the same, so the answer doesn't change with the open tab.
        /// </summary>
        private bool FitLeaningTabs(out double left, out double width)
        {
            var workspace = TitleTabWorkspace;
            var (from, to, pageFrom, pageTo) = _titleTabRoom;
            int tabs = workspace.TabCount;
            double pixels = TitleBarPixels, button = Files.FilesWorkspace.TabButtonRoom, least = NarrowestTab(pixels);
            (_titleTabCount, _titleTabLean) = (0, []);
            if (!FitTitleTabs(from, to, tabs, out left, out width, pixels)) return false;
            double Whole(double size) => pixels > 0 ? Math.Floor(size * pixels + 0.001) / pixels : size;
            int most = tabs * least + button <= to - from ? tabs : Math.Min(tabs, (int)((to - from - 2 * button) / least));
            for (int shown = most; shown >= Math.Min(TitleTabsShown, tabs); shown--)
            {
                double buttons = shown < tabs ? 2 * button : button, tab = Whole(Math.Min(TitleTabMax, (to - buttons - from) / shown));
                double begin = Whole(to - buttons - tab * shown);
                var row = KillerFamily.Windowing.TitleTabs.Lean(begin, begin + tab * shown, pageFrom, pageTo, workspace.OpenPlace(shown),
                    Enumerable.Repeat(Files.FilesTab.Contents, shown).ToArray(), out bool fits);
                if (!fits) continue;
                if (row.Length == 0)
                {
                    // The page reaches past this row, which stands upright.
                    if (shown < most) (_titleTabCount, left, width) = (shown, begin, tab * shown + buttons);
                    return true;
                }
                // Layout would round each tab by itself, and neighbors would overlap or part. The edges keep their own places.
                double dots = VisualTreeHelper.GetDpi(this).DpiScaleX * TitleBarScale;
                foreach (var place in row)
                {
                    double start = Math.Round(place.Left * dots) / dots;
                    (place.Left, place.Width) = (start, Math.Round((place.Left + place.Width) * dots) / dots - start);
                }
                (_titleTabCount, _titleTabLean) = (shown, row);
                left = row[0].Left;
                width = row.Sum(place => place.Width) + Files.FilesWorkspace.Overhang(row) + buttons;
                return true;
            }
            return false;
        }

        /// <summary>How much wider the window's buttons get once 98SE's tabs are up beside them, as in KillerShell. Without it
        /// the tabs go up, lose that room and come down again without end.</summary>
        private double ClassicButtonsGrowth()
        {
            if (ThemeManager.Current != Services.Theme.SE98 || _titleTabRow == TitleTabRow.TitleBar || CloseBtn.Parent is not Panel caption
                || TitleBarHost.TryFindResource("CaptionButtonWidth") is not double now) return 0;
            double pixels = VisualTreeHelper.GetDpi(this).DpiScaleY * TitleBarScale;
            double bar = TitleTabWorkspace.ClassicTitleBar;
            if (TitleBarScale != 1) bar = Math.Ceiling(bar * pixels - 0.01) / pixels;   // as TitleBarSize.Grow rounds it
            double wide = KillerFamily.Windowing.TitleTabs.ClassicButton(bar, pixels).Width;
            int count = 0;
            // The library's button is as wide as its name.
            foreach (var part in caption.Children)
                if (part is Button { IsVisible: true } button && button != LibrarySettingsButton) count++;
            return count * Math.Max(0, wide - now);
        }

        /// <summary>
        /// KillerNotes' fit arithmetic. From and to bound the stretch, tabs is the open tab count. Width is the band's
        /// whole width, the tabs plus the new tab button (and the overflow button when not all fit), right-aligned on
        /// <paramref name="to"/>. With pixels given, how many of them a unit has, a tab and the strip's left end are whole ones.
        /// </summary>
        internal static bool FitTitleTabs(double from, double to, int tabs, out double left, out double width, double pixels = 0)
        {
            double least = NarrowestTab(pixels);
            double Whole(double size) => pixels > 0 ? Math.Floor(size * pixels + 0.001) / pixels : size;
            left = width = 0;
            double room = to - from;
            double button = Files.FilesWorkspace.TabButtonRoom;
            if (!(room >= TitleTabsShown * least + 2 * button)) return false;
            int count = Math.Max(1, tabs);
            if (count * least + button <= room)
                width = Whole(Math.Min(TitleTabMax, (room - button) / count)) * count + button;
            else
            {
                double strip = room - 2 * button;
                int shown = Math.Max(1, (int)(strip / least));
                width = Whole(Math.Min(TitleTabMax, strip / shown)) * shown + 2 * button;
            }
            left = Whole(to - width);
            return true;
        }

        /// <summary>Moves the band between its row above the Files page and TitleTabHost, and makes room in the toolbar.</summary>
        private void PlaceTitleTabBand()
        {
            var workspace = TitleTabWorkspace;
            var band = workspace.TabBand;
            bool up = _titleTabRow != TitleTabRow.Own;
            if (up)
            {
                if (!ReferenceEquals(band.Parent, TitleTabHost))
                {
                    (band.Parent as Panel)?.Children.Remove(band);
                    TitleTabHost.Children.Add(band);
                }
                band.HorizontalAlignment = HorizontalAlignment.Left;
                band.VerticalAlignment = VerticalAlignment.Top;
                // The tabs are clickable inside the caption; the rest of the bar stays the window's to drag.
                System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(band, true);
                if (double.IsNaN(band.Width) || Math.Abs(band.Width - _titleTabWidth) > 0.01) band.Width = _titleTabWidth;
                var margin = new Thickness(_titleTabLeft, _titleTabTop, 0, 0);
                if (band.Margin != margin) band.Margin = margin;
                // A hair less in a grown bar, where the sizes aren't round numbers.
                workspace.SetTitleTabs(true, TitleBarScale == 1 ? TitleTabMin : NarrowestTab(TitleBarPixels) - 0.001, TitleTabMax, _titleTabCount, _titleTabLean);
            }
            else
            {
                workspace.ReturnTabBand();
                band.ClearValue(WidthProperty);
                band.HorizontalAlignment = HorizontalAlignment.Stretch;
                band.ClearValue(VerticalAlignmentProperty);
                band.SetResourceReference(MarginProperty, "TabBarMargin");
                System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(band, false);
                workspace.SetTitleTabs(false, 0, 0);
            }
        }

        /// <summary>
        /// The window card's tile, beside the toolbar's (SystemMenu.Extras.cs). E737 is KillerScan's glyph for
        /// the same tile.
        /// </summary>
        private KillerFamily.Controls.CardTile TabsInTitleTile() =>
            new(char.ConvertFromUtf32(0xE737), Loc("Str_Sys_TabsInTitle"), null, () => SetTabsInTitleBar(!_tabsInTitleSetting))
            { Checked = _tabsInTitleSetting, Id = "TabsInTitle" };
    }
}
