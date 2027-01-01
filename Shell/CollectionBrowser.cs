using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Effects;
using KillerShot.Services;

namespace KillerShot.Shell;

internal sealed record CollectionChoice(string Source, string StoredName, IReadOnlyList<CaptureItem> Preview, int Count, string Style,
    string? StatusKey = null, string? Path = null)
{
    public string Name => Source == "all" ? LocaleManager.Loc("Str_Strip_All")
        : Source == "c0" ? LocaleManager.Loc("Str_Lib_Unfiled") : StoredName;
    public string? Status => StatusKey == null ? null : LocaleManager.Loc(StatusKey);
    public string Detail => Status ?? string.Format(CultureInfo.CurrentCulture,
        LocaleManager.Loc(Count == 1 ? "Str_Lib_CountOne" : "Str_Lib_Count"), Count);
    public string AccessibleName => Name + ", " + Detail;
}

internal sealed partial class CollectionBrowser : ListBox
{
    /// <summary>Fills a row's own card. Returns false for rows that have no card of their own
    /// (All captures, Unfiled), which keep the sidebar's menu.</summary>
    internal Func<CollectionChoice, ContextMenu, bool>? RowMenu { get; set; }

#if WINDOWS
    protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
    {
        base.PrepareContainerForItemOverride(element, item);
        PrepareRow(element, item);
    }

    protected override void ClearContainerForItemOverride(DependencyObject element, object item)
    {
        ClearRow(element);
        base.ClearContainerForItemOverride(element, item);
    }
#else
    protected override void PrepareContainerForItemOverride(Avalonia.Controls.Control container, object? item, int index)
    {
        base.PrepareContainerForItemOverride(container, item, index);
        PrepareRow(container, item);
    }

    protected override void ClearContainerForItemOverride(Avalonia.Controls.Control container)
    {
        ClearRow(container);
        base.ClearContainerForItemOverride(container);
    }
#endif

    private void PrepareRow(object element, object? item)
    {
        if (element is not ListBoxItem row) return;
        row.ContextMenuOpening -= Row_ContextMenuOpening;
        row.ContextMenu = null;
        if (item is not CollectionChoice choice || RowMenu is not { } fill) return;
        var probe = new ContextMenu();
        if (!fill(choice, probe)) return;
        row.ContextMenu = probe;
        row.ContextMenuOpening += Row_ContextMenuOpening;
    }

    private void ClearRow(object element)
    {
        if (element is ListBoxItem row) { row.ContextMenuOpening -= Row_ContextMenuOpening; row.ContextMenu = null; }
    }

    // The card is rebuilt each time it opens, so names, counts and KillerPDF are current.
    private void Row_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not ListBoxItem { DataContext: CollectionChoice choice, ContextMenu: ContextMenu menu } row || RowMenu is not { } fill) return;
        if (_pendingCard != null || menu.IsOpen) { e.Handled = true; return; }
        fill(choice, menu);
        HoldToolTips(row, menu);
    }

    // A right-click on another collection selects it on button down, and the album reloads for it. The reload
    // replaces the rows, so the card the click was about to open belonged to a row that no longer existed and the
    // first right-click showed nothing. The click is noted here and the card opens on the collection's new row
    // once the reload has settled, at the pointer, the way a right-click card does.
    private (string Source, string StoredName)? _pendingCard;

    // Letting go of the button can find the list without its rows, and the sidebar's own menu opened there as well.
    // The press has the card already, so its release asks for nothing. CursorLeft is -1 for the menu key.
    private bool _pressHasCard;

    private void List_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (!_pressHasCard || e.CursorLeft < 0) return;
        _pressHasCard = false;
        e.Handled = true;
    }

#if WINDOWS
    protected override void OnPreviewMouseRightButtonDown(System.Windows.Input.MouseButtonEventArgs e)
    {
        base.OnPreviewMouseRightButtonDown(e);
        NoteRightPress(ContainerFromElement(this, e.OriginalSource as DependencyObject));
    }
#else
    /// <summary>Avalonia has no preview right-button call, so the constructor tunnels the press here.</summary>
    private void RightPressPreview(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsRightButtonPressed || e.Source is not Avalonia.Visual source) return;
        NoteRightPress(Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<ListBoxItem>(source, includeSelf: true));
    }
#endif

    private void NoteRightPress(object? container)
    {
        _pressHasCard = false;
        if (container is not ListBoxItem { IsSelected: false, DataContext: CollectionChoice choice, ContextMenu: not null }) return;
        _pressHasCard = true;
        _pendingCard = (choice.Source, choice.StoredName);
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, OpenPendingCard);
    }

    private void OpenPendingCard()
    {
        if (_pendingCard is not { } key) return;
        _pendingCard = null;
        if (RowMenu is not { } fill) return;
        var item = Items.OfType<CollectionChoice>().FirstOrDefault(c => c.Source == key.Source && c.StoredName == key.StoredName);
#if WINDOWS
        var container = ItemContainerGenerator.ContainerFromItem(item);
#else
        var container = item == null ? null : ContainerFromItem(item);
#endif
        if (item == null || container is not ListBoxItem { ContextMenu: ContextMenu card } row) { _pressHasCard = false; return; }
        if (card.IsOpen) return;
        fill(item, card);
        HoldToolTips(row, card);
        card.PlacementTarget = row;
        card.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
        card.IsOpen = true;
    }

    public CollectionBrowser()
    {
        Background = Brushes.Transparent;
        BorderThickness = new Thickness(0);
        Padding = new Thickness(0);
        Controls.ScrollFade.SetEdges(this, Controls.FadeEdges.All);
        this.ContextMenuOpening += List_ContextMenuOpening;
#if !WINDOWS
        AddHandler(PointerPressedEvent, RightPressPreview, Avalonia.Interactivity.RoutingStrategies.Tunnel);
#endif
        AutomationProperties.SetName(this, LocaleManager.Loc("Str_Strip_Collection"));
        ApplyLook();
    }
}

/// <summary>A small photo preview for a virtualized collection row.</summary>
public sealed partial class CollectionPreview : StackPanel
{
    private readonly Grid _photos = new() { Height = 78, ClipToBounds = true };
    private readonly Canvas _pile = new() { ClipToBounds = false };
    private readonly TextBlock _name = new() { TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 4, 0, 0) };
    private readonly TextBlock _count = new() { FontSize = 11 };
    private readonly Border _label = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly StackPanel _captions = new();
    private readonly LabelStroke _stroke;
    private int _generation;
    private readonly List<(Border Frame, CaptureItem Item, int Index)> _scattered = [];
    private uint _scatterSeed;
    private static readonly (double X, double Y)[][] ScatterLayouts =
    [
        [(.27,.28),(.72,.73),(.74,.23),(.25,.77),(.48,.47),(.51,.82),(.80,.47),(.47,.17)],
        [(.24,.20),(.37,.35),(.52,.49),(.69,.66),(.78,.82),(.22,.63),(.70,.24),(.43,.80)],
        [(.50,.17),(.28,.29),(.22,.51),(.31,.74),(.53,.83),(.74,.70),(.79,.44),(.67,.26)],
        [(.21,.27),(.46,.21),(.74,.30),(.66,.49),(.37,.52),(.22,.73),(.50,.80),(.78,.73)],
        [(.20,.20),(.75,.20),(.28,.44),(.69,.44),(.39,.65),(.59,.66),(.26,.83),(.77,.83)],
        [(.50,.18),(.29,.36),(.73,.36),(.50,.49),(.21,.66),(.78,.66),(.48,.81),(.61,.30)],
        [(.23,.24),(.48,.29),(.76,.22),(.26,.50),(.70,.49),(.23,.78),(.49,.72),(.78,.80)],
        [(.75,.18),(.59,.34),(.42,.51),(.26,.69),(.20,.84),(.24,.25),(.77,.67),(.54,.82)],
        [(.29,.18),(.68,.29),(.35,.40),(.73,.51),(.28,.63),(.64,.75),(.43,.84),(.48,.28)],
        [(.21,.36),(.39,.22),(.65,.20),(.80,.38),(.65,.56),(.42,.52),(.27,.76),(.70,.81)],
        [(.24,.19),(.49,.35),(.77,.21),(.22,.51),(.74,.51),(.23,.80),(.51,.66),(.77,.81)],
        [(.39,.18),(.67,.25),(.23,.43),(.54,.45),(.79,.56),(.32,.70),(.60,.81),(.72,.73)],
    ];

    public CollectionPreview()
    {
        Children.Add(_photos);
        _captions.Children.Add(_name);
        _captions.Children.Add(_count);
        var labelContent = new Grid();
        var selectionWash = new Border();
        labelContent.Children.Add(selectionWash);
        _stroke = new LabelStroke(_name, _count);
        labelContent.Children.Add(_stroke);
        labelContent.Children.Add(_captions);
        _label.Child = labelContent;
        StyleLabel(selectionWash);
        Children.Add(_label);
        _photos.SizeChanged += (_, _) => PlaceScatteredPhotos();
        DataContextChanged += (_, _) => Refresh();
        Loaded += (_, _) => { ThemeManager.ThemeChanged += Refresh; Refresh(); };
        Unloaded += (_, _) => { ThemeManager.ThemeChanged -= Refresh; _generation++; _photos.Children.Clear(); _pile.Children.Clear(); _scattered.Clear(); };
    }

    /// <summary>The family's bar shadow weight: present on the modern themes, zero on flat ones like 98SE.</summary>
    private double PileShadowOpacity() => this.TryFindResource("BarShadowOpacity") is double opacity ? opacity : 0;

    internal void Relocalize()
    {
        if (DataContext is not CollectionChoice choice) return;
        _name.Text = choice.Name;
        _count.Text = choice.Detail;
        _stroke.InvalidateVisual();
        SetTip(choice.Path is { } path ? path + "\n" + choice.Detail : choice.AccessibleName);
        DependencyObject? parent = this;
        while (parent != null && parent is not ListBoxItem) parent = VisualTreeHelper.GetParent(parent);
        if (parent is ListBoxItem row) RenameRow(row, choice);
    }

    private async void Refresh()
    {
        int generation = ++_generation;
        _photos.Children.Clear();
        _pile.Children.Clear();
        _scattered.Clear();
        _photos.RowDefinitions.Clear();
        _photos.ColumnDefinitions.Clear();
        if (DataContext is not CollectionChoice choice) return;
        _scatterSeed = 2166136261;
        foreach (char character in choice.Source) _scatterSeed = unchecked((_scatterSeed ^ character) * 16777619);
        _name.Text = choice.Name;
        _count.Text = choice.Detail;
        _photos.Visibility = choice.Preview.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        // Minimized collections: one line each, the name with its count after it, and no photos.
        bool row = choice.Style == "rows";
        _captions.Orientation = row ? Orientation.Horizontal : Orientation.Vertical;
        _name.Margin = row ? new Thickness(0, 3, 8, 3) : new Thickness(0, 4, 0, 0);
        _count.VerticalAlignment = row ? VerticalAlignment.Center : VerticalAlignment.Top;
        _count.Opacity = row ? .7 : 1;
        _photos.Height = choice.Style == "pile" ? 112 : 78;
        bool stroke = choice.Style == "pile" && LabelStroke.Used;
        _captions.Margin = stroke ? LabelStroke.Around : choice.Style == "pile" ? new Thickness(2, 0, 2, 0) : default;
        _label.Margin = stroke ? LabelStroke.Hang : default;
        _stroke.OverPhotos = choice.Preview.Count > 0;
        _stroke.On = stroke;
        PaintLabel();
        _photos.ClipToBounds = choice.Style != "pile";
        if (choice.Style == "pile") _photos.Children.Add(_pile);
        // Where the pile's name has a plain card, a theme-weighted shadow lifts it off the photos. A stroke has its own.
        _label.Effect = choice.Style == "pile" && !stroke
            ? new DropShadowEffect { Color = Colors.Black, BlurRadius = 8, ShadowDepth = 2, Opacity = PileShadowOpacity() }
            : null;
        SetTip(choice.Path is { } path ? path + "\n" + choice.Detail : choice.AccessibleName);
        if (!IsLoaded) return;
        var preview = choice.Preview.Take(choice.Style == "pile" ? 12 : 4).Reverse().ToArray();
        var bitmaps = new BitmapSource?[preview.Length];
        if (choice.Style == "grid")
        {
            for (int i = 0; i < 2; i++)
            {
                _photos.RowDefinitions.Add(new RowDefinition());
                _photos.ColumnDefinitions.Add(new ColumnDefinition());
            }
        }
        for (int i = 0; i < preview.Length; i++)
        {
            var image = new Image { Width = 112, Height = 62, Stretch = Stretch.Uniform, IsHitTestVisible = false };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            var frame = new Border
            {
                Child = image, Padding = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, RenderTransform = new TranslateTransform(i * 5 - 8, -i * 3),
            };
            KillerFamily.Theming.PaneColors.SetOn(frame, "Pane");
            frame.SetResourceReference(BackgroundProperty, "ContentPaneBrush");
            frame.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
            frame.BorderThickness = new Thickness(1);
            if (choice.Style == "grid")
            {
                frame.RenderTransform = Transform.Identity;
                frame.HorizontalAlignment = HorizontalAlignment.Stretch;
                frame.VerticalAlignment = VerticalAlignment.Stretch;
                image.Width = double.NaN;
                image.Height = double.NaN;
                Grid.SetRow(frame, i / 2);
                Grid.SetColumn(frame, i % 2);
            }
            else if (choice.Style == "pile")
            {
                frame.Padding = new Thickness(0);
                image.Width = image.Height = double.NaN;
                frame.HorizontalAlignment = HorizontalAlignment.Left;
                frame.VerticalAlignment = VerticalAlignment.Top;
                _scattered.Add((frame, preview[i], i));
                PlaceScatteredPhotos();
                frame.Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 6, ShadowDepth = 2, Opacity = PileShadowOpacity() };
            }
            if (choice.Style == "pile") _pile.Children.Add(frame);
            else _photos.Children.Add(frame);
            var item = preview[i];
            frame.Cursor = Controls.DragCursors.Open;
            ImageDrag.AttachCapture(frame, _ => item);
            try
            {
                if (generation != _generation || !CaptureLibrary.IsCurrent(item)) return;
                var bitmap = await CaptureLibrary.LoadThumbAsync(item);
                if (generation != _generation || !CaptureLibrary.IsCurrent(item)) return;
                image.Source = bitmap;
                bitmaps[i] = bitmap;
            }
            catch (Exception) { /* The collection remains selectable if a preview is unavailable. */ }
        }
        if (choice.Style == "mini" && preview.Length > 0 && generation == _generation)
        {
            _photos.Children.Clear();
            int current = 0;
            var left = new Image { Width = 52, Height = 42, Opacity = .55, HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false };
            var right = new Image { Width = 52, Height = 42, Opacity = .55, HorizontalAlignment = HorizontalAlignment.Right, IsHitTestVisible = false };
            var center = new Image { Width = 108, Height = 66, Cursor = Controls.DragCursors.Open };
            ImageDrag.AttachCapture(center, _ => preview[current]);
            void Show()
            {
                center.Source = bitmaps[current];
                left.Source = current > 0 ? bitmaps[current - 1] : null;
                right.Source = current + 1 < bitmaps.Length ? bitmaps[current + 1] : null;
            }
            _photos.Children.Add(left);
            _photos.Children.Add(right);
            _photos.Children.Add(center);
            void Arrow(bool next)
            {
                var button = new Button
                {
                    FontFamily = new FontFamily("Segoe MDL2 Assets"),
                    Width = 22, Height = 24, Padding = new Thickness(0),
                    HorizontalAlignment = next ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                Controls.SideArrow.SetGlyph(button, next ? "" : "");
                string name = next ? "Str_PreviewNext" : "Str_PreviewPrevious";
                TipFromResource(button, name);
                button.SetResourceReference(AutomationProperties.NameProperty, name);
                button.Click += (_, e) => { current =(current + (next ? 1 : bitmaps.Length - 1)) % bitmaps.Length; Show(); e.Handled = true; };
                _photos.Children.Add(button);
            }
            Show();
            if (preview.Length > 1) { Arrow(false); Arrow(true); }
        }
    }

    private void PlaceScatteredPhotos()
    {
        double availableWidth = _photos.ActualWidth, availableHeight = _photos.Height;
        if (availableWidth <= 12 || availableHeight <= 12) return;
        _label.MaxWidth = availableWidth - _label.Margin.Left - _label.Margin.Right;
        foreach (var (frame, item, index) in _scattered)
        {
            uint variation = unchecked((uint)item.Id * 2654435761U ^ _scatterSeed);
            variation ^= variation >> 16;
            double aspect = item.Width > 0 && item.Height > 0 ? (double)item.Width / item.Height : 1.5;
            double photoWidth = Math.Min(Math.Min(140, availableWidth * (.52 + variation % 12 * .012)), 82 * aspect);
            double width = photoWidth + 2;
            double height = photoWidth / aspect + 2;
            double angle = (int)(variation % 43) - 21;
            double radians = angle * Math.PI / 180;
            double halfWidth = (Math.Abs(Math.Cos(radians)) * width + Math.Abs(Math.Sin(radians)) * height) / 2;
            double halfHeight = (Math.Abs(Math.Sin(radians)) * width + Math.Abs(Math.Cos(radians)) * height) / 2;
            var slots = ScatterLayouts[_scatterSeed % (uint)ScatterLayouts.Length];
            var slot = slots[index % slots.Length];
            if (_scattered.Count == 2) slot = index == 0 ? (.24, .35) : (.76, .80);
            double jitter = ((int)(variation % 13) - 6) * .006;
            double y = Math.Clamp((slot.Y - jitter) * availableHeight * 1.35 - 18, halfHeight - 12, availableHeight - halfHeight + 40);
            if (_scattered.Count == 2 && index == 0) y = Math.Max(y, halfHeight + 2);
            double x = (slot.X + jitter) * availableWidth;
            x = Math.Clamp(x, halfWidth - 6, availableWidth - halfWidth + 6);   // the same reach on both sides
            frame.Width = width;
            frame.Height = height;
            Canvas.SetLeft(frame, x - width / 2);
            Canvas.SetTop(frame, y - height / 2);
            TurnAboutCenter(frame, angle);
        }
    }
}
