using System.Globalization;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using KillerShot.Services;

namespace KillerShot.Controls;

/// <summary>
/// A picture drawn inside a control, with no control of its own, as screen readers see it. The kit's
/// peer bridge carries no children, so these are Avalonia's own peers.
/// </summary>
internal abstract class DrawnItemPeer(ControlAutomationPeer list) : UnrealizedElementAutomationPeer
{
    protected Avalonia.Controls.Control Owner => list.Owner;

    protected override AutomationPeer GetParentCore() => list;
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ListItem;
    protected override string? GetAutomationIdCore() => null;
    protected override string? GetAcceleratorKeyCore() => null;
    protected override string? GetAccessKeyCore() => null;
    protected override AutomationPeer? GetLabeledByCore() => null;
    protected override bool IsEnabledCore() => Owner.IsEffectivelyEnabled;
    protected override bool IsKeyboardFocusableCore() => true;
    protected override bool IsContentElementCore() => true;
    protected override bool IsControlElementCore() => true;

    /// <summary>What the item is called now.</summary>
    protected abstract string Describe();
    private string? _read;
    protected sealed override string GetNameCore() => _read = Describe();

    /// <summary>Screen readers keep a name once they have read it, so a changed one has to be raised.</summary>
    internal void RefreshName()
    {
        if (_read is not { } was || Describe() is not { } now || was == now) return;
        _read = now;
        RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, was, now);
    }

    /// <summary>Tells screen readers this item is now selected, or no longer is.</summary>
    internal void RaiseSelected(bool now) =>
        RaisePropertyChangedEvent(SelectionItemPatternIdentifiers.IsSelectedProperty, !now, now);
}

/// <summary>The Linux side of Controls/CarouselAutomation.cs: a carousel as a list of captures with
/// one selected, so screen readers can go through the captures, read and change the selection and
/// open one.</summary>
internal sealed class CarouselPeer(Avalonia.Controls.Control owner, string className) : ControlAutomationPeer(owner), ISelectionProvider
{
    // By capture id, so a reader keeps talking to the same element when the library is read again.
    private readonly Dictionary<long, CarouselItemPeer> _peers = [];
    private readonly Dictionary<long, int> _places = [];
    private IReadOnlyList<CaptureItem>? _placed;
    private CarouselItemPeer? _selected;

    internal ICaptureCarousel Carousel => (ICaptureCarousel)Owner;

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.List;
    protected override string GetClassNameCore() => className;
    protected override bool IsKeyboardFocusableCore() => true;

    /// <summary>Where a capture stands in the carousel, or -1 when it has left it.</summary>
    internal int PlaceOf(long id)
    {
        if (!ReferenceEquals(_placed, Carousel.Items))
        {
            _placed = Carousel.Items;
            _places.Clear();
            for (int i = 0; i < _placed.Count; i++) _places[_placed[i].Id] = i;
            foreach (long gone in _peers.Keys.Where(known => !_places.ContainsKey(known)).ToArray()) _peers.Remove(gone);
        }
        return _places.GetValueOrDefault(id, -1);
    }

    private CarouselItemPeer PeerFor(CaptureItem item) =>
        _peers.TryGetValue(item.Id, out var known) ? known : _peers[item.Id] = new CarouselItemPeer(this, item.Id);

    private CarouselItemPeer? Selected
    {
        get
        {
            var items = Carousel.Items;
            int index = Carousel.SelectedIndex;
            return index >= 0 && index < items.Count ? PeerFor(items[index]) : null;
        }
    }

    protected override IReadOnlyList<AutomationPeer> GetChildrenCore() => [.. Carousel.Items.Select(PeerFor)];

    /// <summary>Called when the captures or the selection change, by keys, wheel, click or a reader.</summary>
    internal void Refresh()
    {
        if (!ReferenceEquals(_placed, Carousel.Items))
        {
            PlaceOf(0);
            InvalidateChildren();
            foreach (var item in _peers.Values.ToArray()) item.RefreshName();
        }
        var now = Selected;
        if (ReferenceEquals(now, _selected)) return;
        _selected?.RaiseSelected(false);
        _selected = now;
        now?.RaiseSelected(true);
    }

    IReadOnlyList<AutomationPeer> ISelectionProvider.GetSelection() => Selected is { } item ? [item] : [];
    bool ISelectionProvider.CanSelectMultiple => false;
    bool ISelectionProvider.IsSelectionRequired => true;
}

/// <summary>One capture in a carousel. Only the front one is on screen; selecting another brings it there.</summary>
internal sealed class CarouselItemPeer(CarouselPeer list, long id)
    : DrawnItemPeer(list), ISelectionItemProvider, IInvokeProvider
{
    private int Place => list.PlaceOf(id);
    private bool Front => Place >= 0 && Place == list.Carousel.SelectedIndex;

    protected override string Describe()
    {
        int place = Place;
        if (place < 0) return "";
        var items = list.Carousel.Items;
        var item = items[place];
        return (list.Carousel.Describe?.Invoke(item) ?? item.Window ?? id.ToString(CultureInfo.InvariantCulture))
            + ", " + (place + 1).ToString(CultureInfo.CurrentCulture) + " / " + items.Count.ToString(CultureInfo.CurrentCulture);
    }
    protected override string GetClassNameCore() => nameof(CaptureItem);
    protected override string GetAutomationIdCore() => "capture-" + id.ToString(CultureInfo.InvariantCulture);
    protected override bool HasKeyboardFocusCore() => Front && Owner.IsFocused;
    protected override bool IsOffscreenCore() => !Front;
    protected override Avalonia.Rect GetBoundingRectangleCore() => Front ? list.GetBoundingRectangle() : default;
    protected override void BringIntoViewCore() => Select();
    protected override void SetFocusCore() { Owner.Focus(); Select(); }

    public void Select() { if (Place is >= 0 and int place) list.Carousel.SelectedIndex = place; }
    public void AddToSelection() => Select();
    public void RemoveFromSelection() { }
    public bool IsSelected => Front;
    public ISelectionProvider SelectionContainer => list;

    public void Invoke()
    {
        int place = Place;
        if (place < 0) return;
        Select();
        list.Carousel.Activate(list.Carousel.Items[place]);
    }
}
