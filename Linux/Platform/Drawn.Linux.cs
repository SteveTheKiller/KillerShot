using System.Windows.Input;
using KillerFamily.Compat;
using AvaloniaPeer = Avalonia.Automation.Peers.AutomationPeer;
using WpfPeer = System.Windows.Automation.Peers.FrameworkElementAutomationPeer;

namespace KillerShot.Linux;

/// <summary>
/// The Linux bases for KillerShot's own drawn controls. Each keeps the WPF names the shared files
/// override (OnRender, OnMouseLeftButtonDown and the rest) and feeds them from Avalonia's pointer
/// events, the way the kit's DrawnElement does for OnMouseDown. The kit's base has no per-button,
/// leave or lost-capture calls, and those are app needs, so they live here rather than in the kit.
/// The shared files pick FrameworkElement, Canvas or StackPanel on Windows and these on Linux.
/// </summary>
internal static class WpfMouse
{
    internal static MouseButton Which(Avalonia.Input.MouseButton button) => button switch
    {
        Avalonia.Input.MouseButton.Right => MouseButton.Right,
        Avalonia.Input.MouseButton.Middle => MouseButton.Middle,
        _ => MouseButton.Left,
    };

    internal static MouseButtonEventArgs Pressed(Avalonia.Controls.Control owner, PointerPressedEventArgs e) =>
        new(e, Which(e.GetCurrentPoint(owner).Properties.PointerUpdateKind.GetMouseButton()), e.ClickCount);

    internal static MouseButtonEventArgs Released(PointerReleasedEventArgs e) => new(e, Which(e.InitialPressMouseButton), 1);
}

/// <summary>Gives a drawn element the screen reader peers the shared files write in WPF's terms,
/// through the kit's bridge. Two levels, because one class cannot both override Avalonia's
/// OnCreateAutomationPeer and offer WPF's under the same name.</summary>
internal abstract class PeeredSurface : DrawnElement
{
    private protected abstract WpfPeer? WpfPeer();
    /// <summary>One of Avalonia's own peers, for an element with items in it, which the bridge cannot carry.</summary>
    private protected virtual AvaloniaPeer? NativePeer() => null;
    protected sealed override AvaloniaPeer OnCreateAutomationPeer() =>
        NativePeer() ?? (WpfPeer() is { } peer ? PeerBridge.For(this, peer) : base.OnCreateAutomationPeer());
}

/// <summary>A drawn element with WPF's per-button mouse calls: the base for CoverFlow and SceneStage.</summary>
internal class DrawnSurface : PeeredSurface
{
    private PointerEventArgs? _last;

    private protected override WpfPeer? WpfPeer() => OnCreateAutomationPeer() as WpfPeer;
    protected new virtual System.Windows.Automation.Peers.AutomationPeer? OnCreateAutomationPeer() => null;

    /// <summary>WPF's laid out size, before any layout scale, as ActualWidth and ActualHeight give it.</summary>
    protected Size RenderSize => new(ActualWidth, ActualHeight);

    protected virtual void OnMouseLeftButtonDown(MouseButtonEventArgs e) { }
    protected virtual void OnMouseLeftButtonUp(MouseButtonEventArgs e) { }
    protected virtual void OnMouseRightButtonDown(MouseButtonEventArgs e) { }
    protected virtual void OnMouseRightButtonUp(MouseButtonEventArgs e) { }
    protected virtual void OnMouseLeave(MouseEventArgs e) { }
    protected virtual void OnLostMouseCapture(MouseEventArgs e) { }

    /// <summary>The shared files take keyboard focus as a RoutedEventArgs, the type their event
    /// handlers use here; the kit's base hands over its own wrapper, so this passes it on as one.</summary>
    protected virtual void OnGotKeyboardFocus(RoutedEventArgs e) { }
    protected sealed override void OnGotKeyboardFocus(KillerFamily.Compat.KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        OnGotKeyboardFocus(new RoutedEventArgs());
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.ChangedButton == MouseButton.Left) OnMouseLeftButtonDown(e);
        else if (e.ChangedButton == MouseButton.Right) OnMouseRightButtonDown(e);
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.ChangedButton == MouseButton.Left) OnMouseLeftButtonUp(e);
        else if (e.ChangedButton == MouseButton.Right) OnMouseRightButtonUp(e);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e) { _last = e; base.OnPointerPressed(e); }
    protected override void OnPointerMoved(PointerEventArgs e) { _last = e; base.OnPointerMoved(e); }
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); OnMouseLeave(new MouseEventArgs(e)); }

    /// <summary>Avalonia's lost-capture event carries no pointer position, so the last pointer event
    /// stands in for it. The shared handlers only end their drag there.</summary>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_last != null) OnLostMouseCapture(new MouseEventArgs(_last));
    }
}

/// <summary>
/// Where a panel's OnRender draws. WPF draws a panel's OnRender over its background and under its
/// children, but Avalonia 12 seals Panel.Render. So the panel keeps one extra visual of its own, out
/// of Children (the panel's layout never sees it), stretched over the panel and drawn beneath the
/// children by its ZIndex, and that visual draws what OnRender draws.
/// </summary>
internal sealed class RenderSurface : Avalonia.Controls.Control
{
    private readonly Action<DrawingContext> _draw;

    internal RenderSurface(Action<DrawingContext> draw)
    {
        _draw = draw;
        IsHitTestVisible = false;
        ZIndex = int.MinValue;
    }

    public override void Render(Avalonia.Media.DrawingContext context) => _draw(context);

    /// <summary>Keeps the surface among the panel's visuals (a Children reset takes every visual
    /// with it) and lays it over the whole panel.</summary>
    internal void Keep(Avalonia.Collections.IAvaloniaList<Avalonia.Visual> visuals)
    {
        if (!visuals.Contains(this)) visuals.Add(this);
        Measure(Size.Infinity);
    }
}

/// <summary>A canvas that draws under its children and takes WPF's mouse calls: the editor's base.</summary>
public class DrawnCanvas : Avalonia.Controls.Canvas
{
    private PointerEventArgs? _last;
    private readonly RenderSurface _surface;

    protected DrawnCanvas()
    {
        _surface = new RenderSurface(dc => OnRender(dc));
        VisualChildren.Add(_surface);
    }

    /// <summary>Drawn over the background and under the children, as in WPF.</summary>
    protected virtual void OnRender(DrawingContext dc) { }
    /// <summary>Redraws what OnRender draws as well as the panel.</summary>
    public new void InvalidateVisual() { base.InvalidateVisual(); _surface.InvalidateVisual(); }
    protected override Size MeasureOverride(Size availableSize) { _surface.Keep(VisualChildren); return base.MeasureOverride(availableSize); }
    protected override Size ArrangeOverride(Size finalSize) { var size = base.ArrangeOverride(finalSize); _surface.Arrange(new Rect(finalSize)); return size; }
    protected Size RenderSize => Bounds.Size;
    protected double ActualWidth => Bounds.Width;
    protected double ActualHeight => Bounds.Height;

    protected virtual void OnMouseLeftButtonDown(MouseButtonEventArgs e) { }
    protected virtual void OnMouseLeftButtonUp(MouseButtonEventArgs e) { }
    protected virtual void OnMouseRightButtonDown(MouseButtonEventArgs e) { }
    protected virtual void OnMouseRightButtonUp(MouseButtonEventArgs e) { }
    protected virtual void OnMouseMove(MouseEventArgs e) { }
    protected virtual void OnMouseWheel(MouseWheelEventArgs e) { }
    protected virtual void OnMouseLeave(MouseEventArgs e) { }
    protected virtual void OnLostMouseCapture(MouseEventArgs e) { }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        _last = e;
        var args = WpfMouse.Pressed(this, e);
        if (args.ChangedButton == MouseButton.Left) OnMouseLeftButtonDown(args);
        else if (args.ChangedButton == MouseButton.Right) OnMouseRightButtonDown(args);
        base.OnPointerPressed(e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        var args = WpfMouse.Released(e);
        if (args.ChangedButton == MouseButton.Left) OnMouseLeftButtonUp(args);
        else if (args.ChangedButton == MouseButton.Right) OnMouseRightButtonUp(args);
        base.OnPointerReleased(e);
    }

    protected override void OnPointerMoved(PointerEventArgs e) { _last = e; OnMouseMove(new MouseEventArgs(e)); base.OnPointerMoved(e); }
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e) { Keyboard.Modifiers = e.KeyModifiers; OnMouseWheel(new MouseWheelEventArgs(e)); base.OnPointerWheelChanged(e); }
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); OnMouseLeave(new MouseEventArgs(e)); }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_last != null) OnLostMouseCapture(new MouseEventArgs(_last));
    }
}

/// <summary>A stack panel with WPF-style peers, through the kit's bridge.</summary>
internal abstract class PeeredStackPanel : Avalonia.Controls.StackPanel
{
    private protected abstract WpfPeer? WpfPeer();
    protected sealed override AvaloniaPeer OnCreateAutomationPeer() => WpfPeer() switch
    {
        null => base.OnCreateAutomationPeer(),
        { } peer when peer is IInvokeProvider action => new Invokable(this, peer, action),
        { } peer => PeerBridge.For(this, peer),
    };

    /// <summary>The kit's bridge with the peer's action, which the bridge leaves out.</summary>
    private sealed class Invokable(Avalonia.Controls.Control owner, WpfPeer peer, IInvokeProvider action) : PeerBridge(owner, peer), IInvokeProvider
    {
        public void Invoke() => action.Invoke();
    }
}

/// <summary>A stack panel that draws under its children: the collection header's base.</summary>
internal class DrawnStackPanel : PeeredStackPanel
{
    private readonly RenderSurface _surface;

    protected DrawnStackPanel()
    {
        _surface = new RenderSurface(dc => OnRender(dc));
        VisualChildren.Add(_surface);
    }

    private protected override WpfPeer? WpfPeer() => OnCreateAutomationPeer() as WpfPeer;
    protected new virtual System.Windows.Automation.Peers.AutomationPeer? OnCreateAutomationPeer() => null;

    /// <summary>Drawn over the background and under the children, as in WPF.</summary>
    protected virtual void OnRender(DrawingContext dc) { }
    /// <summary>Redraws what OnRender draws as well as the panel.</summary>
    public new void InvalidateVisual() { base.InvalidateVisual(); _surface.InvalidateVisual(); }
    protected override Size MeasureOverride(Size availableSize) { _surface.Keep(VisualChildren); return base.MeasureOverride(availableSize); }
    protected override Size ArrangeOverride(Size finalSize) { var size = base.ArrangeOverride(finalSize); _surface.Arrange(new Rect(finalSize)); return size; }
    protected double ActualWidth => Bounds.Width;
    protected double ActualHeight => Bounds.Height;
}
