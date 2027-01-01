using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShot.Services;

namespace KillerShot.Controls;

/// <summary>
/// A cover flow of captures, in the style of the old iTunes album browser: the current capture
/// faces the viewer, the rest stand angled to either side, and every picture stands on a glossy
/// floor with its reflection beneath it. Drawn with real perspective: in a Viewport3D on Windows
/// (CoverFlow.Windows.cs), and as projected drawings on Linux (Linux/Platform/CoverFlow.Linux.cs).
/// This file holds what both share: the items, selection, motion, framing, card faces and input.
///
/// Position is a double that eases toward SelectedIndex, so a jump of any distance slides
/// through the pictures in between. Only the pictures near the position exist as cards; they
/// are created and dropped as the position moves, and each card's turn and place is recomputed
/// every frame while it eases.
///
/// Mouse: click a side picture to bring it to the front, click the front picture to open it,
/// wheel to step, right-click for the item menu. Keyboard: Left, Right, Home, End, Page Up and
/// Page Down move; Enter opens; the context menu key or Shift+F10 opens the item menu.
/// </summary>
internal sealed partial class CoverFlow :
#if WINDOWS
    FrameworkElement,
#else
    KillerShot.Linux.DrawnSurface,
#endif
    ICaptureCarousel
{
    private const int MinWindow = 9;         // models kept on each side of the position, at least
    private const double SideAngle = 62;     // degrees a side picture is turned
    private const double CenterGap = 1.15;   // distance from the front picture to the first side one
    private const double SideStep = 0.40;    // distance between side pictures
    private const double SideDepth = 0.75;   // how far behind the front picture the side ones stand
    private const double MaxPictureWidth = 1.5;     // the widest a picture is drawn, in model units
    private const double MaxPictureHeight = 1.0;
    private const double CameraDistance = 3.1;
    /// <summary>The height the camera looks along, in model units: the middle of the view, with
    /// the pictures above it and their reflections below. Lower trims the room above the
    /// pictures and shows more of the reflections.</summary>
    public double ViewCenterY
    {
        get => _viewCenterY;
        set
        {
            _viewCenterY = value;
            UpdateCamera(RenderSize);
        }
    }
    private double _viewCenterY = 0.50;
    /// <summary>Model units visible top to bottom at the front picture. Smaller draws the
    /// pictures larger; the collection strip, which is short, uses a smaller value.</summary>
    public double ViewHeight { get; set; } = 1.60;
    /// <summary>Frames the front picture's top edge at the top of the view, for the short strip
    /// under the toolbar, so no empty band sits between the toolbar and the pictures.</summary>
    public bool AlignTop { get; set; }
    /// <summary>Enables Ctrl+wheel depth changes for album carousels.</summary>
    public bool PerspectiveZoomEnabled { get; set; }
    /// <summary>Shelves leave the vertical wheel to their enclosing library scroller.</summary>
    public bool ShelfMode { get; set; }
    /// <summary>Responsive framing for the album's primary photo, independent of compact strips.</summary>
    public bool MainView { get; set; }
    private double _visibleWidth = MinViewWidth;
    public bool ShowInfoCards
    {
        get => _showInfoCards;
        set { if (_showInfoCards == value) return; _showInfoCards = value; RefreshCards(); }
    }
    private bool _showInfoCards = ViewInfoCards.Get();
    private double _perspectiveZoom;
    private const double MinViewWidth = 4.6;      // model units always visible across at the front picture

    private readonly Dictionary<int, Card> _cards = [];
    private readonly HashSet<CaptureItem> _blank = [];   // drawn gray, because their pictures weren't there yet
    private IReadOnlyList<CaptureItem> _items = [];
    private readonly HashSet<CaptureItem> _itemMembership = [];
    private readonly CarouselMotion _motion;
    private double _position => _motion.Position;
    private int _orderBucket = int.MinValue;
    public bool IsMoving => _motion.IsMoving;

    /// <summary>Gives a capture's thumbnail; null draws a blank card.</summary>
    public Func<CaptureItem, BitmapSource?>? ThumbnailSource { get; set; }
    public bool DeferHiddenLoading { get; set; }
    public Func<CaptureItem, BitmapSource?>? SelectedPreviewSource { get; set; }
    private readonly SemaphoreSlim _previewSlot = new(1);
    private CancellationTokenSource? _previewRequest;
    private CaptureItem? _previewItem;
    private BitmapSource? _previewBitmap;

    /// <summary>The front picture was clicked or Enter was pressed.</summary>
    public event Action<CaptureItem>? ItemActivated;

    /// <summary>The item menu was asked for, with the item and the element to anchor it to.</summary>
    public event Action<CaptureItem, FrameworkElement>? ItemMenuRequested;

    /// <summary>Delete was pressed on the front picture.</summary>
    public event Action<CaptureItem>? DeleteRequested;

    /// <summary>The front picture changed.</summary>
    public event Action? SelectionChanged;

#if WINDOWS
    public static readonly DependencyProperty SelectedIndexProperty = DependencyProperty.Register(
        nameof(SelectedIndex), typeof(int), typeof(CoverFlow),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnSelectedIndexChanged, CoerceSelectedIndex));

    public static readonly DependencyProperty MaximumIndexProperty = DependencyProperty.Register(
        nameof(MaximumIndex), typeof(int), typeof(CoverFlow), new PropertyMetadata(0));
#else
    // Avalonia's own typed property coerces and binds both ways; the kit's WPF-shaped registration does neither.
    public static readonly Avalonia.StyledProperty<int> SelectedIndexProperty = Avalonia.AvaloniaProperty.Register<CoverFlow, int>(
        nameof(SelectedIndex), 0, defaultBindingMode: Avalonia.Data.BindingMode.TwoWay, coerce: (d, value) => (int)CoerceSelectedIndex(d, value));

    static CoverFlow() => SelectedIndexProperty.Changed.AddClassHandler<CoverFlow>((d, e) => OnSelectedIndexChanged(d, new(e.Property, e.OldValue, e.NewValue)));

    // Typed too: a binding finds a property by its plain name, which the kit's registration does not keep.
    public static readonly Avalonia.StyledProperty<int> MaximumIndexProperty = Avalonia.AvaloniaProperty.Register<CoverFlow, int>(nameof(MaximumIndex));
#endif

    public int SelectedIndex
    {
        get => (int)GetValue(SelectedIndexProperty);
        set => SetValue(SelectedIndexProperty, value);
    }

    /// <summary>The last index, for a slider bound to SelectedIndex.</summary>
    public int MaximumIndex
    {
        get => (int)GetValue(MaximumIndexProperty);
        private set => SetValue(MaximumIndexProperty, value);
    }

    public CaptureItem? SelectedItem => SelectedIndex >= 0 && SelectedIndex < _items.Count ? _items[SelectedIndex] : null;

    public IReadOnlyList<CaptureItem> Items
    {
        get => _items;
        set
        {
            long? keep = SelectedItem?.Id;
            _items = value ?? [];
            _itemMembership.Clear();
            _itemMembership.UnionWith(_items);
            RefreshPhotoShadow();
            ClearCards();
            MaximumIndex = Math.Max(0, _items.Count - 1);
            int index = keep is long id ? IndexOf(id) : 0;
            SetCurrentValue(SelectedIndexProperty, Math.Max(0, index));
            _motion.Reset(SelectedIndex);
            Rebuild();
            QueueSelectedPreview();
            SelectionChanged?.Invoke();
            UpdateName();
        }
    }

    public CoverFlow()
    {
        // A perspective scene of captures: the cards, their captions and the drag direction are drawn
        // in place, so a right-to-left interface must not mirror it (Services/LayoutDirection.cs).
        FlowDirection = FlowDirection.LeftToRight;
        _motion = new CarouselMotion(this, Rebuild, false,
            () => ActualWidth * SideStep / Math.Max(.1, _visibleWidth),
            () => Math.Max(0, _items.Count - 1), index => SetCurrentValue(SelectedIndexProperty, index));
        ImageDrag.AttachCapture(this, point =>
            IndexAt(point) is int index && index < _items.Count ? _items[index] : null, verticalNavigation: false);
        Focusable = true;
        // The picture in the middle is the one the keys work on, so the carousel needs no frame around it.
        FocusVisualStyle = KillerFamily.Accessibility.AccessibleControls.PaneFocusStyle;
        ClipToBounds = true;
        InitScene();
        this.IsVisibleChanged += (_, _) => { Rebuild(); FillBlankCards(); QueueSelectedPreview(); };
        Loaded += (_, _) =>
        {
            ThemeManager.ThemeChanged += RefreshCards;
            CaptureLibrary.ThumbnailReady += OnThumbnailReady;
            CardColors.Changed += RefreshCards;
            ViewInfoCards.Changed += SyncInfoCards;
            SyncInfoCards();
            FillBlankCards();
            QueueSelectedPreview();
        };
        Unloaded += (_, _) =>
        {
            ThemeManager.ThemeChanged -= RefreshCards;
            CaptureLibrary.ThumbnailReady -= OnThumbnailReady;
            CardColors.Changed -= RefreshCards;
            ViewInfoCards.Changed -= SyncInfoCards;
            _previewRequest?.Cancel();
            _previewRequest = null;
            _previewItem = null;
            _previewBitmap = null;
        };
    }

    private void SyncInfoCards() => ShowInfoCards = ViewInfoCards.Get();

    private void OnThumbnailReady(CaptureItem item) => Dispatcher.BeginInvoke(new Action(() =>
    {
        if (!IsLoaded || !IsVisible || !_itemMembership.Contains(item)) return;
        RedrawCards(card => card == item);
    }));

    /// <summary>Draws the gray cards again. A picture that came before the carousel was loaded, or
    /// while it was hidden, was announced to nobody, so its card would stay gray.</summary>
    private void FillBlankCards()
    {
        if (IsVisible && _blank.Count > 0) RedrawCards(_blank.Contains);
    }

    private void RedrawCards(Func<CaptureItem, bool> which)
    {
        foreach (int index in _cards.Keys.Where(index => which(_items[index])).ToArray())
        {
            RemoveCard(_cards[index]);
            _cards[index] = CreateCard(index);
        }
        _orderBucket = int.MinValue;
        Place();
    }

    private int IndexOf(long id)
    {
        for (int i = 0; i < _items.Count; i++) if (_items[i].Id == id) return i;
        return -1;
    }

    /// <summary>Brings a capture to the front, sliding there.</summary>
    public void Select(long id)
    {
        int i = IndexOf(id);
        if (i >= 0) SelectedIndex = i;
    }

    private static object CoerceSelectedIndex(DependencyObject d, object value)
    {
        var flow = (CoverFlow)d;
        int max = Math.Max(0, flow._items.Count - 1);
        return Math.Clamp((int)value, 0, max);
    }

    private static void OnSelectedIndexChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var flow = (CoverFlow)d;
        flow._motion.MoveTo(flow.SelectedIndex);
        flow.QueueSelectedPreview();
        flow.SelectionChanged?.Invoke();
        flow.UpdateName();
    }

    // ---- layout ----

    /// <summary>How many pictures are kept on each side of the front one: enough to reach both
    /// ends of the carousel at the depth the side pictures stand, so a wide carousel is filled
    /// edge to edge instead of leaving a column in the middle.</summary>
    private int Window
    {
        get
        {
            double halfWidth = _visibleWidth / 2 * (CameraDistance + SideDepth) / CameraDistance;
            return Math.Clamp((int)Math.Ceiling((halfWidth - CenterGap) / SideStep) + 3, MinWindow, 80);
        }
    }

    /// <summary>Works out where the camera looks and how wide it sees, and hands both to the
    /// platform's scene. The field of view is horizontal, as WPF's is, so it is worked out from
    /// the shape of the control.</summary>
    private void UpdateCamera(Size size)
    {
        // In a wide, short control the front picture and its reflection fill the height and the
        // extra width shows more pictures to the sides; in a taller one the view widens until
        // the front picture and two side pictures each way fit across.
        var (width, pictureHeight) = PictureSize(SelectedItem);
        double center = MainView ? pictureHeight * .43 : _viewCenterY;
        double aim = center + ((MainView ? pictureHeight * .5 : .5) - center) * Math.Clamp(_perspectiveZoom / 1.5, 0, 1);
        double? fieldOfView = null;
        if (size.Width > 0 && size.Height > 0)
        {
            double aspect = size.Width / size.Height;
            double height = Math.Max(ViewHeight, MinViewWidth / aspect) * (1 + .12 * _perspectiveZoom);
            if (AlignTop && !MainView)
            {
                // A sliver of room above the tallest picture's top edge, the rest below it. Framed
                // from the tallest a picture can be, not the front one, so a taller neighbour is
                // never cut off and the view does not jump while scrolling.
                aim = MaxPictureHeight + height * .03 - height / 2;
            }
            if (!MainView)
            {
                // Depth moves pictures toward the camera, where they draw taller: the front one
                // when deeper, the side ones (nearest at their inner edge) when shallower. Widen
                // the view, or for a top-aligned strip lower the aim, until the nearest picture's
                // top edge still fits inside the carousel.
                double sideNear = -SideDepth - 1.2 * _perspectiveZoom + MaxPictureWidth / 2 * Math.Sin(SideAngle * Math.PI / 180);
                double frontNear = .9 * _perspectiveZoom;
                double Scale(double z) => CameraDistance / (CameraDistance - Math.Max(0, z));
                // Each limit is the lowest aim at which that picture's top still fits, so the aim
                // takes the largest of them: a short front picture must not pull the view down
                // under its taller neighbours' tops.
                if (AlignTop)
                    aim = Math.Max(aim, Math.Max(MaxPictureHeight - height * .47 / Scale(sideNear), pictureHeight - height * .47 / Scale(frontNear)));
                else
                    height = Math.Max(height, Math.Max((MaxPictureHeight - aim) * Scale(sideNear), (pictureHeight - aim) * Scale(frontNear)) * 2 / .94);
            }
            if (MainView)
            {
                double projection = CameraDistance / (CameraDistance - .9 * _perspectiveZoom);
                height = Math.Max(pictureHeight * 1.28, width / .62 / aspect) * (1 + .12 * _perspectiveZoom);
                height = Math.Max(height, Math.Max(pictureHeight * 1.15, width / .90 / aspect) * projection);
            }
            _visibleWidth = height * aspect;
            double halfV = height / 2 / CameraDistance;
            fieldOfView = Math.Min(150, 2 * Math.Atan(aspect * halfV) * 180 / Math.PI);
        }
        ApplyCamera(aim, fieldOfView);
    }

    // ---- cards ----

    private void RefreshCards()
    {
        RefreshPhotoShadow();
        ClearCards();
        Rebuild();
    }

    private async void QueueSelectedPreview()
    {
        _previewRequest?.Cancel();
        _previewRequest = null;
        if (!MainView || !IsVisible || SelectedPreviewSource is not { } load || SelectedItem is not { } item)
        {
            _previewItem = null;
            _previewBitmap = null;
            return;
        }
        if (_previewItem == item && _previewBitmap != null) return;
        _previewItem = null;
        _previewBitmap = null;
        using var request = new CancellationTokenSource();
        _previewRequest = request;
        try
        {
            await Task.Delay(150, request.Token);
            await _previewSlot.WaitAsync(request.Token);
            try
            {
                request.Token.ThrowIfCancellationRequested();
                var bitmap = await Task.Run(() => load(item));
                if (request.IsCancellationRequested || !IsLoaded || SelectedItem != item || !CaptureLibrary.IsCurrent(item)) return;
                _previewItem = item;
                _previewBitmap = bitmap;
                RefreshCards();
            }
            finally { _previewSlot.Release(); }
        }
        catch (OperationCanceledException) { }
        catch (Exception) { /* The thumbnail remains available when the larger preview cannot load. */ }
        finally { if (ReferenceEquals(_previewRequest, request)) _previewRequest = null; }
    }

    private void ClearCards()
    {
        _orderBucket = int.MinValue;
        foreach (var card in _cards.Values) RemoveCard(card);
        _cards.Clear();
        _blank.Clear();
    }

    /// <summary>Creates the cards near the position, drops the rest, and places them all.</summary>
    private void Rebuild()
    {
        if (DeferHiddenLoading && !IsVisible) return;
        UpdateCamera(RenderSize);
        int center = (int)Math.Round(_position);
        int first = Math.Max(0, center - Window), last = Math.Min(_items.Count - 1, center + Window);
        foreach (int stale in _cards.Keys.Where(k => k < first || k > last).ToList())
        {
            _orderBucket = int.MinValue;
            RemoveCard(_cards[stale]);
            _cards.Remove(stale);
        }
        for (int i = first; i <= last; i++)
            if (!_cards.ContainsKey(i)) { _cards[i] = CreateCard(i); _orderBucket = int.MinValue; }
        Place();
    }

    /// <summary>A card's face, Width by Height model units with its top left at the origin: the
    /// picture with its QR and video marks, and with info cards on, the card stock, caption and
    /// collection frame around it. The platform's scene stands it up and gives it a reflection.</summary>
    private (DrawingGroup Drawing, double Width, double Height) CardFace(CaptureItem item)
    {
        BitmapSource? thumb = _previewItem == item && _previewBitmap != null ? _previewBitmap : ThumbnailSource?.Invoke(item);
        if (thumb == null) _blank.Add(item); else _blank.Remove(item);
        double aspect = item.Height > 0 ? (double)item.Width / item.Height : 1.6;
        double w = Math.Min(MaxPictureWidth, MaxPictureHeight * aspect);
        double h = w / aspect;

        Brush faceBrush = thumb != null
            ? new ImageBrush(thumb) { Stretch = Stretch.Fill }
            : new SolidColorBrush(Color.FromRgb(60, 60, 60));
        const double inset = .035, captionBand = .22;
        double cardWidth = Math.Max(.5, w), cardHeight = Math.Min(MaxPictureHeight, h + captionBand + inset * 2);
        // How large one unit of the picture is on the front card, in the app's units and in pixels. An info card makes it smaller.
        double unit = ActualWidth > 0 && _visibleWidth > 0
            ? ActualWidth / _visibleWidth * CameraDistance / (CameraDistance - .9 * _perspectiveZoom) : 260;
        if (ShowInfoCards) unit *= Math.Min(cardWidth - inset * 2, (cardHeight - captionBand - inset) * aspect) / w;
        double pixels = unit * PaintedIcon.Place(this).Unit;
        var cardDrawing = VideoMark.Draw(QrMark.Drawing(faceBrush, w, h, item.HasQr, pixels, unit), w, h, VideoCaptures.IsVideo(item), pixels);
        if (ShowInfoCards)
        {
            (w, h) = (cardWidth, cardHeight);
            var stock = CardColors.StripCard();
            var drawing = new DrawingGroup();
            double corner = ThemeManager.Current == Services.Theme.SE98 ? 0 : .015;
            drawing.Children.Add(new GeometryDrawing(new SolidColorBrush(stock), null,
                new RectangleGeometry(new Rect(0, 0, w, h), corner, corner)));
            double pictureWidth = Math.Min(w - inset * 2, (h - captionBand - inset) * aspect);
            double pictureHeight = pictureWidth / aspect;
            var picture = new Rect((w - pictureWidth) / 2, inset, pictureWidth, pictureHeight);
            drawing.Children.Add(new GeometryDrawing(new DrawingBrush(cardDrawing), null, new RectangleGeometry(picture)));
            var ink = CardColors.IsLight(stock) ? Brushes.Black : Brushes.White;
            string caption = Describe?.Invoke(item) ?? item.Window ?? item.Mode;
            var text = new FormattedText(caption, System.Globalization.CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight, new Typeface("Segoe UI"), .060, ink, 1)
            {
                MaxTextWidth = w - inset * 2, MaxLineCount = 2, Trimming = TextTrimming.CharacterEllipsis,
            };
            drawing.Children.Add(new GeometryDrawing(ink, null, text.BuildGeometry(new Point(inset, h - captionBand + .025))));
            if (CardColors.Collection(item.CollectionId) is Color accent)
            {
                double border = ActualWidth > 0 ? 2 * _visibleWidth / ActualWidth * (CameraDistance - .9 * _perspectiveZoom) / CameraDistance : .012;
                PhotoCardBorder.DrawFrame(drawing, new Rect(0, 0, w, h), corner, accent, border);
            }
            cardDrawing = drawing;
        }
        return (cardDrawing, w, h);
    }

    private (double Width, double Height) PictureSize(CaptureItem? item)
    {
        double aspect = item is { Width: > 0, Height: > 0 } ? (double)item.Width / item.Height : 1.6;
        double width = Math.Min(MaxPictureWidth, MaxPictureHeight * aspect);
        double height = width / aspect;
        return ShowInfoCards ? (Math.Max(.5, width), Math.Min(MaxPictureHeight, height + .29)) : (width, height);
    }

    /// <summary>Sets every card's turn and place from its distance to the position. Within one
    /// step of the front the values blend, so a picture swings smoothly into and out of it.</summary>
    private void Place()
    {
        foreach (var (index, card) in _cards)
        {
            double d = index - _position;
            double ad = Math.Abs(d), sign = Math.Sign(d);
            double t = Math.Min(1, ad);
            double x = sign * (t * CenterGap + Math.Max(0, ad - 1) * SideStep);
            double z = -t * SideDepth - Math.Max(0, ad - 1) * 0.02;
            // Widen the lens while bringing the front forward and sending the sides back.
            // The blend follows motion between cards and is exactly the original depth at zero.
            z += _perspectiveZoom * (.9 * (1 - t) - 1.2 * t);
            PlaceCard(card, -sign * t * SideAngle, x, z);
        }
        // Draw back to front, so nearer pictures cover farther ones.
        // Relative depths only swap when the position crosses a half-card boundary.
        int bucket = (int)Math.Floor(_position * 2);
        if (_orderBucket == bucket) return;
        _orderBucket = bucket;
        OrderCards();
    }

    // ---- input ----

    /// <summary>Self-test hook: which picture a point lands on.</summary>
    internal int? TestIndexAt(Point p) => IndexAt(p);
    /// <summary>Self-test hook: how many cards are drawn without their picture.</summary>
    internal int TestBlankCards => _cards.Keys.Count(index => _blank.Contains(_items[index]));

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { base.OnMouseLeftButtonDown(e); _motion.Press(e); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); _motion.Drag(e); UpdateHover(e.GetPosition(this)); }
    public void UpdateHover(Point position) => Cursor = IndexAt(position).HasValue ? DragCursors.Open : Cursors.Arrow;
    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); Cursor = Cursors.Arrow; }
    protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); _motion.LostCapture(); }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_motion.Release(e)) { e.Handled = true; return; }
        Focus();
        if (IndexAt(e.GetPosition(this)) is not int i) return;
        e.Handled = true;
        if (i == SelectedIndex) ItemActivated?.Invoke(_items[i]);
        else SelectedIndex = i;
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e);
        _motion.Interrupt();
        Focus();
        if (IndexAt(e.GetPosition(this)) is not int i) return;
        e.Handled = true;
        SelectedIndex = i;
        ItemMenuRequested?.Invoke(_items[i], this);
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        e.Handled = HandleWheel(e.Delta, Keyboard.Modifiers);
    }

    public bool HandleWheel(int delta, ModifierKeys modifiers)
    {
        if (_items.Count == 0) return false;
        if (ShelfMode && (modifiers & (ModifierKeys.Shift | ModifierKeys.Control)) == 0) return false;
        if (PerspectiveZoomEnabled && (modifiers & ModifierKeys.Control) != 0)
        {
            _perspectiveZoom = Math.Clamp(_perspectiveZoom + delta / 1200.0, -.5, 1.5);
            UpdateCamera(RenderSize);
            Place();
            return true;
        }
        _motion.Interrupt();
        // Wheel up steps forward and wheel down steps back: the other way
        // round read as backwards.
        SelectedIndex += delta > 0 ? 1 : -1;
        return true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_items.Count == 0) return;
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        if (e.Key is Key.Left or Key.Right or Key.PageUp or Key.PageDown or Key.Home or Key.End or Key.Enter or Key.Apps or Key.Delete
            || shift && (e.Key == Key.F10 || e.Key == Key.System && e.SystemKey == Key.F10)) _motion.Interrupt();
        switch (e.Key)
        {
            case Key.Left: SelectedIndex--; break;
            case Key.Right: SelectedIndex++; break;
            case Key.PageUp: SelectedIndex -= 5; break;
            case Key.PageDown: SelectedIndex += 5; break;
            case Key.Home: SelectedIndex = 0; break;
            case Key.End: SelectedIndex = _items.Count - 1; break;
            case Key.Enter when SelectedItem != null: ItemActivated?.Invoke(SelectedItem); break;
            case Key.Apps when SelectedItem != null:
            case Key.F10 when shift && SelectedItem != null:
            case Key.System when e.SystemKey == Key.F10 && shift && SelectedItem != null:
                ItemMenuRequested?.Invoke(SelectedItem!, this);
                break;
            case Key.Delete when SelectedItem != null:
                DeleteRequested?.Invoke(SelectedItem);
                break;
            default: return;
        }
        e.Handled = true;
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        UpdateName();
    }

    // ---- screen readers ----

    /// <summary>Formats a capture for its name and caption. Set by the library screen.</summary>
    public Func<CaptureItem, string>? Describe { get; set; }

    private void UpdateName()
    {
        string name = SelectedItem is { } item && Describe != null
            ? Describe(item) + ", " + (SelectedIndex + 1) + " / " + _items.Count
            : "";
        AutomationProperties.SetName(this, name);
        TellReadersName(name);
    }

    void ICaptureCarousel.Activate(CaptureItem item) => ItemActivated?.Invoke(item);
}
