using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using KillerFamily.Controls;
using KillerShot.Services;

// ============================================================
// The title bar's search, between the wordmark and the file name. By default it rests as its magnifier and
// grows into the field when the magnifier is clicked or on Ctrl+F, toward the file name, as KillerPDF's tool
// search grows out of its caption button (140 ms, cubic ease out, none while animations are off). It shrinks
// back to the magnifier the same way when it is left empty: a click elsewhere, focus moving on, or the window losing
// focus. While it holds text it stays open, since the text is still filtering the album or the Files list.
//
// The magnifier's right-click card, or Alt+F3, keeps the field open for good instead, as KillerNotes' "Show
// search bar" does, and the same tile lets it rest again. The choice is the TitleSearchCollapsed setting.
// ============================================================
namespace KillerShot.Shell
{
    public partial class MainWindow
    {
        private const string TitleSearchSetting = "TitleSearchCollapsed";
        internal const double TitleSearchFieldWidth = 308, TitleSearchIconWidth = 28;
        private bool _titleSearchExpanded = true;
        private bool _titleSearchAutoHide;
        private int _titleSearchSlide;   // the newest one; an older one that ends late does nothing

        private void InitTitleSearch()
        {
            // Rests as the magnifier unless the user chose to keep the field open.
            _titleSearchAutoHide = Settings.Get(TitleSearchSetting) != "0";
            SetTitleSearchExpanded(!_titleSearchAutoHide, animate: false);
            Library.ExpandSearch = () => SetTitleSearchExpanded(true);
            Loaded += (_, _) => InkSearchIcon();
            ThemeManager.ThemeChanged += InkSearchIcon;
            Closed += (_, _) => ThemeManager.ThemeChanged -= InkSearchIcon;
            this.AddHandler(UIElement.PreviewMouseDownEvent, new MouseButtonEventHandler((_, e) =>
            {
                if (!IsTitleSearchTarget(e.OriginalSource as DependencyObject)) CollapseEmptyTitleSearch();
            }), handledEventsToo: true);
#if WINDOWS
            AddHandler(Keyboard.LostKeyboardFocusEvent,
                new KeyboardFocusChangedEventHandler((_, _) => QueueTitleSearchAutoHide()), handledEventsToo: true);
#else
            AddHandler(Avalonia.Input.InputElement.LostFocusEvent, (_, _) => QueueTitleSearchAutoHide(),
                Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
#endif
            SearchBox.TextChanged += (_, _) => QueueTitleSearchAutoHide();
            Deactivated += (_, _) => CollapseEmptyTitleSearch();
        }

        internal bool TitleSearchExpanded => _titleSearchExpanded;
        internal bool TitleSearchAutoHide => _titleSearchAutoHide;

        private void SetTitleSearchExpanded(bool expanded, bool persist = false, bool animate = true)
        {
            if (persist)
            {
                _titleSearchAutoHide = !expanded;
                Settings.Set(TitleSearchSetting, expanded ? "0" : "1");
            }
            if (expanded == _titleSearchExpanded && !persist && animate) return;
            bool moveFocus = !expanded && SearchBox.IsKeyboardFocusWithin;
            _titleSearchExpanded = expanded;
            int slide = ++_titleSearchSlide;
            double now = TitleSearch.ActualWidth, to = expanded ? TitleSearchFieldWidth : TitleSearchIconWidth;
            TitleSearch.BeginAnimation(WidthProperty, null);
            if (animate && Controls.Anim.Enabled && TitleSearch.IsLoaded)
            {
                // The field keeps its look until it has shrunk, and the switch beside it takes its words back only then.
                if (expanded) Dress();
                var change = new DoubleAnimation(now, to, Controls.Anim.Length(Controls.Anim.GrowMs))
                {
                    EasingFunction = Controls.Anim.SlideEase,
                };
                change.Completed += (_, _) =>
                {
                    if (slide != _titleSearchSlide) return;   // turned around on its way
                    TitleSearch.BeginAnimation(WidthProperty, null);
                    TitleSearch.Width = to;
                    if (!expanded) Dress();
                };
                TitleSearch.BeginAnimation(WidthProperty, change);
            }
            else
            {
                Dress();
                TitleSearch.Width = to;
            }

            void Dress()
            {
                SearchFieldContent.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
                TitleSearchBevel.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
                TitleSearchField.Tag = expanded ? null : "icon";
                InkSearchIcon();
                FitSideSwitch();
            }
            if (moveFocus)
            {
                // The keys go back to the album or the Files list, as Esc in an empty box does.
                Keyboard.ClearFocus();
                Focus();
            }
        }

        private void InkSearchIcon() => InkSearchIcon(TitleSearchIcon,
            ThemeManager.Current == Services.Theme.SE98 && !_titleSearchExpanded ? TryFindResource("ChromeTextBrush") : null);

        /// <summary>
        /// The magnifier's color, or null for the rail button's own. 98SE's is black and its hover dark blue, which suit the
        /// white field but not the blue bar the magnifier rests on. Set inside the button, so its card keeps its colors.
        /// </summary>
        internal static void InkSearchIcon(Button icon, object? ink)
        {
            icon.ApplyTemplate();
            if (VisualTreeHelper.GetChildrenCount(icon) == 0 || VisualTreeHelper.GetChild(icon, 0) is not FrameworkElement face) return;
            foreach (string key in new[] { "TextBrush", "PrimaryBrush" })
                if (ink != null) face.Resources[key] = ink;
                else face.Resources.Remove(key);
        }

        private void CollapseEmptyTitleSearch()
        {
            if (_titleSearchAutoHide && _titleSearchExpanded && string.IsNullOrEmpty(SearchBox.Text))
                SetTitleSearchExpanded(false);
        }

        private void QueueTitleSearchAutoHide()
        {
            if (!_titleSearchAutoHide || !_titleSearchExpanded || !string.IsNullOrEmpty(SearchBox.Text)) return;
            // Wait for focus to reach another search control or its card before deciding.
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!IsTitleSearchTarget(Keyboard.FocusedElement as DependencyObject)) CollapseEmptyTitleSearch();
            }), DispatcherPriority.Input);
        }

        private bool IsTitleSearchTarget(DependencyObject? target)
        {
            for (var current = target; current != null;
                current = current is Visual ? VisualTreeHelper.GetParent(current) ?? LogicalTreeHelper.GetParent(current)
                    : LogicalTreeHelper.GetParent(current))
            {
                if (current == TitleSearch) return true;
                if (current is ContextMenu menu) return IsTitleSearchTarget(menu.PlacementTarget);
            }
            return false;
        }

        private void TitleSearchIcon_Click(object sender, RoutedEventArgs e)
        {
            // An open, empty field folds back on a second click, as KillerPDF's magnifier closes its box.
            if (_titleSearchAutoHide && _titleSearchExpanded && string.IsNullOrEmpty(SearchBox.Text) && SearchBox.IsKeyboardFocusWithin)
            {
                SetTitleSearchExpanded(false);
                return;
            }
            Library.FocusSearch();
        }

        /// <summary>Alt+F3 and the magnifier's card: keep the field open, or let it rest as the magnifier.</summary>
        internal void ToggleSearchBar()
        {
            SetTitleSearchExpanded(_titleSearchAutoHide, persist: true);
            if (_titleSearchExpanded)
                Dispatcher.BeginInvoke(new Action(Library.FocusSearch), DispatcherPriority.Input);
        }

        /// <summary>The magnifier's card: one tile that shows or hides the search bar (Alt+F3), as KillerNotes'.</summary>
        internal ContextMenu FillSearchIconCard(ContextMenu card)
        {
            ShotCards.Prepare(card);
            card.Items.Add(ShotCards.Grid(card, new[]
            {
                new CardTile(_titleSearchAutoHide ? "" : "",
                    LocaleManager.Loc(_titleSearchAutoHide ? "Str_Search_ShowBar" : "Str_Search_HideBar"), "Alt+F3",
                    ToggleSearchBar)
                    { Id = "searchbar", Icon = _titleSearchAutoHide ? "chevron-down" : null, Drawing = _titleSearchAutoHide ? KillerFamily.Controls.IconDrawing.None : KillerFamily.Controls.IconDrawing.HideBar },
            }));
            card.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            card.PlacementTarget = TitleSearchIcon;
            return card;
        }

        private void TitleSearchIcon_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (TitleSearchIcon.ContextMenu is ContextMenu card) FillSearchIconCard(card);
        }
    }
}
