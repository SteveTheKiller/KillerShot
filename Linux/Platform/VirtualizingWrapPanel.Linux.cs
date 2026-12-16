using System.Collections.Specialized;
using Avalonia.Layout;
using AvControl = Avalonia.Controls.Control;

namespace KillerShot.Controls;

/// <summary>
/// The Files view's wrap panel on Linux: items of one fixed size flow along lines and wrap, and only
/// the lines the scroller shows (plus one either side) have containers. Avalonia's virtualizing
/// panels report their whole extent as their size and let the ScrollViewer move them, so this one
/// sizes itself to every line and realizes the items inside its effective viewport. Orientation is
/// WPF's: Horizontal fills rows and scrolls down, Vertical fills columns and scrolls across.
/// </summary>
public sealed class VirtualizingWrapPanel : VirtualizingPanel
{
    public static readonly StyledProperty<double> ItemWidthProperty =
        AvaloniaProperty.Register<VirtualizingWrapPanel, double>(nameof(ItemWidth), 100);
    public static readonly StyledProperty<double> ItemHeightProperty =
        AvaloniaProperty.Register<VirtualizingWrapPanel, double>(nameof(ItemHeight), 100);
    public static readonly StyledProperty<Orientation> OrientationProperty =
        AvaloniaProperty.Register<VirtualizingWrapPanel, Orientation>(nameof(Orientation), Orientation.Horizontal);

    static VirtualizingWrapPanel() => AffectsMeasure<VirtualizingWrapPanel>(ItemWidthProperty, ItemHeightProperty, OrientationProperty);

    public double ItemWidth { get => GetValue(ItemWidthProperty); set => SetValue(ItemWidthProperty, value); }
    public double ItemHeight { get => GetValue(ItemHeightProperty); set => SetValue(ItemHeightProperty, value); }
    public Orientation Orientation { get => GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }

    private readonly Dictionary<int, AvControl> _realized = [];
    private Rect _viewport;
    private int _perLine = 1;
    private int _keep = -1;   // an index ScrollIntoView asked for, kept until it has been laid out

    public VirtualizingWrapPanel() => EffectiveViewportChanged += (_, e) =>
    {
        if (e.EffectiveViewport == _viewport) return;
        _viewport = e.EffectiveViewport;
        InvalidateMeasure();
    };

    private bool Rows => Orientation == Orientation.Horizontal;
    private double Width1 => ItemWidth is > 0 and < double.PositiveInfinity ? ItemWidth : 100;
    private double Height1 => ItemHeight is > 0 and < double.PositiveInfinity ? ItemHeight : 100;
    /// <summary>An item's size along the lines and across them.</summary>
    private double Along => Rows ? Width1 : Height1;
    private double Across => Rows ? Height1 : Width1;

    protected override Size MeasureOverride(Size availableSize)
    {
        int count = Items.Count;
        double room = Rows ? availableSize.Width : availableSize.Height;
        if (double.IsInfinity(room)) room = Rows ? _viewport.Width : _viewport.Height;
        _perLine = room > 0 && !double.IsInfinity(room) ? Math.Max(1, (int)Math.Floor(room / Along)) : Math.Max(1, count);
        int lines = (count + _perLine - 1) / _perLine;

        // The lines the viewport crosses, and one more either side so a scroll step finds them ready.
        double from = Rows ? _viewport.Top : _viewport.Left, to = Rows ? _viewport.Bottom : _viewport.Right;
        int firstLine = 0, lastLine = -1;
        if (_viewport.Width > 0 && _viewport.Height > 0)
        {
            firstLine = Math.Max(0, (int)Math.Floor(from / Across) - 1);
            lastLine = Math.Min(lines - 1, (int)Math.Floor(to / Across) + 1);
        }
        int first = firstLine * _perLine, last = Math.Min(count - 1, (lastLine + 1) * _perLine - 1);

        foreach (var (index, container) in _realized.ToArray())
        {
            if (index >= first && index <= last || index == _keep || container.IsKeyboardFocusWithin) continue;
            Recycle(index, container);
        }
        for (int i = first; i <= last; i++) Realize(i);
        if (_keep >= 0 && _keep < count) Realize(_keep);

        var slot = new Size(Width1, Height1);
        foreach (var container in _realized.Values) container.Measure(slot);

        double alongExtent = Math.Min(count, _perLine) * Along, acrossExtent = lines * Across;
        if (Rows && !double.IsInfinity(availableSize.Width)) alongExtent = Math.Max(alongExtent, availableSize.Width);
        if (!Rows && !double.IsInfinity(availableSize.Height)) alongExtent = Math.Max(alongExtent, availableSize.Height);
        return Rows ? new Size(alongExtent, acrossExtent) : new Size(acrossExtent, alongExtent);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var (index, container) in _realized) container.Arrange(Slot(index));
        if (_keep >= 0 && _realized.ContainsKey(_keep)) _keep = -1;
        return finalSize;
    }

    /// <summary>Where an item sits: along its line, then line by line.</summary>
    private Rect Slot(int index)
    {
        int line = index / _perLine, at = index % _perLine;
        return Rows ? new Rect(at * Width1, line * Height1, Width1, Height1) : new Rect(line * Width1, at * Height1, Width1, Height1);
    }

    private AvControl? Realize(int index)
    {
        if (_realized.TryGetValue(index, out var existing)) return existing;
        if (ItemContainerGenerator is not { } generator || index < 0 || index >= Items.Count) return null;
        object? item = Items[index];
        AvControl container = generator.NeedsContainer(item, index, out object? recycleKey)
            ? generator.CreateContainer(item, index, recycleKey)
            : (AvControl)item!;
        generator.PrepareItemContainer(container, item, index);
        AddInternalChild(container);
        generator.ItemContainerPrepared(container, item, index);
        _realized[index] = container;
        return container;
    }

    private void Recycle(int index, AvControl container)
    {
        _realized.Remove(index);
        if (!ReferenceEquals(container, Items.ElementAtOrDefault(index))) ItemContainerGenerator?.ClearItemContainer(container);
        RemoveInternalChild(container);
    }

    /// <summary>The items changed: every container is dropped and the next layout makes the ones it needs.</summary>
    protected override void OnItemsChanged(IReadOnlyList<object?> items, NotifyCollectionChangedEventArgs e)
    {
        base.OnItemsChanged(items, e);
        foreach (var (index, container) in _realized.ToArray())
        {
            _realized.Remove(index);
            ItemContainerGenerator?.ClearItemContainer(container);
            RemoveInternalChild(container);
        }
        _keep = -1;
        InvalidateMeasure();
    }

    protected override AvControl? ContainerFromIndex(int index) => _realized.GetValueOrDefault(index);

    protected override int IndexFromContainer(AvControl container)
    {
        foreach (var (index, realized) in _realized) if (ReferenceEquals(realized, container)) return index;
        return -1;
    }

    protected override IEnumerable<AvControl>? GetRealizedContainers() => _realized.Values;

    /// <summary>Scrolls an item's slot into view and gives its container, made now if need be.</summary>
    protected override AvControl? ScrollIntoView(int index)
    {
        if (index < 0 || index >= Items.Count) return null;
        _keep = index;
        InvalidateMeasure();
        UpdateLayout();
        this.BringIntoView(Slot(index));
        UpdateLayout();
        return ContainerFromIndex(index);
    }

    /// <summary>Arrow keys step along a line or across to the next, Page Up and Page Down jump a
    /// viewport's worth of lines, and Home and End go to either end.</summary>
    protected override IInputElement? GetControl(NavigationDirection direction, IInputElement? from, bool wrap)
    {
        int count = Items.Count;
        if (count == 0) return null;
        int at = from is AvControl control ? IndexFromContainer(control) : -1;
        int page = Math.Max(1, (int)Math.Floor((Rows ? _viewport.Height : _viewport.Width) / Across)) * _perLine;
        int step = direction switch
        {
            NavigationDirection.Left => Rows ? -1 : -_perLine,
            NavigationDirection.Right => Rows ? 1 : _perLine,
            NavigationDirection.Up => Rows ? -_perLine : -1,
            NavigationDirection.Down => Rows ? _perLine : 1,
            NavigationDirection.Previous => -1,
            NavigationDirection.Next => 1,
            NavigationDirection.PageUp => -page,
            NavigationDirection.PageDown => page,
            _ => 0,
        };
        int to = direction switch
        {
            NavigationDirection.First => 0,
            NavigationDirection.Last => count - 1,
            _ when at < 0 => 0,
            _ => at + step,
        };
        if (to < 0 || to >= count)
        {
            if (!wrap) to = Math.Clamp(to, 0, count - 1);
            else to = (to % count + count) % count;
        }
        return ScrollIntoView(to);
    }
}
