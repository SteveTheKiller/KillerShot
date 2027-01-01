using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace KillerShot.Files;

/// <summary>A page of the library. A folder tab owns a Files page and sits on the strip. The one
/// collection page shows the picked album collection through the library's own view; it is
/// never a tab, so the strip holds Files folders only, as in KillerShell.</summary>
public sealed class FilesTab : INotifyPropertyChanged
{
    internal FilesTab(bool collection, string source)
    {
        IsCollection = collection;
        _source = source;
        if (!collection) View = new FilesView();
    }
    /// <summary>The Files page of a folder tab; null on a collection tab.</summary>
    public FilesView? View { get; }
    public bool IsCollection { get; }
    public bool IsFolder => !IsCollection;
    private string _source;
    /// <summary>The library source a collection tab shows: all, c0, c&lt;id&gt; or a linked folder.</summary>
    public string Source { get => _source; internal set { _source = value; Notify(); } }
    /// <summary>The capture search typed on this collection tab. Kept in memory only: it can
    /// name what is inside the encrypted album, so it never reaches the plain settings file.</summary>
    internal string Search { get; set; } = "";
    internal double ScrollOffset { get; set; }
    internal long Activated { get; set; }
    /// <summary>Its close, which ends when the tab is gone (FilesWorkspace.CloseTab).</summary>
    internal Task? Closing { get; set; }
    internal Func<string, string>? CollectionTitle { get; set; }
    private string Folder => View == null ? "" : View.Navigation.CurrentFolder.Length > 0 ? View.Navigation.CurrentFolder : Pending?.Folder ?? "";
    public ImageSource? Icon => IsCollection ? null : Browser.IsThisPc(Folder) ? IconCache.ForComputer(32) : IconCache.For(Folder, 32, isDirectory: true);
    public string Glyph => IsCollection ? "" : "";
    public string Title => IsCollection ? CollectionTitle?.Invoke(Source) ?? Services.LocaleManager.Loc("Str_Strip_All")
        : Browser.IsThisPc(Folder) ? Services.LocaleManager.Loc("Str_Nav_ThisPc")
        : Path.GetFileName(Path.TrimEndingDirectorySeparator(Folder)) is { Length: > 0 } name ? name
        : Folder.Length > 0 ? Folder : Services.LocaleManager.Loc("Str_Lib_ViewFiles");
    public string CloseLabel => $"{Services.LocaleManager.Loc("Str_TT_CloseTab")}: {Title}";
    public bool IsActive { get; internal set; }
    public bool IsFirst { get; internal set; }
    public bool IsLast { get; internal set; }
    /// <summary>The visible tab just left of the active one. The active tab is the divider on its
    /// own sides, so this one drops its right divider (KillerPDF's BeforeActive).</summary>
    public bool BeforeActive { get; internal set; }
    /// <summary>The Files page border the active tab's foot curves land on (TabSurfaceBorder.FootEdge).</summary>
    public KillerShot.Controls.PickerBorder? FootEdge => View?.PaneFrame;
    public bool IsStripVisible { get; internal set; } = true;
    public bool UseRetroTabChrome => Services.ThemeManager.Current == Services.Theme.SE98;
    /// <summary>The tab's place while the row leans after its page (Shell/TitleBarTabs.cs), and null while it is upright.</summary>
    internal KillerFamily.Windowing.LeaningTab? Lean { get; set; }
    // From an upright tab's sides to its icon and to where its X ends.
    private const double UprightStart = 6, UprightEnd = 12;
    /// <summary>What the narrowest upright tab has for its icon, name and X. A longer name fades out, upright or not.</summary>
    internal const double Contents = Shell.MainWindow.TitleTabMin - UprightStart - UprightEnd;
    /// <summary>How much further in the icon, name and X stand, to be clear of leaning edges.</summary>
    public Thickness LeanRoom => Lean is not { } lean ? default
        : new((lean.NameFrom - lean.Left - UprightStart) * lean.Amount, 0, (lean.Left + lean.Width - lean.NameTo - UprightEnd) * lean.Amount, 0);
    internal FilesTabState? Pending;
    internal Task<bool>? Loading;
    public event PropertyChangedEventHandler? PropertyChanged;
    internal void Notify() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
}

public sealed class FilesTabState
{
    /// <summary>"collection" for a collection tab. Sessions saved before tabs had kinds hold
    /// folder tabs only and read back as folders.</summary>
    public string Kind { get; set; } = "folder";
    /// <summary>A collection tab's source id. Only the id: collection names live inside the
    /// encrypted album and are looked up when it is open.</summary>
    public string Source { get; set; } = "";
    public string Folder { get; set; } = "";
    public string[] History { get; set; } = [];
    public int HistoryIndex { get; set; } = -1;
    public string Filter { get; set; } = "";
    public string[] Selection { get; set; } = [];
    public double Horizontal { get; set; }
    public double Vertical { get; set; }
    public int Mode { get; set; }
    public int Sort { get; set; } = 4;
    public bool Ascending { get; set; }
    public bool Hidden { get; set; }
    public bool FoldersFirst { get; set; } = true;
    public int Density { get; set; } = 1;
    public int TileSize { get; set; } = 96;
    public int RowIconSize { get; set; } = 16;
    public double[] Columns { get; set; } = [];
    public bool SizeVisible { get; set; } = true;
    public bool ModifiedVisible { get; set; } = true;
    public bool TypeVisible { get; set; } = true;
    public bool CreatedVisible { get; set; }
}

public partial class FilesWorkspace : UserControl, IDisposable
{
    internal sealed class Session
    {
        public int Active { get; set; }
        public FilesTabState[] Tabs { get; set; } = [];
    }
    private readonly ObservableCollection<FilesTab> _tabs = [];
    /// <summary>The Files folder tabs on the strip.</summary>
    public ReadOnlyObservableCollection<FilesTab> Tabs { get; }
    private readonly FilesTab _library = new(true, "all");
    /// <summary>The collection page: never on the strip, pointed at whichever collection is picked.</summary>
    public FilesTab LibraryTab => _library;
    public FilesTab ActiveTab { get; private set; } = null!;
    /// <summary>The active tab's Files page, or null while the collection page is shown.</summary>
    public FilesView? ActiveView => ActiveTab.View;
    public bool ActiveIsFolder => ActiveTab.IsFolder;
    /// <summary>The band's shadow, which the active tab's foot curves take on (TabSurfaceBorder.FootShade).</summary>
    public Border TabFootShade => TabBandShadow;
    public event Action? ResultsChanged;
    /// <summary>Raised after another tab became active, with the tab that was active before.</summary>
    public event Action<FilesTab?>? ActiveChanged;
    private readonly DispatcherTimer _saveTimer;
    private bool _disposed;
    private Func<string, bool>? _canOpen;
    private Func<string, Task<bool>>? _open;
    private Point _dragStart;
    private int _tabWindow;
    private long _activation;

#if WINDOWS
    public static readonly DependencyProperty CollectionContentProperty = DependencyProperty.Register(
        nameof(CollectionContent), typeof(object), typeof(FilesWorkspace));
#else
    public static readonly Avalonia.StyledProperty<object?> CollectionContentProperty = Avalonia.AvaloniaProperty.Register<FilesWorkspace, object?>(nameof(CollectionContent));
#endif
    /// <summary>The library's own view, shown as the page of every collection tab.</summary>
    public object? CollectionContent
    {
        get => GetValue(CollectionContentProperty);
        set => SetValue(CollectionContentProperty, value);
    }

    public FilesWorkspace()
    {
        InitializeComponent();
        Tabs = new(_tabs);
        TabStrip.ItemsSource = _tabs;
        KillerShot.Controls.TabGlide.Follow(TabStrip);
        // The tabs find their foot shade on the strip, not on this control, so it still reaches them when the
        // band sits in the title bar outside this control's tree.
        TabStrip.Tag = TabBandShadow;
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveSession(); };
        Restore(collectionFirst: false);
        Loaded += (_, _) =>
        {
            StopUpdatingTabs();
            Services.ThemeManager.ThemeChanged += UpdateTabsForTheme;
            Services.KillerIcons.Changed += UpdateTabLayout;
            UpdateTabsForTheme();
        };
        Unloaded += (_, _) => StopUpdatingTabs();
    }

    private void StopUpdatingTabs()
    {
        Services.ThemeManager.ThemeChanged -= UpdateTabsForTheme;
        Services.KillerIcons.Changed -= UpdateTabLayout;
    }

    private void UpdateTabsForTheme()
    {
        DressClassicTabs();
        UpdateTabLayout();
    }

    /// <summary>Reads the saved tabs again. The library calls this once with what it showed last:
    /// a library that was showing captures opens on the collection page. Sessions from the build
    /// that kept collections as tabs may hold several; the first names the collection page.</summary>
    internal void Restore(bool collectionFirst)
    {
        foreach (var tab in _tabs) tab.View?.Dispose();
        _tabs.Clear();
        Pages.Children.Clear();
        _library.Source = "all";
        _library.Search = "";
        _library.ScrollOffset = 0;
        Session? session = null;
        try { session = JsonSerializer.Deserialize<Session>(Settings.Get("Files.Tabs") ?? "null"); }
        catch (JsonException) { }
        var states = session?.Tabs ?? [];
        FilesTab? active = null;
        bool libraryRestored = false;
        for (int i = 0; i < states.Length; i++)
        {
            var state = states[i];
            if (state == null) continue;
            FilesTab tab;
            if (state.Kind == "collection")
            {
                if (!libraryRestored && !string.IsNullOrWhiteSpace(state.Source)) _library.Source = state.Source;
                libraryRestored = true;
                tab = _library;
            }
            else tab = AddTab(state);
            if (i == session!.Active) active = tab;
        }
        if (collectionFirst) active = _library;
        SelectCore(active ?? _tabs.FirstOrDefault() ?? _library);
    }

    public void ConfigureEditor(Func<string, bool> canOpen, Func<string, Task<bool>> open)
    {
        _canOpen = canOpen;
        _open = open;
        foreach (var tab in _tabs) if (tab.View != null) Configure(tab.View);
    }
    /// <summary>Names a collection tab from its source while the album is open.</summary>
    internal void ConfigureCollections(Func<string, string> title)
    {
        _library.CollectionTitle = title;
        RefreshTitles();
    }
    internal void RefreshTitles()
    {
        foreach (var tab in _tabs) tab.Notify();
        _library.Notify();
    }
    private void Configure(FilesView view)
    {
        view.CanOpenInHost = _canOpen;
        view.Browser.OpenInEditor = _open;
    }
    private FilesTab AddTab(FilesTabState? state)
    {
        if (state != null)
        {
            state.History ??= [];
            state.Selection ??= [];
            state.Columns ??= [];
        }
        var tab = new FilesTab(false, "") { Pending = state };
        var view = tab.View!;
        Configure(view);
        view.Visibility = Visibility.Collapsed;
        if (state != null) ApplyOptions(view, state);
        view.ResultsChanged += () => { if (tab == ActiveTab) ResultsChanged?.Invoke(); QueueSave(); };
        view.Navigation.PropertyChanged += (_, _) => { tab.Notify(); QueueSave(); };
        view.ViewState.PropertyChanged += (_, _) => QueueSave();
        view.ResultsList.SelectionChanged += (_, _) => QueueSave();
        view.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) => QueueSave()));
        _tabs.Add(tab);
        Pages.Children.Add(view);
        return tab;
    }
    private static void ApplyOptions(FilesView view, FilesTabState state)
    {
        view.SetView(Math.Clamp(state.Mode, 0, 2));
        view.SetDensity(state.Density);
        view.ViewState.TileSize = state.TileSize;
        view.ViewState.RowIconSize = state.RowIconSize;
        view.ViewState.SizeVisible = state.SizeVisible;
        view.ViewState.ModifiedVisible = state.ModifiedVisible;
        view.ViewState.TypeVisible = state.TypeVisible;
        view.ViewState.CreatedVisible = state.CreatedVisible;
        for (int i = 0; i < Math.Min(6, state.Columns.Length); i++)
            if (double.IsFinite(state.Columns[i]) && state.Columns[i] > 0) view.ViewState.SetColumnWidth(i + 1, state.Columns[i]);
        view.Navigation.ShowHidden = state.Hidden;
        view.SetFoldersFirst(state.FoldersFirst);
        view.SetSort(Math.Clamp(state.Sort, 1, 6), state.Ascending);
        view.SetFilter(state.Filter ?? "");
    }
    /// <summary>Lists the active folder tab's folder the first time it is shown. A collection
    /// tab has nothing to list here; the library reads it.</summary>
    public Task<bool> EnsureInitialized(string fallback)
    {
        var tab = ActiveTab;
        if (tab.View == null) return Task.FromResult(true);
        if (tab.Loading is { IsCompleted: false }) return tab.Loading;
        if (tab.View.Navigation.CurrentFolder.Length > 0) return Task.FromResult(true);
        return tab.Loading = InitializeTab(tab, fallback);
    }
    private async Task<bool> InitializeTab(FilesTab tab, string fallback)
    {
        var view = tab.View!;
        var state = tab.Pending;
        bool success = await view.NavigateTo(string.IsNullOrWhiteSpace(state?.Folder) ? fallback : state.Folder);
        if (_disposed || !_tabs.Contains(tab)) return false;
        if (!success && state != null) success = await view.NavigateTo(fallback);
        if (_disposed || !_tabs.Contains(tab)) return false;
        if (success && state != null && string.Equals(state.Folder, view.Navigation.CurrentFolder, FileOps.PathComparison))
        {
            var navigation = view.Navigation;
            if (state.History.Length > 0 && state.HistoryIndex >= 0 && state.HistoryIndex < state.History.Length
                && string.Equals(state.History[state.HistoryIndex], state.Folder, FileOps.PathComparison))
            {
                navigation.History.Clear();
                navigation.History.AddRange(state.History);
                navigation.HistoryIndex = state.HistoryIndex;
                navigation.Notify(nameof(BrowseState.CanGoBack));
                navigation.Notify(nameof(BrowseState.CanGoForward));
            }
            // A set, not a list scan per row, and one save afterwards instead of one per row.
            var selected = new HashSet<string>(state.Selection, FileOps.PathComparer);
            _holdSave = true;
            try
            {
                foreach (var entry in navigation.Results.Where(entry => selected.Contains(entry.FilePath)))
                    view.SelectedRows.Add(entry);
            }
            finally { _holdSave = false; }
            await Dispatcher.InvokeAsync(() =>
            {
                view.UpdateLayout();
                if (FindScroll(view.ResultsList) is { } scroll)
                {
                    if (double.IsFinite(state.Horizontal)) scroll.ScrollToHorizontalOffset(state.Horizontal);
                    if (double.IsFinite(state.Vertical)) scroll.ScrollToVerticalOffset(state.Vertical);
                }
            }, DispatcherPriority.Loaded);
        }
        tab.Pending = null;
        tab.Notify();
        QueueSave();
        return success;
    }
    /// <summary>Opens a folder tab at the end of the strip and selects it.</summary>
    public async Task<FilesTab> NewTab(string? folder = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        string start = folder ?? ActiveView?.Navigation.CurrentFolder ?? "";
        var tab = AddTab(null);
        // The tab starts loading its own folder before it is selected: selecting it tells the
        // library, which would otherwise list the empty tab at the output folder first.
        var loading = tab.Loading = InitializeTab(tab, string.IsNullOrEmpty(start) ? Services.CaptureSettings.OutputFolder : start);
        SelectCore(tab);
        await loading;
        SaveSession();
        return tab;
    }
    /// <summary>Points the collection page at this collection without switching to it, so a
    /// folder tab stays in front until the footer changes the view.</summary>
    public void SetCollection(string source)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_library.Source == source) return;
        _library.Source = source;
        _library.Search = "";
        _library.ScrollOffset = 0;
        _library.Notify();
        QueueSave();
    }
    /// <summary>The most recently active folder tab, so F9 goes back to the tab it left
    /// instead of opening another.</summary>
    public FilesTab? LastFolderTab() => _tabs.OrderByDescending(tab => tab.Activated).FirstOrDefault();
    /// <summary>Points the collection page, while it is showing, at another collection.</summary>
    internal void RetargetActive(string source)
    {
        if (!ActiveTab.IsCollection || ActiveTab.Source == source) return;
        ActiveTab.Source = source;
        ActiveTab.Search = "";
        ActiveTab.ScrollOffset = 0;
        QueueSave();
    }
    /// <summary>Points the collection page back at every capture when its collection is gone:
    /// another album opened, or the collection was deleted.</summary>
    internal void ResetMissingSources(Func<string, bool> exists)
    {
        if (exists(_library.Source)) return;
        _library.Source = "all";
        _library.Search = "";
        _library.ScrollOffset = 0;
        QueueSave();
    }
    public async Task SelectTab(FilesTab tab)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (tab != _library && !_tabs.Contains(tab)) return;
        SelectCore(tab);
        await EnsureInitialized(Services.CaptureSettings.OutputFolder);
        QueueSave();
    }
    private void SelectCore(FilesTab tab)
    {
        var previous = ActiveTab == _library || _tabs.Contains(ActiveTab) ? ActiveTab : null;
        foreach (var item in _tabs.Append(_library))
        {
            item.IsActive = item == tab;
            if (item.View != null) item.View.Visibility = item.IsActive ? Visibility.Visible : Visibility.Collapsed;
            item.Notify();
        }
        CollectionHost.Visibility = tab.IsCollection ? Visibility.Visible : Visibility.Collapsed;
        tab.Activated = ++_activation;
        ActiveTab = tab;
        UpdateTabLayout();
        if (previous != tab) ActiveChanged?.Invoke(previous);
        ResultsChanged?.Invoke();
    }
    /// <summary>Fades the tab out and closes it. The task ends when it is gone, also for a second close meanwhile.</summary>
    public Task CloseTab(FilesTab tab)
    {
        if (!_tabs.Contains(tab) || _disposed) return Task.CompletedTask;
        if (tab.Closing is { } closing) return closing;
        var gone = new TaskCompletionSource<Task>();
        tab.Closing = gone.Task.Unwrap();
        KillerShot.Controls.TabGlide.Close(TabStrip, tab, () => gone.SetResult(RemoveTab(tab)));
        return tab.Closing;
    }
    private async Task RemoveTab(FilesTab tab)
    {
        if (!_tabs.Contains(tab) || _disposed) return;
        int index = _tabs.IndexOf(tab);
        bool active = tab == ActiveTab;
        _tabs.Remove(tab);
        if (tab.View != null)
        {
            Pages.Children.Remove(tab.View);
            tab.View.Dispose();
        }
        // Closing the last folder tab goes back to the collection page.
        if (active) await SelectTab(_tabs.Count == 0 ? _library : _tabs[Math.Min(index, _tabs.Count - 1)]);
        else UpdateTabLayout();
        SaveSession();
    }
    public void MoveTab(FilesTab tab, int index)
    {
        if (!_tabs.Contains(tab) || index < 0 || index >= _tabs.Count) return;
        _tabs.Move(_tabs.IndexOf(tab), index);
        UpdateTabLayout();
        SaveSession();
    }
    private bool _holdSave;
    private void QueueSave()
    {
        if (_disposed || _holdSave) return;
        _saveTimer.Stop();
        _saveTimer.Start();
    }
    private void TabBar_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateTabLayout();

    // The tab widths: KillerPDF's 160 to 165px in the band's own row, narrower in the title bar (SetTitleTabs).
    private double _tabMin = 160, _tabMax = 165;

    /// <summary>The new tab and overflow buttons' room each, 22px wide with 2px either side.</summary>
    internal const double TabButtonRoom = 26;

    /// <summary>True while the window shows the band in its title bar (Shell/TitleBarTabs.cs).</summary>
    internal bool TabsInTitle { get; private set; }

    /// <summary>True when the strip shows: a second tab is open and a Files page is in front.</summary>
    internal bool TabsShown => ActiveTab.IsFolder && _tabs.Count > 1;

    /// <summary>The band, for the window to move into its title bar and back.</summary>
    internal Border TabBand => TabBar;

    /// <summary>The open tabs, Files folders only.</summary>
    internal int TabCount => _tabs.Count;

    /// <summary>Puts the band back in its own row above the pages (TabBandHome), when the window gives it back.</summary>
    internal void ReturnTabBand()
    {
        if (ReferenceEquals(TabBar.Parent, TabBandHome)) return;
        (TabBar.Parent as Panel)?.Children.Remove(TabBar);
        TabBandHome.Children.Insert(0, TabBar);
        Grid.SetRow(TabBar, 0);
        Panel.SetZIndex(TabBar, 20);
        Grid.SetColumnSpan(TabBar, 1);
    }

    /// <summary>Raised after every tab layout, so the window can fit the band in its title bar again.</summary>
    internal event Action? TabLayoutChanged;

    // How many tabs the window wants to show, 0 for as many as fit, and their places when they lean.
    private int _titleShown;
    private KillerFamily.Windowing.LeaningTab[] _leanRow = [];

    /// <summary>The window's title bar takes the band (on) or gives it back (off), with the tab widths to use. Shown and row are
    /// for a row that leans after its page.</summary>
    internal void SetTitleTabs(bool on, double min, double max, int shown = 0, KillerFamily.Windowing.LeaningTab[]? row = null)
    {
        TabsInTitle = on;
        _tabMin = on ? min : 160;
        _tabMax = on ? max : 165;
        _titleShown = shown;
        _leanRow = row ?? [];
        // A leaning tab has the width of its place.
        TabBar.Resources["FilesTabMinWidth"] = _leanRow.Length > 0 ? 0.0 : _tabMin;
        DressClassicTabs();
        UpdateTabLayout(notify: false);
    }

    /// <summary>Which of the tabs in the row is the open one, when it shows this many.</summary>
    internal int OpenPlace(int count) => Math.Max(0, _tabs.IndexOf(ActiveTab) - FirstShown(count));

    // The first tab in the row when it shows this many: the one it was, unless the open tab would be hidden.
    private int FirstShown(int count)
    {
        int first = Math.Clamp(_tabWindow, 0, Math.Max(0, _tabs.Count - count)), active = _tabs.IndexOf(ActiveTab);
        if (active >= 0 && active < first) return active;
        return active >= first + count ? active - count + 1 : first;
    }

    /// <summary>How far the last tab's top reaches past its place, where the + has to make way for it.</summary>
    internal static double Overhang(KillerFamily.Windowing.LeaningTab[] row) =>
        row.Length == 0 ? 0 : Math.Max(0, row[^1].End.Max(corner => corner.X) - row[^1].Left - row[^1].Width);

    /// <summary>How tall 98SE's open tab is: the band's height less what the theme leaves above it.</summary>
    private double ClassicTabHeight => this.TryFindResource("TabBandHeight") is double band && this.TryFindResource("TabActiveMargin") is Thickness open
        ? band - open.Top : 25;

    /// <summary>How much larger the band is drawn in the title bar than it is laid out. 98SE's bar grows with the app.</summary>
    internal double TitleBarScale { get; set; } = 1;

    /// <summary>How tall 98SE's title bar is around its tabs, before it grows.</summary>
    internal double ClassicTitleBar => WholePixels(KillerFamily.Windowing.TitleTabs.ClassicBar(ClassicTabHeight), TitleBarScale);

    /// <summary>What 98SE's strip keeps free at an end for the open tab, which is wider than its place there.</summary>
    internal double ClassicTabEnd(bool inTitle) =>
        2 * WholePixels(KillerFamily.Windowing.TitleTabs.ClassicOverhang / 2, inTitle ? TitleBarScale : 1, up: true);

    // The page's edge lines are whole pixels of the display, so what meets them is too. Off 100% a size of 2 is not.
    private double WholePixels(double size, double grown, bool up = false)
    {
        double scale = VisualTreeHelper.GetDpi(TabBar).DpiScaleY * grown;
        return (up ? Math.Ceiling(size * scale - 0.01) : Math.Round(size * scale)) / scale;
    }

    // What a tab has of its own here. The theme's values are for 100% and the band's own row.
    private static readonly string[] TabSizeKeys = ["TabBandHeight", "TabMargin", "TabInactiveFirstMargin", "TabInactiveLastMargin", "TabActiveMargin",
        "TabActiveFirstMargin", "TabActiveLastMargin", "TabActiveOnlyMargin", "TabPadding", "TabActivePadding", "TabFocusPadding"];

    /// <summary>
    /// In the title bar a tab starts 3px lower than in its own row, with as much less around its name. The bar is that much
    /// less tall than the row, and the tab's top would be above the window's edge.
    /// Sizes 98SE's gray tabs, whose edges TabSurfaceBorder draws. In the title bar they stand as KillerUI's TitleTabs says,
    /// the open one over the page's two edge lines. A closed one is 4px less tall, which comes out of its padding, or its
    /// text would lose the feet of its letters.
    /// </summary>
    private void DressClassicTabs()
    {
        foreach (string key in TabSizeKeys) TabBar.Resources.Remove(key);
        bool classic = Services.ThemeManager.Current == Services.Theme.SE98;
        // The strip's own width already holds a tab to its widest (UpdateTabLayout). 98SE's open tab is wider than its place.
        TabBar.Resources["FilesTabMaxWidth"] = classic || _leanRow.Length > 0 ? double.PositiveInfinity : _tabMax;
        // In 98SE's title bar the + and the arrow for the tabs that don't fit are raised buttons like their neighbors there.
        // Everywhere else they are flat, as the page's own.
        bool raised = TabsInTitle && classic;
        foreach (var (button, flat) in new[] { (NewTabButton, "PaneViewButton"), (TabOverflowButton, "GrungeCalendarNavButton") })
        {
            button.Style = (Style)this.FindResource(raised ? "ChromeButton" : flat);
            // The bar's own size for its buttons (TitleBarSize.Grow), which the band finds where it stands then.
            if (raised) { button.SetResourceReference(WidthProperty, "CaptionButtonWidth"); button.SetResourceReference(HeightProperty, "CaptionButtonHeight"); }
            else (button.Width, button.Height) = (22, 20);
            button.Margin = new Thickness(2, 4, 2, 3);
        }
        TabOverflowButton.SetResourceReference(ForegroundProperty, raised ? "CaptionGlyphBrush" : "MutedTextBrush");
        if (!classic)
        {
            if (!TabsInTitle) return;
            // As much taller as the bar is for the app's name (TitleBarSize), with 3 of it under the tab's name, which puts both on one line.
            double over = 0, under = 0;
            if (!SystemParameters.HighContrast)
            {
                under = 3;
                over = KillerFamily.Windowing.TitleBarSize.Above + KillerFamily.Windowing.TitleBarSize.Below - under;
            }
            foreach (string key in TabSizeKeys)
                Change(key, m => key.EndsWith("Margin", StringComparison.Ordinal) ? new Thickness(m.Left, m.Top + 3, m.Right, m.Bottom)
                    : new Thickness(m.Left, m.Top - 3 + over, m.Right, m.Bottom - 2 + under));
            return;
        }

        double grown = TabsInTitle ? TitleBarScale : 1, line = Whole(1);
        foreach (string padding in new[] { "TabPadding", "TabActivePadding" }) Change(padding, m => new Thickness(m.Left, m.Top, Whole(m.Right), m.Bottom));
        if (!TabsInTitle) return;

        double tab = ClassicTabHeight;
        var open = KillerFamily.Windowing.TitleTabs.ClassicTab(tab, open: true);
        var closed = KillerFamily.Windowing.TitleTabs.ClassicTab(tab, open: false);
        double less = (closed.Top - open.Top + open.Bottom - closed.Bottom) / 2, foot = Whole(open.Bottom - closed.Bottom, up: true);
        Change("TabActiveMargin", m => new Thickness(m.Left * line, Whole(open.Top), m.Right * line, 0));
        Change("TabMargin", m => new Thickness(m.Left, Whole(closed.Top), m.Right, foot));
        Change("TabPadding", m => new Thickness(m.Left, m.Top - less, m.Right, m.Bottom - less));
        TabBar.Resources["TabBandHeight"] = ClassicTitleBar + foot;
        // The band's foot is over the page, not in the bar. A button and the room around it take TabButtonRoom.
        double wide = KillerFamily.Windowing.TitleTabs.ClassicButton(ClassicTitleBar, VisualTreeHelper.GetDpi(TabBar).DpiScaleY * grown).Width;
        NewTabButton.Margin = TabOverflowButton.Margin = new Thickness(Math.Max(0, TabButtonRoom - wide - 2), 0, 2, foot);

        double Whole(double size, bool up = false) => WholePixels(size, grown, up);
        void Change(string key, Func<Thickness, Thickness> to)
        {
            if (TabBar.TryFindResource(key) is Thickness now) TabBar.Resources[key] = to(now);
        }
    }

    private void UpdateTabLayout() => UpdateTabLayout(notify: true);

    private void UpdateTabLayout(bool notify)
    {
        // As in KillerShell, the strip shows once a second tab opens, and only over a Files page.
        bool show = TabsShown;
        TabBar.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        bool retroTabs = Services.ThemeManager.Current == Services.Theme.SE98;
        // In its own row 98SE's first tab stands on the page's edge, so only the last one needs room beside it.
        double end = retroTabs ? ClassicTabEnd(TabsInTitle) : 0;
        bool leans = _leanRow.Length > 0;
        var ends = new Thickness(TabsInTitle ? end : 0, 0, leans ? Overhang(_leanRow) : end, 0);
        if (TabStripHost.Margin != ends) TabStripHost.Margin = ends;
        double available = Math.Max(0, (TabBar.ActualWidth > 0 ? TabBar.ActualWidth : this.ActualWidth) - TabButtonRoom - ends.Left - ends.Right);
        bool overflow = _titleShown > 0 ? _titleShown < _tabs.Count : available / _tabMin < _tabs.Count;
        int count = _titleShown > 0 ? _titleShown : overflow ? Math.Max(1, (int)((available - TabButtonRoom) / _tabMin)) : _tabs.Count;
        count = Math.Min(count, _tabs.Count);
        TabOverflowButton.Visibility = overflow ? Visibility.Visible : Visibility.Collapsed;
        double stripAvailable = Math.Max(0, available - (overflow ? TabButtonRoom : 0));
        // KillerPDF's 165px tab (#528), matching the tab face's MaxWidth in FilesWorkspace.xaml.
        TabStripHost.Width = leans ? _leanRow.Sum(place => place.Width) : Math.Max(0, Math.Min(stripAvailable, count * _tabMax));
        _tabWindow = FirstShown(count);
        int active = _tabs.IndexOf(ActiveTab);
        // In the title bar the strip stands clear of the page's rounded corners, so no tab squares one.
        bool fills = !TabsInTitle && !overflow && TabStripHost.Width >= available - 0.5;
        var radius = (CornerRadius)this.FindResource("PanelCornerRadius");
        for (int i = 0; i < _tabs.Count; i++)
        {
            var tab = _tabs[i];
            tab.IsStripVisible = i >= _tabWindow && i < _tabWindow + count;
            tab.IsFirst = !TabsInTitle && i == _tabWindow;
            tab.IsLast = fills && i == _tabWindow + count - 1;
            tab.BeforeActive = !retroTabs && i + 1 == active && i >= _tabWindow;
            tab.Lean = tab.IsStripVisible && i - _tabWindow < _leanRow.Length ? _leanRow[i - _tabWindow] : null;
            if (tab.View != null)
                tab.View.PaneFrame.CornerRadius = new CornerRadius(show && tab.IsActive && tab.IsFirst ? 0 : radius.TopLeft,
                    show && tab.IsActive && tab.IsLast ? 0 : radius.TopRight, radius.BottomRight, radius.BottomLeft);
            tab.Notify();
        }
        LayOutRow();
        UpdateRetroPage(show, retroTabs);
        // The page tucks 1px under the strip, and one stroke more off whole device rows, by app size and
        // Windows scaling together, or its border shows as a line under the active tab (KillerUI
        // TabTuck). Checked again on Loaded, on DPI change and after an app size step.
        double tuck = 1 + KillerFamily.Windowing.TabTuck.Extra(KillerFamily.Windowing.TabTuck.OffWholeRows(TabBar),
            ActiveTab.View?.PaneFrame.BorderThickness.Top ?? 0);
        // In the title bar the band's own bottom margin does the tuck (TitleBarTabs.cs), so the page stays put.
        var margin = show && !TabsInTitle ? new Thickness(0, -tuck, 0, 0) : new Thickness(0);
        if (Pages.Margin != margin) Pages.Margin = margin;
        if (notify) TabLayoutChanged?.Invoke();
    }

    // Has the row read the tabs' places again (TabRow). A row that has no tab yet is laid out anyway.
    private void LayOutRow()
    {
        foreach (var tab in _tabs)
        {
#if WINDOWS
            var holder = TabStrip.ItemContainerGenerator.ContainerFromItem(tab);
#else
            var holder = TabStrip.ContainerFromItem(tab);
#endif
            if (holder is null || VisualTreeHelper.GetParent(holder) is not TabRow row) continue;
            row.InvalidateMeasure();
            return;
        }
    }

    /// <summary>
    /// KillerShell's Win98 tab page (Tabs.cs and its UpdateRetroTabInnerJoin), copied as they are. With the
    /// tabs showing on 98SE the page is a raised box whose edges sit in 2px of padding; on 98SE with one tab
    /// it is a 1px frame with a white top and left inside it; every other theme keeps the page's own edge.
    /// </summary>
    private void UpdateRetroPage(bool show, bool retroTheme)
    {
        foreach (var tab in _tabs)
        {
            if (tab.View is not { } page) continue;
            bool retroTabs = show && retroTheme && tab.IsActive;
            var frame = page.PaneFrame;
            // A tabbed 98SE page holds the listing straight inside its own raised edge, so the listing's
            // sunken well stands down while the strip shows (KillerShell Tabs.cs). Without a strip it comes back.
            foreach (string key in new[] { "PaneBevelLightThickness", "PaneBevelDarkThickness", "PaneBevel2LightThickness", "PaneBevel2DarkThickness" })
            {
                if (retroTabs) page.Resources[key] = new Thickness(0);
                else page.Resources.Remove(key);
            }
            if (!retroTabs)
            {
                page.RetroTabInnerJoin.Visibility = Visibility.Collapsed;
                page.RetroTabPageInner.Visibility = Visibility.Collapsed;
            }
            if (retroTabs)
            {
                // KillerScan's page (Theme.cs RaisePageBevel): two pixels a side, white then #dfdfdf down the left,
                // #808080 then black down the right and along the foot. The page's two top rows are the join
                // lines, so the content starts under them, two rows below the page top.
                frame.SetResourceReference(Controls.PaneEdge.LineProperty, "PaneBorderBrush");
                frame.BorderThickness = new Thickness(0);
                frame.Padding = new Thickness(2, 2, 2, 2);
                page.PaneBevelOuterDark.Margin = new Thickness(-2, 0, -2, -2);
                page.PaneBevelOuterDark.BorderThickness = new Thickness(1, 0, 0, 0);
                page.PaneBevelOuterLight.Margin = new Thickness(-2, 0, -2, -2);
                page.PaneBevelOuterLight.BorderThickness = new Thickness(0, 0, 1, 1);
                page.PaneBevelInnerDark.Margin = new Thickness(-1, 1, -1, -1);
                page.PaneBevelInnerDark.BorderThickness = new Thickness(1, 0, 0, 0);
                page.PaneBevelInnerLight.Margin = new Thickness(-1, 1, -1, -1);
                page.PaneBevelInnerLight.BorderThickness = new Thickness(0, 0, 1, 1);
                // Break the line now, in the pass that moved the tab, and again once layout settles, as
                // KillerShell does: deferred alone, the page's top rows blinked out for a frame.
                page.RetroTabInnerJoin.Visibility = Visibility.Visible;
                UpdateRetroTabInnerJoin(tab);
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => UpdateRetroTabInnerJoin(tab));
            }
            else if (retroTheme)
            {
                frame.SetResourceReference(Controls.PaneEdge.LineProperty, "PaneBorderBrush");
                frame.BorderThickness = new Thickness(1);
                frame.Padding = new Thickness(0);
                page.PaneBevelOuterLight.Margin = new Thickness(0);
                page.PaneBevelInnerLight.Margin = new Thickness(1);
                page.PaneBevelOuterDark.Margin = new Thickness(1);
                page.PaneBevelOuterDark.BorderThickness = new Thickness(1, 1, 0, 0);
                page.PaneBevelOuterLight.BorderThickness = new Thickness(0);
                page.PaneBevelInnerDark.BorderThickness = new Thickness(0);
                page.PaneBevelInnerLight.BorderThickness = new Thickness(0);
            }
            else
            {
                frame.SetResourceReference(Controls.PaneEdge.LineProperty, "PaneEdgeBrush");
                frame.SetResourceReference(Border.BorderThicknessProperty, "PaneEdgeSideThickness");
                frame.Padding = new Thickness(0);
                foreach (var bevel in new[] { page.PaneBevelOuterDark, page.PaneBevelOuterLight, page.PaneBevelInnerDark, page.PaneBevelInnerLight })
                    bevel.BorderThickness = new Thickness(0);
            }
        }
    }

    /// <summary>The page's white top row and the #dfdfdf row under it, broken where the selected tab stands
    /// (KillerShell Tabs.cs UpdateRetroTabInnerJoin, top strip).</summary>
    private void UpdateRetroTabInnerJoin(FilesTab tab)
    {
        if (tab.View is not { } page) return;
        // Clear the old break first, so a pass that bails out below never leaves a stale one.
        page.RetroTabInnerJoinLeft.Width = 0;
        page.RetroTabInnerJoinLeftInner.Width = 0;
        page.RetroTabInnerJoinRight.Width = 0;
        page.RetroTabInnerJoinCorner.Width = 0;
        page.RetroTabPageInner.Visibility = Visibility.Collapsed;
        if (!tab.IsActive || !TabsShown || Services.ThemeManager.Current != Services.Theme.SE98) return;
        TabStrip.UpdateLayout();
#if WINDOWS
        var container = TabStrip.ItemContainerGenerator.ContainerFromItem(tab);
#else
        var container = TabStrip.ContainerFromItem(tab);
#endif
        if (container is not FrameworkElement activeTab ||
            activeTab.ActualWidth <= 0 || page.RetroTabInnerJoin.ActualWidth <= 0) return;
        // Measure the tab's own face, not its container: the selected tab overhangs its cell on 98SE.
        if (VisualTreeHelper.GetChildrenCount(activeTab) > 0 &&
            VisualTreeHelper.GetChild(activeTab, 0) is FrameworkElement tabRoot && tabRoot.ActualWidth > 0)
            activeTab = tabRoot;

        Point activeOrigin = activeTab.TranslatePoint(new Point(0, 0), page.RetroTabInnerJoin);
        double joinWidth = page.RetroTabInnerJoin.ActualWidth;
        double activeLeft = Math.Max(0, Math.Min(joinWidth, Math.Round(activeOrigin.X)));
        double activeRight = Math.Max(activeLeft, Math.Min(joinWidth, Math.Round(activeOrigin.X + activeTab.ActualWidth)));
        // The rows end on the page's own right edge: the white row one short of its black column.
        if (joinWidth > 1) joinWidth -= 1;
        double outer = Math.Min(joinWidth, activeRight);
        double tabLeft = Math.Round(activeOrigin.X);
        page.RetroTabInnerJoinLeft.Width = Math.Max(0, Math.Min(joinWidth, tabLeft + 1));
        Canvas.SetLeft(page.RetroTabInnerJoinLeft, 0);
        page.RetroTabInnerJoinLeftInner.Width = tabLeft + 1 >= 0 && tabLeft + 1 < joinWidth ? 1 : 0;
        Canvas.SetLeft(page.RetroTabInnerJoinLeftInner, tabLeft + 1);
        // The selected tab's #808080 right column runs on through the white row.
        page.RetroTabInnerJoinCorner.Width = activeRight - 1 > activeLeft ? 1 : 0;
        Canvas.SetLeft(page.RetroTabInnerJoinCorner, activeRight - 1);
        page.RetroTabInnerJoinRight.Width = Math.Max(0, joinWidth - outer);
        Canvas.SetLeft(page.RetroTabInnerJoinRight, outer);

        double innerWidth = Math.Max(0, joinWidth - 1);
        page.RetroTabPageInner.Visibility = Visibility.Visible;
        page.RetroTabPageInnerLeft.Width = Math.Max(0, Math.Min(innerWidth, tabLeft));
        Canvas.SetLeft(page.RetroTabPageInnerLeft, 0);
        page.RetroTabPageInnerTabLight.Width = tabLeft >= 0 && tabLeft < innerWidth ? 1 : 0;
        Canvas.SetLeft(page.RetroTabPageInnerTabLight, tabLeft);
        page.RetroTabPageInnerTabInner.Width = tabLeft + 1 >= 0 && tabLeft + 1 < innerWidth ? 1 : 0;
        Canvas.SetLeft(page.RetroTabPageInnerTabInner, tabLeft + 1);
        double innerRight = Math.Min(innerWidth, activeRight - 1);
        page.RetroTabPageInnerRight.Width = Math.Max(0, innerWidth - innerRight);
        Canvas.SetLeft(page.RetroTabPageInnerRight, innerRight);
    }

    /// <summary>Tucks the page again for a new app size. MainWindow calls it once that size is laid out.</summary>
    internal void RefreshTabTuck() => UpdateTabLayout();

#if WINDOWS
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        UpdateTabLayout();
    }
#endif
    private void TabOverflow_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = TabOverflowButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var tab in _tabs.Where(tab => !tab.IsStripVisible))
        {
            var item = new MenuItem { Header = tab.Title, ToolTip = tab.View?.Navigation.CurrentFolder };
            item.Click += async (_, _) => await SelectTab(tab);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }
    private static ScrollViewer? FindScroll(DependencyObject root)
    {
        if (root is ScrollViewer scroll) return scroll;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (FindScroll(VisualTreeHelper.GetChild(root, i)) is { } child) return child;
        return null;
    }
    private static FilesTabState Capture(FilesTab tab)
    {
        if (tab.IsCollection) return new FilesTabState { Kind = "collection", Source = tab.Source };
        if (tab.Pending != null) return tab.Pending;
        var view = tab.View!;
        var state = view.Navigation;
        var scroll = FindScroll(view.ResultsList);
        return new FilesTabState
        {
            Folder = state.CurrentFolder, History = state.History.ToArray(), HistoryIndex = state.HistoryIndex,
            Filter = state.FilterText, Selection = view.SelectedPaths.ToArray(), Mode = view.CurrentMode,
            Horizontal = scroll?.HorizontalOffset ?? 0, Vertical = scroll?.VerticalOffset ?? 0,
            Sort = state.SortIndex, Ascending = state.SortAsc, Hidden = state.ShowHidden, FoldersFirst = state.FoldersOnTop,
            Density = view.ViewState.Density, TileSize = view.ViewState.TileSize, RowIconSize = view.ViewState.RowIconSize,
            Columns = Enumerable.Range(1, 6).Select(view.ViewState.GetColumnWidth).ToArray(),
            SizeVisible = view.ViewState.SizeVisible, ModifiedVisible = view.ViewState.ModifiedVisible,
            TypeVisible = view.ViewState.TypeVisible, CreatedVisible = view.ViewState.CreatedVisible
        };
    }
    public void SaveSession()
    {
        if (_disposed) return;
        // The collection page is saved first, as a "collection" entry, so its collection and
        // whether it was in front come back; the folder tabs follow in strip order.
        string json = JsonSerializer.Serialize(new Session
        {
            Active = ActiveTab == _library ? 0 : _tabs.IndexOf(ActiveTab) + 1,
            Tabs = _tabs.Prepend(_library).Select(Capture).ToArray()
        });
        if (Settings.Get("Files.Tabs") != json) Settings.Set("Files.Tabs", json);
    }
    /// <summary>On a Files page, Ctrl+T opens a folder tab, Ctrl+W closes the tab and Ctrl+Tab and
    /// Ctrl+Shift+Tab step through the strip. The collection page has no tabs to act on.</summary>
    public bool HandleTabKey(Key key, ModifierKeys modifiers)
    {
        if (!ActiveTab.IsFolder) return false;
        if (modifiers == ModifierKeys.Control && key == Key.T) { _ = NewTab(); return true; }
        if (modifiers == ModifierKeys.Control && key == Key.W) { _ = CloseTab(ActiveTab); return true; }
        if (key == Key.Tab && modifiers is ModifierKeys.Control or (ModifierKeys.Control | ModifierKeys.Shift))
        {
            int step = modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1;
            _ = SelectTab(_tabs[(_tabs.IndexOf(ActiveTab) + step + _tabs.Count) % _tabs.Count]);
            return true;
        }
        return false;
    }
    private async void NewTab_Click(object sender, RoutedEventArgs e) => await NewTab();
    private async void CloseTab_Click(object sender, RoutedEventArgs e) { if (((FrameworkElement)sender).DataContext is FilesTab tab) await CloseTab(tab); e.Handled = true; }
    private async void Tab_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not FilesTab tab) return;
        if (e.ChangedButton == MouseButton.Middle) { e.Handled = true; await CloseTab(tab); }
        else if (e.ChangedButton == MouseButton.Left) await SelectTab(tab);
    }
    private async void Tab_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space && ((FrameworkElement)sender).DataContext is FilesTab tab)
        { e.Handled = true; await SelectTab(tab); }
    }
    private void Tab_DragDown(object sender, MouseButtonEventArgs e) => _dragStart = e.GetPosition(this);
    private void Tab_DragMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || ((FrameworkElement)sender).DataContext is not FilesTab tab) return;
        var delta = e.GetPosition(this) - _dragStart;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(typeof(FilesTab), tab), DragDropEffects.Move);
    }
    private void Tab_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(FilesTab)) is FilesTab tab && ((FrameworkElement)sender).DataContext is FilesTab target)
        { MoveTab(tab, _tabs.IndexOf(target)); e.Handled = true; }
    }
    public void Dispose()
    {
        if (_disposed) return;
        SaveSession();
        _disposed = true;
        _saveTimer.Stop();
        StopUpdatingTabs();
        foreach (var tab in _tabs) tab.View?.Dispose();
    }
}
