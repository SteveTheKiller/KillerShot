using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using KillerShot.Services;

namespace KillerShot.Editor;

/// <summary>The UI Automation tree screen readers use on Windows: the picture is a list of its marks,
/// and each mark can be selected, moved and resized.</summary>
public sealed partial class EditorCanvas
{
    protected override AutomationPeer OnCreateAutomationPeer() => new EditorCanvasAutomationPeer(this);

    partial void TellReadersRegion()
    {
        if (UIElementAutomationPeer.FromElement(this) is { } peer)
            peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    partial void TellReadersSelected(Annotation mark)
    {
        if (AutomationPeer.ListenerExists(AutomationEvents.SelectionItemPatternOnElementSelected)
            && UIElementAutomationPeer.FromElement(this) is EditorCanvasAutomationPeer peer)
            peer.RaiseSelected(mark);
    }

    partial void ResetReaderChildren() => UIElementAutomationPeer.FromElement(this)?.ResetChildrenCache();
}

/// <summary>The picture as a selection container of its marks.</summary>
internal sealed class EditorCanvasAutomationPeer(EditorCanvas owner) : FrameworkElementAutomationPeer(owner), ISelectionProvider
{
    private readonly ConditionalWeakTable<Annotation, AnnotationAutomationPeer> _peers = new();

    private EditorCanvas Canvas => (EditorCanvas)Owner;

    protected override string GetClassNameCore() => nameof(EditorCanvas);
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.List;
    protected override string GetNameCore()
    {
        if (Canvas.KeyboardRegionName is { } region) return region;
        string name = base.GetNameCore();
        return string.IsNullOrEmpty(name) ? LocaleManager.Loc("Str_Mark_List") : name;
    }

    protected override string GetHelpTextCore() => Canvas.RegionKeyboardHelp ?? base.GetHelpTextCore();
    protected override AutomationLiveSetting GetLiveSettingCore() => AutomationLiveSetting.Polite;

    public override object? GetPattern(PatternInterface pattern) =>
        pattern == PatternInterface.Selection ? this : base.GetPattern(pattern);

    internal AnnotationAutomationPeer PeerFor(Annotation mark) =>
        _peers.GetValue(mark, m => new AnnotationAutomationPeer(this, m));

    /// <summary>Keys a peer by the mark that replaced its old one, so automation keeps talking to
    /// the same element after a move or resize instead of a new peer for every change.</summary>
    internal void Follow(Annotation old, Annotation now, AnnotationAutomationPeer peer)
    {
        if (ReferenceEquals(old, now)) return;
        _peers.Remove(old);
        _peers.AddOrUpdate(now, peer);
    }

    protected override List<AutomationPeer> GetChildrenCore()
    {
        var children = base.GetChildrenCore() ?? [];
        if (Canvas.Document is { } doc)
            foreach (var mark in doc.State.Items) children.Add(PeerFor(mark));
        return children;
    }

    internal void RaiseSelected(Annotation mark)
    {
        ResetChildrenCache();
        PeerFor(mark).RaiseAutomationEvent(AutomationEvents.SelectionItemPatternOnElementSelected);
    }

    internal EditorCanvas Owned => Canvas;

    IRawElementProviderSimple[] ISelectionProvider.GetSelection() =>
        [.. Canvas.SelectedMarks.Select(s => ProviderFromPeer(PeerFor(s)))];
    bool ISelectionProvider.CanSelectMultiple => true;
    bool ISelectionProvider.IsSelectionRequired => false;
}

/// <summary>One mark: selectable, movable and resizable through automation.</summary>
internal sealed class AnnotationAutomationPeer(EditorCanvasAutomationPeer parent, Annotation mark)
    : AutomationPeer, ISelectionItemProvider, ITransformProvider
{
    private EditorCanvas Canvas => parent.Owned;
    // Marks are immutable; after a move or resize this peer follows the replacement.
    private Annotation _mark = mark;
    private Annotation Mark => _mark;

    protected override string GetNameCore() => EditorCanvas.Describe(Mark);
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ListItem;
    protected override string GetClassNameCore() => nameof(Annotation);
    protected override string GetAutomationIdCore() => "";
    protected override string GetAcceleratorKeyCore() => "";
    protected override string GetAccessKeyCore() => "";
    protected override string GetHelpTextCore() => "";
    protected override string GetItemStatusCore() => "";
    protected override string GetItemTypeCore() => "";
    protected override AutomationPeer? GetLabeledByCore() => null;
    protected override AutomationOrientation GetOrientationCore() => AutomationOrientation.None;
    protected override List<AutomationPeer>? GetChildrenCore() => null;
    protected override bool HasKeyboardFocusCore() => Canvas.IsKeyboardFocused && ReferenceEquals(Canvas.Selected, Mark);
    protected override bool IsContentElementCore() => true;
    protected override bool IsControlElementCore() => true;
    protected override bool IsEnabledCore() => true;
    protected override bool IsKeyboardFocusableCore() => true;
    protected override bool IsOffscreenCore() => !Canvas.IsVisible;
    protected override bool IsPasswordCore() => false;
    protected override bool IsRequiredForFormCore() => false;
    protected override void SetFocusCore() { Canvas.Focus(); Canvas.Select(Mark); }
    protected override Point GetClickablePointCore()
    {
        var r = GetBoundingRectangleCore();
        return new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
    }
    protected override Rect GetBoundingRectangleCore()
    {
        if (PresentationSource.FromVisual(Canvas) == null) return Rect.Empty;
        var v = Canvas.ViewBounds(Mark);
        return new Rect(Canvas.PointToScreen(v.TopLeft), Canvas.PointToScreen(v.BottomRight));
    }

    public override object? GetPattern(PatternInterface pattern) =>
        pattern is PatternInterface.SelectionItem or PatternInterface.Transform ? this : null;

    void ISelectionItemProvider.Select() => Canvas.Select(Mark);
    void ISelectionItemProvider.AddToSelection() { if (!Canvas.SelectedMarks.Any(m => ReferenceEquals(m, Mark))) Canvas.ToggleSelection(Mark); }
    void ISelectionItemProvider.RemoveFromSelection() { if (Canvas.SelectedMarks.Any(m => ReferenceEquals(m, Mark))) Canvas.ToggleSelection(Mark); }
    bool ISelectionItemProvider.IsSelected => Canvas.SelectedMarks.Any(m => ReferenceEquals(m, Mark));
    IRawElementProviderSimple ISelectionItemProvider.SelectionContainer => ProviderFromPeer(parent);

    bool ITransformProvider.CanMove => true;
    bool ITransformProvider.CanResize => Mark is not ShapeAnnotation { Kind: ShapeKind.Arrow or ShapeKind.Line };
    bool ITransformProvider.CanRotate => false;

    /// <summary>Moves the mark so the top left corner of its bounding rectangle is at (x, y) on
    /// the screen, the coordinates automation uses and this peer reports.</summary>
    void ITransformProvider.Move(double x, double y)
    {
        if (PresentationSource.FromVisual(Canvas) == null) return;
        var b = Mark.Bounds;
        var to = Canvas.ScreenToImage(new Point(x, y));
        Canvas.Select(Mark);
        Change(m => m.Offset(to - b.TopLeft));
    }

    private void Change(Func<Annotation, Annotation> change)
    {
        var old = Mark;
        _mark = Canvas.ChangeMark(old, change);
        parent.Follow(old, _mark, this);
    }

    /// <summary>Sizes the mark's bounding rectangle to (width, height) screen pixels, as reported.</summary>
    void ITransformProvider.Resize(double width, double height)
    {
        if (PresentationSource.FromVisual(Canvas) == null) return;
        double perPixel = Canvas.ScreenPixelsPerImagePixel;
        if (perPixel <= 0) return;
        var b = Mark.Bounds;
        Canvas.Select(Mark);
        Change(m => m.Resize(new Vector(width / perPixel - b.Width, height / perPixel - b.Height)));
    }

    void ITransformProvider.Rotate(double degrees) => throw new InvalidOperationException();
}
