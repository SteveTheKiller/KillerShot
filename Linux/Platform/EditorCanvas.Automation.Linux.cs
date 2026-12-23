using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using KillerShot.Controls;
using KillerShot.Services;

namespace KillerShot.Editor;

/// <summary>The Linux side of Editor/EditorCanvas.Automation.cs: the picture is a list of its marks,
/// and each mark can be read and selected. Avalonia has no move or resize for screen readers to
/// call, so those stay on the keyboard.</summary>
public sealed partial class EditorCanvas
{
    private EditorCanvasPeer? Readers => ControlAutomationPeer.FromElement(this) as EditorCanvasPeer;

    protected override AutomationPeer OnCreateAutomationPeer() => new EditorCanvasPeer(this);

    partial void TellReadersRegion()
    {
        Readers?.RefreshName();
        KillerFamily.Accessibility.ScreenReader.Say(this);   // Avalonia only passes the new name on
    }
    partial void ResetReaderChildren() => Readers?.Refresh();
}

/// <summary>The picture as a selection container of its marks.</summary>
internal sealed class EditorCanvasPeer : ControlAutomationPeer, ISelectionProvider
{
    private List<MarkPeer> _marks = [];
    private string? _name;

    internal EditorCanvasPeer(EditorCanvas owner) : base(owner)
    {
        Match();
        owner.SelectionChanged += TellSelection;
    }

    internal EditorCanvas Canvas => (EditorCanvas)Owner;

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.List;
    protected override string GetClassNameCore() => nameof(EditorCanvas);
    protected override string GetHelpTextCore() => Canvas.RegionKeyboardHelp ?? base.GetHelpTextCore() ?? "";
    protected override AutomationLiveSetting GetLiveSettingCore() => AutomationLiveSetting.Polite;
    protected override string GetNameCore()
    {
        if (Canvas.KeyboardRegionName is { } region) return _name = region;
        string? name = base.GetNameCore();
        return _name = string.IsNullOrEmpty(name) ? LocaleManager.Loc("Str_Mark_List") : name;
    }

    /// <summary>Reads out the crop or text region as the keyboard moves it.</summary>
    internal void RefreshName()
    {
        string? was = _name;
        string now = GetNameCore();
        if (was != now) RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, was, now);
    }

    protected override IReadOnlyList<AutomationPeer> GetChildrenCore() => [.. base.GetChildrenCore() ?? [], .. _marks];

    /// <summary>Called when the picture or its marks change.</summary>
    internal void Refresh()
    {
        if (Match()) InvalidateChildren();
        foreach (var mark in _marks) mark.RefreshName();
        // The canvas puts a changed mark back in the selection only after this call.
        Avalonia.Threading.Dispatcher.UIThread.Post(TellSelection);
    }

    /// <summary>Pairs the marks with their peers and returns whether the list itself changed. Marks are
    /// immutable, so a moved or resized one is a new record in the old one's place; its peer follows it
    /// there, and a reader keeps talking to the same element.</summary>
    private bool Match()
    {
        var items = Canvas.Document?.State.Items ?? [];
        var left = new List<MarkPeer>(_marks);
        var next = new MarkPeer?[items.Count];
        for (int i = 0; i < items.Count; i++)
        {
            int at = left.FindIndex(p => ReferenceEquals(p.Mark, items[i]));
            if (at < 0) continue;
            next[i] = left[at];
            left.RemoveAt(at);
        }
        for (int i = 0; i < items.Count; i++)
        {
            if (next[i] != null) continue;
            if (items.Count == _marks.Count && left.Remove(_marks[i])) (next[i] = _marks[i]).Mark = items[i];
            else next[i] = new MarkPeer(this, items[i]);
        }
        var now = next.Select(p => p!).ToList();
        bool changed = !now.SequenceEqual(_marks);
        _marks = now;
        return changed;
    }

    private void TellSelection()
    {
        foreach (var mark in _marks) mark.TellSelection();
    }

    IReadOnlyList<AutomationPeer> ISelectionProvider.GetSelection() => [.. _marks.Where(m => m.IsSelected)];
    bool ISelectionProvider.CanSelectMultiple => true;
    bool ISelectionProvider.IsSelectionRequired => false;
}

/// <summary>One mark on the picture.</summary>
internal sealed class MarkPeer(EditorCanvasPeer list, Annotation mark) : DrawnItemPeer(list), ISelectionItemProvider
{
    private bool _toldSelected;

    internal Annotation Mark { get; set; } = mark;
    private EditorCanvas Canvas => list.Canvas;

    protected override string Describe() => EditorCanvas.Describe(Mark);
    protected override string GetClassNameCore() => nameof(Annotation);
    protected override bool HasKeyboardFocusCore() => Canvas.IsFocused && ReferenceEquals(Canvas.Selected, Mark);
    protected override bool IsOffscreenCore() => !Canvas.IsEffectivelyVisible;
    protected override void SetFocusCore() { Canvas.Focus(); Select(); }
    protected override Avalonia.Rect GetBoundingRectangleCore() =>
        Avalonia.Controls.TopLevel.GetTopLevel(Canvas) is { } top && Avalonia.VisualExtensions.TransformToVisual(Canvas, top) is { } toWindow
            ? Canvas.ViewBounds(Mark).TransformToAABB(toWindow) : default;

    internal void TellSelection()
    {
        if (IsSelected == _toldSelected) return;
        _toldSelected = IsSelected;
        RaiseSelected(_toldSelected);
    }

    public bool IsSelected => Canvas.SelectedMarks.Any(m => ReferenceEquals(m, Mark));
    public ISelectionProvider SelectionContainer => list;
    public void Select() => Canvas.Select(Mark);
    public void AddToSelection() { if (!IsSelected) Canvas.ToggleSelection(Mark); }
    public void RemoveFromSelection() { if (IsSelected) Canvas.ToggleSelection(Mark); }
}
