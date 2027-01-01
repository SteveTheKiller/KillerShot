using System.Windows.Controls;
using System.Windows;
using System.Windows.Data;
using KillerShot.Controls;

namespace KillerShot.Files;

public partial class FilesView : UserControl, IDisposable
{
    public Browser Browser { get; } = new();
    public ResultsViewState ViewState { get; } = new();
    public event Action? ResultsChanged;
    /// <summary>The selected rows, to read or change. A list that takes only one selection has none on Linux; this one takes many.</summary>
    internal System.Collections.IList SelectedRows =>
        ResultsList.SelectedItems ?? throw new InvalidOperationException("The file list has no list of selected rows.");
    public int VisibleCount => CollectionViewSource.GetDefaultView(Navigation.Results).Cast<object>().Count();
    public void SetFilter(string text)
    {
        Navigation.FilterText = text;
        Sorting.ApplyFilter(Navigation);
        ResultsChanged?.Invoke();
    }
    public FilesView()
    {
        InitializeComponent();
#if WINDOWS
        ResultsList.ItemsSource = Browser.State.Results;
#else
        // WPF shows any collection through its sorted and filtered view. Avalonia shows what it is given, so it is given the view.
        ResultsList.ItemsSource = CollectionViewSource.GetDefaultView(Browser.State.Results);
#endif
        // A watched row that moves to a new sort place or date group keeps its selection.
        Browser.RepositionEntry = (entry, update) =>
        {
            bool selected = SelectedRows.Contains(entry);
            update();
            if (selected && !SelectedRows.Contains(entry)) SelectedRows.Add(entry);
        };
        ((System.Collections.Specialized.INotifyCollectionChanged)CollectionViewSource.GetDefaultView(Navigation.Results))
            .CollectionChanged += (_, _) => ResultsChanged?.Invoke();
        ResultsList.Tag = ViewState;
        ScrollFade.SetEdges(ResultsList, FadeEdges.All);
        // The headings end where the rows' strips do.
        RowStrip.KeepOver(DetailsHeadings, ResultsList, 0);
        ViewState.LocationHidden = true;
        ResultsList.SizeChanged += (_, _) => FitColumns();
        ViewState.PropertyChanged += (_, e) =>
        {
            FitColumns();
            if (e.PropertyName == nameof(ResultsViewState.NameHeadRoom)) (ColNameHead.Template?.FindName("bg", ColNameHead) as UIElement)?.InvalidateVisual();
        };
        RestoreOptions();
        InitToolbar();
        InitAddress();
        InitInteraction();
        InitFilesMenu();
        InitDetailsPane();
        InitStatusLine();
        Loaded += (_, _) =>
        {
            StopRefreshingArt();
            Services.ThemeManager.ThemeChanged += RefreshArt;
            Services.KillerIcons.Changed += RefreshArt;
            RefreshArt();
        };
        Unloaded += (_, _) => StopRefreshingArt();
        ResultsList.MouseDoubleClick += async (_, e) =>
        {
            if (e.OriginalSource is DependencyObject source)
            {
                var item = ItemsControl.ContainerFromElement(ResultsList, source) as ListBoxItem;
                if (item?.DataContext is FileEntry entry) { e.Handled = true; await Browser.ActivateEntry(entry); }
            }
        };
    }
    private void FitColumns() => ViewState.AvailableWidth = Math.Max(0, ResultsList.ActualWidth - 16
        - ViewState.RowIconColumn.Value - ViewState.RowPad.Left - ViewState.RowPad.Right
        - System.Windows.SystemParameters.VerticalScrollBarWidth);
    public Task<bool> NavigateTo(string folder) => Browser.NavigateTo(folder);
    public void SetView(int mode)
    {
        if (mode is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(mode));
        CurrentMode = mode;
        DetailsHeader.Visibility = mode == 2 ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        ViewListBtn.Tag = mode == 0 ? "on" : null;
        ViewIconsBtn.Tag = mode == 1 ? "on" : null;
        ViewDetailsBtn.Tag = mode == 2 ? "on" : null;
        Settings.Set("Files.Mode", mode.ToString(System.Globalization.CultureInfo.InvariantCulture));
        ResultsList.ItemTemplate = (DataTemplate)this.FindResource(mode switch { 1 => "TileTemplate", 2 => "DetailsRowTemplate", _ => "CompactListRowTemplate" });
        ResultsList.ItemsPanel = (ItemsPanelTemplate)this.FindResource(mode switch { 1 => "PanelWrap", 2 => "PanelStack", _ => "PanelWrapVertical" });
        ScrollViewer.SetHorizontalScrollBarVisibility(ResultsList, mode == 0 ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(ResultsList, mode == 0 ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto);
    }
    private void StopRefreshingArt()
    {
        Services.ThemeManager.ThemeChanged -= RefreshArt;
        Services.KillerIcons.Changed -= RefreshArt;
    }
    private void RefreshArt()
    {
        RefreshArt(ResultsList);
        RecentsIcon.Source = IconCache.RecentsArt;
        RefreshDetailsIcon();
    }
    private static void RefreshArt(DependencyObject root)
    {
        if (root is PixelImage image && TileArt.GetPath(image) != null) TileArt.Refresh(image);
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
            RefreshArt(System.Windows.Media.VisualTreeHelper.GetChild(root, i));
    }
    public void Dispose()
    {
        CancelFileOperation();
        EndPointer();
        ReleaseDropImage();
        CancelRename();
        StopRefreshingArt();
        Browser.Dispose();
    }
}
