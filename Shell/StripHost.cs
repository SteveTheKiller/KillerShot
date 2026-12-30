using System.Globalization;
using System.Windows;
using KillerFamily.Layout;
using KillerShot.Controls;
using KillerShot.Services;

// Collections beside the workspace and a separate photo carousel above or below its main view.
namespace KillerShot.Shell
{
    public partial class MainWindow
    {
        private CollectionStrip? _strip;
        private CollectionStrip? _navigationStrip;
        private bool _syncingSources;

        private void CollectionPickerBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_navigationStrip == null) return;
            FrameworkElement anchor = CollectionPickerBtn.IsVisible ? CollectionPickerBtn : _toolbarHidden ? ToolbarOverflowButton : MoreBtn;
            var menu = _navigationStrip.SourceMenu(anchor);
            menu.IsOpen = true;
        }

        private void InitStrip()
        {
            // Collections run down the left or right; photos run across the top or bottom. A photo
            // carousel standing on end beside the collections would make three columns.
            NavigationDock.AllowedSides = [DockSide.Left, DockSide.Right];
            StripDock.AllowedSides = [DockSide.Top, DockSide.Bottom];
            NavigationDock.RailSize = RailSizes.Width;
            RailSizes.Changed += ResizeRail;
            Closed += (_, _) => RailSizes.Changed -= ResizeRail;
            InitRailAutohide();
            NavigationDock.Side = Settings.Get("CollectionSidebarSide") == "Right" ? DockSide.Right : DockSide.Left;
            NavigationDock.IsMinimized = Settings.GetBool("AlbumStripMinimized", false);
            NavigationDock.PaneWidth = double.TryParse(Settings.Get("AlbumStripWidth"), NumberStyles.Float, CultureInfo.InvariantCulture, out double w)
                && double.IsFinite(w) ? Math.Clamp(w, 110, 600) : 220;
            StripDock.Side = Settings.Get("EditorCarouselSide") == "Bottom" ? DockSide.Bottom : DockSide.Top;
            StripDock.IsMinimized = Settings.GetBool("EditorCarouselMinimized", false);
            StripDock.PaneHeight = double.TryParse(Settings.Get("EditorCarouselHeight"), NumberStyles.Float, CultureInfo.InvariantCulture, out double h)
                && double.IsFinite(h) ? Math.Clamp(h, 110, 320) : 170;
            _navigationStrip = new CollectionStrip(NavigationDock, (Style)Library.FindResource("LibSlider"));
            _navigationStrip.ClipToBounds = true;
            // Each collection in the sidebar has its own card, the same one its header carries in
            // Grid and Timeline, plus the sidebar's Collection previews, since the row is a preview. All
            // captures and Unfiled keep the sidebar's menu, which has the same flyout.
            _navigationStrip.RowMenu = (choice, menu) =>
            {
                if (FolderCaptures.IsSource(choice.Source))
                {
                    Library.FillFolderMenu(menu, choice.Source, choice.Name, SidebarPreviewTile(_navigationStrip));
                    return true;
                }
                if (choice.Source.Length > 1 && choice.Source[0] == 'c'
                    && long.TryParse(choice.Source.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out long id) && id > 0)
                {
                    Library.FillCollectionMenu(menu, id, choice.Name, CaptureLibrary.Session, choice.Detail, SidebarPreviewTile(_navigationStrip));
                    return true;
                }
                return false;
            };
            _navigationStrip.SetAlbumMode(true);
            NavigationDock.Pane = _navigationStrip;
            _strip = new CollectionStrip(StripDock, (Style)Library.FindResource("LibSlider"));
            ToolbarCollectionHost.Content = _strip.CollectionPicker;
            _navigationStrip.StatusMessage += message => StatusText.Text = message;
            _strip.StatusMessage += message => StatusText.Text = message;
            _navigationStrip.SourceChanged += () => SyncSources(_navigationStrip);
            _strip.SourceChanged += () => SyncSources(_strip);
            _strip.SourceChanged += SyncFooterCollection;
            Library.SourceShown += source => _navigationStrip.SetSource(source);
            Library.CountChanged += caption => { if (Library.IsVisible) CollectionCountText.Text = caption; };
            _strip.OpenRequested += OpenFromStrip;
            _strip.ItemMenuRequested += (item, anchor) => Library.ShowItemMenu(item, anchor, OpenFromStrip, "");
            StripDock.Pane = _strip;
            SyncFooterCollection();
            StripDock.LayoutChanged += () =>
            {
                Settings.Set("EditorCarouselSide", StripDock.Side.ToString());
                Settings.SetBool("EditorCarouselMinimized", StripDock.IsMinimized);
                Settings.Set("EditorCarouselHeight", StripDock.PaneHeight.ToString("0", CultureInfo.InvariantCulture));
                _strip.RefreshDockText();
                SyncEditorPaneMargin();
            };
            NavigationDock.LayoutChanged += () =>
            {
                Settings.Set("CollectionSidebarSide", NavigationDock.Side.ToString());
                Settings.SetBool("AlbumStripMinimized", NavigationDock.IsMinimized);
                Settings.SetBool(RailAutohideSetting, NavigationDock.AutohideRail);
                Settings.Set("AlbumStripWidth", NavigationDock.PaneWidth.ToString("0", CultureInfo.InvariantCulture));
                _navigationStrip.RefreshDockText();
                SyncEditorPaneMargin();
            };
            ThemeManager.ThemeChanged += SyncEditorPaneMargin;
            Closed += (_, _) => ThemeManager.ThemeChanged -= SyncEditorPaneMargin;
            SyncLibraryVisibility();
            if (_doc != null) _strip.Follow(App.Instance.CurrentItem, _doc.FilePath);
            SyncEditorPaneMargin();
            // Any layout pass can move the pane or the carousel (a docked side, a dragged split, the
            // carousel stepping aside), so the corner follows every pass. It is two transforms, and
            // an unchanged margin is left alone, so the pass it causes is the last one.
            WorkspaceGrid.LayoutUpdated += (_, _) => SyncFlyoutCorner();
        }

        private void SyncFooterCollection()
        {
            if (_navigationStrip == null) return;
            CollectionNameText.Text = _navigationStrip.SourceCaption;
            CollectionCountText.Text = Library.Visibility == Visibility.Visible && Library.FilesActive ? Library.CountCaption : _navigationStrip.CountCaption;
            if (Library.IsVisible) Library.SetSource(_navigationStrip.Source);
        }

        private void SyncSources(CollectionStrip origin)
        {
            if (_syncingSources || _strip == null || _navigationStrip == null) return;
            _syncingSources = true;
            try
            {
                var other = ReferenceEquals(origin, _strip) ? _navigationStrip : _strip;
                if (other.Source != origin.Source) other.SetSource(origin.Source);
                SyncFooterCollection();
            }
            finally { _syncingSources = false; }
        }

        private void SyncStripPlacement()
        {
            NavigationDock.ShowPane = true;
            SyncStripPane();
            if (_navigationStrip != null) SyncSources(_navigationStrip);
            SyncEditorPaneMargin();
        }

        /// <summary>Over the album's carousel views the photo strip would be a second carousel of
        /// the same pictures, so it steps aside there. Only visibility changes here.</summary>
        private void SyncStripPane()
        {
            // Visibility, not IsVisible: this also runs before the window is shown and while it is in the tray.
            bool showPane = !_scenesShown && !(Library.Visibility == Visibility.Visible && Library.CurrentView is "flow" or "shelves" or "files");
            bool railChanged = StripDock.RailSize != RailSizes.Width;
            bool paneChanged = StripDock.ShowPane != showPane;
            StripDock.RailSize = RailSizes.Width;
            StripDock.ShowPane = showPane;
            if (railChanged && !paneChanged) StripDock.RefreshLayout();
        }

        /// <summary>Another size of the icon rail. The list beside it keeps its width, and the carousel's own rail, which has
        /// the same kind of chevron, follows.</summary>
        private void ResizeRail()
        {
            NavigationDock.RailSize = RailSizes.Width;
            NavigationDock.RefreshLayout();
            SyncStripPane();
            SyncEditorPaneMargin();
        }

        private void SyncEditorPaneMargin()
        {
            var margin = (Thickness)FindResource("ContentPaneMargin");
            // Without the rail beside it, that side is a window edge like the other one.
            if (_railAutohide?.Away == true) margin = new Thickness(margin.Right, margin.Top, margin.Right, margin.Bottom);
            ContentPane.Margin = NavigationDock.Side switch
            {
                DockSide.Right => new Thickness(margin.Right, margin.Top, margin.Left, margin.Bottom),
                _ => margin,
            };
            // The rail's flyouts open in the pane's corner on the rail's side, so they follow it too.
            FlyoutPlacement.UsePane(FlyoutCorner, NavigationSide);
            SyncFlyoutCorner();
        }

        /// <summary>
        /// The rail's flyouts take their corner from FlyoutCorner: the content pane's sides and top,
        /// and its foot, or the carousel's foot while the carousel shows below the pane. The rail
        /// buttons then sit beside the carousel, and a flyout's foot lines up with the carousel's
        /// instead of hanging above it (2026-11-30).
        /// </summary>
        private void SyncFlyoutCorner()
        {
            if (WorkspaceGrid.ActualWidth <= 0 || !ContentPane.IsDescendantOf(WorkspaceGrid)) return;
            Rect pane = ContentPane.TransformToAncestor(WorkspaceGrid)
                .TransformBounds(new Rect(ContentPane.RenderSize));
            double foot = pane.Bottom;
            if (_strip != null && StripDock.Side == DockSide.Bottom && !StripDock.IsMinimized
                && _strip.IsVisible && _strip.ActualHeight > 0 && _strip.IsDescendantOf(WorkspaceGrid))
            {
                Rect carousel = _strip.TransformToAncestor(WorkspaceGrid).TransformBounds(new Rect(_strip.RenderSize));
                if (carousel.Top >= pane.Bottom - 1) foot = carousel.Bottom;
            }
            var margin = new Thickness(pane.Left, pane.Top,
                Math.Max(0, WorkspaceGrid.ActualWidth - pane.Right), Math.Max(0, WorkspaceGrid.ActualHeight - foot));
            if (FlyoutCorner.Margin != margin) FlyoutCorner.Margin = margin;
        }

        /// <summary>A picture chosen in the strip replaces the one in the editor. Marks that were
        /// added and not saved are asked about first, since the library keeps the original.</summary>
        private void OpenFromStrip(CaptureItem item)
        {
            if (Library.IsVisible && Library.FilesActive) return;
            try { App.Instance.OpenLibraryCapture(item); }
            catch (Exception ex) { StatusText.Text = ex.Message; }
            finally { _strip?.Follow(App.Instance.CurrentItem, _doc?.FilePath); }
        }

        internal CollectionStrip? TestStrip => Library.IsVisible ? _navigationStrip : _strip;
        internal DockHost TestStripDock => Library.IsVisible ? NavigationDock : StripDock;
        internal void TestShowLibraryView(string view) => ShowLibraryView(view);
        internal CollectionStrip? TestNavigationStrip => _navigationStrip;
        internal DockHost TestNavigationDock => NavigationDock;
        internal DockHost TestCarouselDock => StripDock;
    }
}
