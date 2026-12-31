using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerFamily.Layout;
using KillerShot.Controls;
using KillerShot.Services;

namespace KillerShot.Shell
{
    /// <summary>
    /// The collection strip: one collection of the library (or the Screenshots folder) beside the
    /// open picture, so the next one is a click or an arrow key away: a carousel above or below
    /// the editor. In the album it is the collection browser beside the workspace. It lives in a
    /// DockHost, which moves it between its sides and folds it away behind the rail's chevron.
    /// </summary>
    internal sealed class CollectionStrip : Border, IDisposable
    {
        /// <summary>A picture was chosen in the strip and should open in the editor.</summary>
        public event Action<CaptureItem>? OpenRequested;
        public event Action<CaptureItem, FrameworkElement>? ItemMenuRequested;

        public event Action? SourceChanged;
        public event Action<string>? StatusMessage;
        public string Source => _source;
        public bool AlbumMode => _albumMode;
        public string SourceCaption => _caption.Text ?? "";
        public string CountCaption => _count.Text ?? "";
        /// <summary>Gives each collection row in the album sidebar its own card.</summary>
        internal Func<CollectionChoice, ContextMenu, bool>? RowMenu { get => _browser.RowMenu; set => _browser.RowMenu = value; }

        internal FrameworkElement TestCarousel => _flow;
        internal ComboBox CollectionPicker => _picker;

        private readonly DockHost _host;
        private readonly ComboBox _picker = new() { MinWidth = 150, MaxWidth = 260, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        private readonly TextBlock _count = new() { FontSize = 11, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly TextBlock _caption = new() { FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly DockPanel _root = new();
        private readonly Grid _body = new();
        private readonly CollectionBrowser _browser = new();
        private bool _albumMode;
        private string _albumSource = "all";
        private readonly CoverFlow _flow;
        private readonly Slider _slider;
        private readonly DispatcherTimer _openDelay = new() { Interval = TimeSpan.FromMilliseconds(180) };
        private string? _pendingSource;
        private IReadOnlyList<CaptureItem> _items = [];
        /// <summary>Reads the album's captures for a load; replaced in self-tests to count reads.</summary>
        internal Func<IReadOnlyList<CaptureItem>> ItemsReader { get; set; } = () => CaptureLibrary.Items();
        private string _source = "all";          // all, c<id>, c0 (not in a collection), folder
        private bool _syncing;
        private volatile bool _disposed;
        private long? _current;
        private string? _followFolderPath;
        private long _albumSession = -1;
        private int _loadQueued;
        private bool _dirty;

        public CollectionStrip(DockHost host, Style sliderStyle)
        {
            _host = host;
            // No pane of its own: the strip sits on the window's own background and grain, as
            // KillerPDF's sidebar does, so its cards are the only surface in it.
            Background = Brushes.Transparent;
            Padding = new Thickness(8, 2, 8, 6);
            Focusable = false;
            Panel.SetZIndex(this, 1);

            _count.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
            _caption.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            _browser.SelectionChanged += (_, _) =>
            {
                if (_syncing || _browser.SelectedItem is not CollectionChoice choice) return;
                _followFolderPath = null;
                _source = choice.Source;
                Load(keepCurrent: true);
            };
            _picker.SelectionChanged += (_, _) =>
            {
                if (_syncing || _picker.SelectedItem is not ComboBoxItem { Tag: string tag }) return;
                _followFolderPath = null;
                _source = tag;
#if WINDOWS
                Load(keepCurrent: true);
#else
                // Load fills this list again, and Avalonia still reads it until the choice is made.
                Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() => Load(keepCurrent: true)));
#endif
            };
            _flow = new CoverFlow { ThumbnailSource = CaptureLibrary.RequestThumb, DeferHiddenLoading = true, Describe = LibraryView.Describe, ViewHeight = 1.2, AlignTop = true };
            _flow.SelectionChanged += () => { if (!_syncing) QueueOpen(_flow.SelectedItem); };
            _flow.ItemActivated += item => Open(item);
            _flow.ItemMenuRequested += ShowItemMenu;
            // Keep the slider in its own row above the pane's resize boundary.
            _slider = new Slider { Style = sliderStyle, Minimum = 0, Focusable = false, IsTabStop = false, Margin = new Thickness(40, 0, 40, 0) };
            _slider.SetBinding(RangeBase.MaximumProperty, new Binding(nameof(CoverFlow.MaximumIndex)) { Source = _flow });
            _slider.SetBinding(RangeBase.ValueProperty, new Binding(nameof(CoverFlow.SelectedIndex)) { Source = _flow, Mode = BindingMode.TwoWay });

            _openDelay.Tick += OpenDelayElapsed;

            Child = _root;

            _host.SideChanged += Relayout;
            _host.Turned += RefreshDockText;
            CaptureLibrary.Changed += OnLibraryChanged;
            FolderCaptures.Changed += OnFolderChanged;
            this.IsVisibleChanged += OnIsVisibleChanged;
            Relayout();
            Relocalize();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            CancelPendingOpen();
            _openDelay.Tick -= OpenDelayElapsed;
            _host.SideChanged -= Relayout;
            CaptureLibrary.Changed -= OnLibraryChanged;
            FolderCaptures.Changed -= OnFolderChanged;
            this.IsVisibleChanged -= OnIsVisibleChanged;
            OpenRequested = null;
            ItemMenuRequested = null;
            SourceChanged = null;
            StatusMessage = null;
        }

        private void OnLibraryChanged()
        {
            QueueLoad();
        }

        private void OnFolderChanged()
        {
            if (_disposed || Dispatcher.HasShutdownStarted) return;
            QueueLoad();
        }

        private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (IsVisible && _dirty) QueueLoad();
        }

        private void QueueLoad()
        {
            if (_disposed || Dispatcher.HasShutdownStarted || Interlocked.Exchange(ref _loadQueued, 1) != 0) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                Interlocked.Exchange(ref _loadQueued, 0);
                if (_disposed) return;
                if (!IsVisible || CaptureLibrary.VideoBusy) { _dirty = true; return; }
                Load(keepCurrent: true);
            }));
        }

        private void OpenDelayElapsed(object? sender, EventArgs e)
        {
            if (ImageDrag.Active) { CancelPendingOpen(); return; }
            if (_flow.IsMoving) return;
            var item = _openDelay.Tag as CaptureItem;
            string? source = _pendingSource;
            var selected = _flow.SelectedItem;
            CancelPendingOpen();
            if (item != null && CaptureLibrary.IsCurrent(item) && source == _source && selected == item) Open(item);
        }

        /// <summary>The collection browser in the album, a carousel above or below the editor.</summary>
        private void Relayout()
        {
            if (_disposed) return;
            CancelPendingOpen();
            _body.Children.Clear();
            _body.RowDefinitions.Clear();
            if (_albumMode) _body.Children.Add(_browser);
            else
            {
                _body.RowDefinitions.Add(new RowDefinition());
                _body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(_slider, 1);
                _body.Children.Add(_flow);
                _body.Children.Add(_slider);
            }

            _root.Children.Clear();
            _root.Children.Add(_body);
            Sync();
        }

        public void SetAlbumMode(bool album)
        {
            if (_albumMode == album) return;
            if (_albumMode) _albumSource = _source;
            _albumMode = album;
            if (album) _source = _albumSource;
            // Album: no top padding, so the first collection card starts by the Files tabs; the
            // browser's own top gutter keeps the room pile photos need. No bottom padding either: the
            // list goes down as far as the page beside it.
            Padding = album ? new Thickness(0) : new Thickness(8, 2, 8, 6);
            Relayout();
            Load(keepCurrent: true);
        }

        /// <summary>The dock's own tooltips, which name the side it is on. Docking, minimizing,
        /// restoring and resizing change only these, so they never reload the album.</summary>
        public void RefreshDockText()
        {
            string arrow = Arrow(_host.SeenAs(_host.Side));
            _host.RestoreText = Loc("Str_Dock_Restore") + "  (Alt+Shift+" + arrow + ")";
            _host.CollapseText = Loc("Str_Dock_Minimize") + "  (Alt+Shift+" + arrow + ")";
            _host.ResizeText = Loc("Str_Dock_Resize");
        }

        public void Relocalize()
        {
            AutomationProperties.SetName(_picker, Loc("Str_Strip_Collection"));
            AutomationProperties.SetName(_browser, Loc("Str_Strip_Collection"));
            RefreshDockText();
            Load(keepCurrent: true);
            for (int i = 0; i < _browser.Items.Count; i++)
                if (_browser.ItemContainerGenerator.ContainerFromIndex(i) is ListBoxItem row
                    && row.Template.FindName("content", row) is ContentPresenter presenter)
                {
                    presenter.ApplyTemplate();
                    if (VisualTreeHelper.GetChildrenCount(presenter) > 0
                        && VisualTreeHelper.GetChild(presenter, 0) is CollectionPreview preview) preview.Relocalize();
                }
        }

        private static string Arrow(DockSide side) => side switch
        {
            DockSide.Left => "Left", DockSide.Top => "Up", DockSide.Right => "Right", _ => "Down",
        };

        /// <summary>Follows the picture in the editor: its collection, with it selected.</summary>
        public void Follow(CaptureItem? item, string? filePath)
        {
            _followFolderPath = item == null && filePath != null && IsInFolder(filePath) ? filePath : null;
            if (item == null && filePath != null && IsInFolder(filePath))
                item = FolderCaptures.Snapshot().FirstOrDefault(i => string.Equals(FolderCaptures.PathOf(i.Id), filePath, StringComparison.OrdinalIgnoreCase));
            _current = item?.Id;
            if (item != null)
            {
                string want = item.CollectionId == FolderCaptures.CollectionId
                    ? FolderCaptures.IsSource(_source) && FolderCaptures.ItemsForSource(_source).Any(photo => photo.Id == item.Id)
                        ? _source : FolderCaptures.SourceForItem(item)
                    : _source == "all" ? "all"
                    : item.CollectionId is long cid ? "c" + cid.ToString(CultureInfo.InvariantCulture) : "c0";
                _source = want;
            }
            Load(keepCurrent: true);
        }

        private static bool IsInFolder(string path) =>
            string.Equals(System.IO.Path.GetDirectoryName(path)?.TrimEnd('\\'), FolderCaptures.Folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

        /// <summary>Fills the picker and the strip for the chosen source.</summary>
        private void Load(bool keepCurrent)
        {
            if (_disposed) return;
            if (CaptureLibrary.VideoBusy) { _dirty = true; return; }
            _dirty = false;
            CancelPendingOpen();
            long session = CaptureLibrary.Session;
            if (_albumSession != session)
            {
                _albumSession = session;
                _current = null;
                _source = "all";
                _albumSource = "all";
            }
            if (_followFolderPath is string path && FolderCaptures.Snapshot().FirstOrDefault(i =>
                string.Equals(FolderCaptures.PathOf(i.Id), path, StringComparison.OrdinalIgnoreCase)) is { } followed)
            {
                _current = followed.Id;
                _source = "folder";
                _followFolderPath = null;
            }
            _syncing = true;
            try
            {
                var collections = CaptureLibrary.Collections();
                _picker.Items.Clear();
                ComboBoxItem Add(string tag, string text)
                {
                    var item = new ComboBoxItem { Content = text, Tag = tag };
                    _picker.Items.Add(item);
                    return item;
                }
                var everything = Add("all", Loc("Str_Strip_All"));
                if (FolderCaptures.Enabled) Add("folder", FolderCaptures.Name);
                var folders = FolderCaptures.LinkedCollections();
                foreach (var folder in folders) Add(folder.Source, folder.Name);
                foreach (var c in collections) Add("c" + c.Id.ToString(CultureInfo.InvariantCulture), c.Name);
                Add("c0", Loc("Str_Lib_Unfiled"));
                var chosen = _picker.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string?)i.Tag == _source);
                if (chosen == null) { _source = "all"; chosen = everything; }
                _picker.SelectedItem = chosen;
                _caption.Text = chosen.Content?.ToString() ?? "";

                // One read of the album serves the collection previews and the strip alike.
                var all = FolderCaptures.IsSource(_source) && !_albumMode ? [] : ItemsReader();
                if (_albumMode)
                {
                    var known = collections.Select(c => c.Id).ToHashSet();
                    var membersByCollection = all.ToLookup(i => i.CollectionId);
                    var choices = new List<CollectionChoice>();
                    void Choice(string source, string name, IReadOnlyList<CaptureItem> members, string? status = null, string? path = null) =>
                        choices.Add(new CollectionChoice(source, name, Compact ? [] : members.Take(PreviewStyle == "pile" ? 12 : 4).ToArray(), members.Count, Compact ? "rows" : PreviewStyle, status, path));
                    Choice("all", Loc("Str_Strip_All"), all);
                    if (FolderCaptures.Enabled)
                    {
                        var members = FolderCaptures.Snapshot();
                        var status = FolderCaptures.StatusForSource("folder");
                        Choice("folder", FolderCaptures.Name, members, status is { Loading: true } ? "Str_FolderCollection_Loading"
                            : status is { Available: false } ? "Str_FolderCollection_Unavailable" : null, FolderCaptures.Folder);
                    }
                    foreach (var folder in folders) Choice(folder.Source, folder.Name, FolderCaptures.LinkedItems(folder.Source),
                        folder.Loading ? "Str_FolderCollection_Loading" : !folder.Available ? "Str_FolderCollection_Unavailable" : null, folder.Path);
                    foreach (var c in collections)
                        Choice("c" + c.Id.ToString(CultureInfo.InvariantCulture), c.Name, membersByCollection[c.Id].ToArray());
                    Choice("c0", Loc("Str_Lib_Unfiled"), all.Where(i => i.CollectionId is not long id || !known.Contains(id)).ToArray());
                    var existing = _browser.Items.OfType<CollectionChoice>().ToArray();
                    bool unchanged = existing.Length == choices.Count && existing.Zip(choices).All(pair =>
                        pair.First.Source == pair.Second.Source && pair.First.Name == pair.Second.Name
                        && pair.First.Count == pair.Second.Count && pair.First.Style == pair.Second.Style
                        && pair.First.Status == pair.Second.Status && pair.First.Path == pair.Second.Path
                        && pair.First.Preview.SequenceEqual(pair.Second.Preview));
                    if (!unchanged) _browser.ItemsSource = choices;
                    _browser.SelectedItem = _browser.Items.OfType<CollectionChoice>().FirstOrDefault(c => c.Source == _source);
                }

                _items = _source switch
                {
                    var folder when FolderCaptures.IsSource(folder) => FolderCaptures.ItemsForSource(folder),
                    "c0" => all.Where(i => i.CollectionId == null || !collections.Any(c => c.Id == i.CollectionId)).ToList(),
                    "all" => all,
                    _ => all.Where(i => "c" + i.CollectionId?.ToString(CultureInfo.InvariantCulture) == _source).ToList(),
                };
                _count.Text = string.Format(CultureInfo.CurrentCulture, Loc(_items.Count == 1 ? "Str_Lib_CountOne" : "Str_Lib_Count"), _items.Count);
                if (FolderCaptures.IsSource(_source) && FolderCaptures.StatusForSource(_source) is { } folderStatus)
                {
                    string? status = folderStatus.Loading ? "Str_FolderCollection_Loading" : !folderStatus.Available ? "Str_FolderCollection_Unavailable" : null;
                    if (status != null) _count.Text += " (" + Loc(status) + ")";
                }
                if (!_albumMode)
                {
                    _flow.Items = _items;
                    Sync();
                }
            }
            finally { _syncing = false; }
            SourceChanged?.Invoke();
        }

        /// <summary>Selects the picture in the editor without opening it again.</summary>
        private void Sync()
        {
            bool was = _syncing;
            _syncing = true;
            try
            {
                int index = _current is long id ? IndexOf(id) : -1;
                if (index >= 0) _flow.SelectedIndex = index;
            }
            finally { _syncing = was; }
        }

        private int IndexOf(long id)
        {
            for (int i = 0; i < _items.Count; i++) if (_items[i].Id == id) return i;
            return -1;
        }

        /// <summary>Arrow keys and the slider move through the strip quickly; the picture opens
        /// once the selection rests for a moment.</summary>
        private void QueueOpen(CaptureItem? item)
        {
            CancelPendingOpen();
            if (_albumMode || _disposed || item == null || !CaptureLibrary.IsCurrent(item) || item.Id == _current) return;
            _openDelay.Tag = item;
            _pendingSource = _source;
            _openDelay.Start();
        }

        private void CancelPendingOpen()
        {
            _openDelay.Stop();
            _openDelay.Tag = null;
            _pendingSource = null;
        }

        private void ShowItemMenu(CaptureItem item, FrameworkElement anchor)
        {
            CancelPendingOpen();
            ItemMenuRequested?.Invoke(item, anchor);
        }

        public ContextMenu SourceMenu(FrameworkElement anchor)
        {
            var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Top };
            foreach (var choice in _picker.Items.OfType<ComboBoxItem>())
            {
                if (choice.Tag is not string tag) continue;
                var item = new MenuItem { Header = choice.Content, IsCheckable = true, IsChecked = tag == _source };
                item.Click += (_, _) => { _followFolderPath = null; _source = tag; Load(keepCurrent: true); };
                menu.Items.Add(item);
            }
            menu.Items.Add(new Separator());
            var openFolder = new MenuItem { Header = Loc("Str_FolderCollection_Add") };
            openFolder.Click += (_, _) =>
            {
                var dialog = new FileDialog(FileDialogMode.Folder)
                {
                    Title = Loc("Str_Btn_Select"),
                    InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                };
                if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
                try { SetSource(FolderCaptures.AddFolder(dialog.FileName)); }
                catch (Exception ex) { StatusMessage?.Invoke(ex.Message); }
            };
            menu.Items.Add(openFolder);
            if (_source.StartsWith("folder:", StringComparison.Ordinal))
            {
                var remove = new MenuItem { Header = Loc("Str_FolderCollection_Remove"), ToolTip = FolderCaptures.PathForSource(_source) };
                remove.Click += (_, _) =>
                {
                    try { FolderCaptures.RemoveFolder(_source); SetSource("all"); }
                    catch (Exception error) { StatusMessage?.Invoke(error.Message); }
                };
                menu.Items.Add(remove);
            }
            return menu;
        }

        /// <summary>Demo hook: scrolls the collection list to a fraction of its length.</summary>
        internal void TestScrollTo(double fraction)
        {
            _browser.UpdateLayout();
            if (Find<ScrollViewer>(_browser) is { } scroller)
            {
                scroller.ScrollToVerticalOffset(scroller.ScrollableHeight * fraction);
                scroller.ScrollToHorizontalOffset(scroller.ScrollableWidth * fraction);
            }
            static T? Find<T>(DependencyObject root) where T : DependencyObject
            {
                for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
                {
                    var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
                    if (child is T hit) return hit;
                    if (Find<T>(child) is { } deeper) return deeper;
                }
                return null;
            }
        }

        /// <summary>Minimize collections: each collection is one line, its name and count, with no
        /// photos, so the sidebar holds many more in the same space. The preview style stays set for
        /// when it is turned off again.</summary>
        public bool Compact
        {
            get => Settings.GetBool("CollectionSidebarCompact", false);
            set { Settings.SetBool("CollectionSidebarCompact", value); Load(keepCurrent: true); }
        }

        public string PreviewStyle => Settings.Get("CollectionPreview") is "stack" or "grid" or "mini"
            ? Settings.Get("CollectionPreview")! : "pile";

        /// <summary>The four looks as tiles, the one in use filled. A tile's Id is its look's name.</summary>
        public IReadOnlyList<KillerFamily.Controls.CardTile> PreviewTiles()
            => new[] { ("stack", "\uE81E"), ("grid", "\uE80A"), ("mini", "\uE7C5"), ("pile", "\uE8B9") }
                .Select(look => new KillerFamily.Controls.CardTile(look.Item2, Loc("Str_Preview_" + look.Item1), null, () => SetPreview(look.Item1))
                    { Id = look.Item1, Checked = PreviewStyle == look.Item1 }).ToList();

        /// <summary>Shows the collections in a look by its name.</summary>
        internal void SetPreview(string style)
        {
            Settings.Set("CollectionPreview", style);
            Load(keepCurrent: true);
        }

        private void Open(CaptureItem item)
        {
            CancelPendingOpen();
            if (_disposed || !CaptureLibrary.IsCurrent(item) || item.Id == _current) return;
            OpenRequested?.Invoke(item);
        }

        /// <summary>For the self-test: show a source by its tag.</summary>
        internal void TestShow(string source)
            => SetSource(source);

        internal void SetSource(string source)
        {
            _followFolderPath = null;
            _source = source;
            Load(keepCurrent: true);
        }

        private static string Loc(string key) => LocaleManager.Loc(key);
    }
}
