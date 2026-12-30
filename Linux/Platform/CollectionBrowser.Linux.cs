using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls.Templates;
using Avalonia.Styling;
using Avalonia.VisualTree;
using KillerShot.Controls;
using AvBorder = Avalonia.Controls.Border;
using AvControl = Avalonia.Controls.Control;
using AvListBoxItem = Avalonia.Controls.ListBoxItem;
using AvToolTip = Avalonia.Controls.ToolTip;

namespace KillerShot.Shell;

// The collection list's look on Linux. Windows parses its templates and triggers from XAML at run time
// (Shell/CollectionBrowser.Windows.cs); Avalonia has no run-time XAML reader in a native build, so the
// same rows, hover, grain, selection and drop fill are built here in code.
internal sealed partial class CollectionBrowser
{
    /// <summary>Avalonia finds a control's template by its own type, so without this the list has no
    /// template, makes no rows and the sidebar stays empty. It is a ListBox in every way that shows.</summary>
    protected override Type StyleKeyOverride => typeof(Avalonia.Controls.ListBox);

    private void ApplyLook()
    {
        // The gutters: pile photos reach a few pixels past their card and stay whole, as on Windows.
        Padding = new Thickness(8, 5, 8, 0);
        Avalonia.Controls.ScrollViewer.SetHorizontalScrollBarVisibility(this, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
        ItemTemplate = new FuncDataTemplate<CollectionChoice>((_, _) => new CollectionPreview());
        UseRowStyle(this);
    }

    /// <summary>Gives a list the sidebar's rows. The scenes use it too.</summary>
    internal static void UseRowStyle(Avalonia.Controls.ItemsControl list) => list.Styles.Add(RowStyle());

    /// <summary>The sidebar's rows: hover, grain and the selection fill.</summary>
    private static Style RowStyle()
    {
        var style = new Avalonia.Styling.Style(x => x.OfType<AvListBoxItem>());
        style.Setters.Add(new Setter(AvListBoxItem.HorizontalContentAlignmentProperty, Avalonia.Layout.HorizontalAlignment.Stretch));
        style.Setters.Add(new Setter(AvListBoxItem.PaddingProperty, new Thickness(5)));
        style.Setters.Add(new Setter(AvListBoxItem.MarginProperty, new Thickness(0, 2)));
        style.Setters.Add(new Setter(AvListBoxItem.CursorProperty, new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand)));
        style.Setters.Add(new Setter(AvListBoxItem.TemplateProperty, new FuncControlTemplate<AvListBoxItem>(BuildRow)));
        return style;
    }

    private static AvControl BuildRow(AvListBoxItem item, INameScope scope)
    {
        var row = new AvBorder { Background = Avalonia.Media.Brushes.Transparent };
        row.SetResourceReference(AvBorder.CornerRadiusProperty, "ControlCornerRadius");
        // Grain over the hover fill, under the row's content, as on menu rows and card tiles.
        var grain = new AvBorder { IsHitTestVisible = false, IsVisible = false };
        grain.SetResourceReference(AvBorder.CornerRadiusProperty, "ControlCornerRadius");
        grain.SetResourceReference(AvBorder.BackgroundProperty, "GrainTileBrush");
        grain.SetResourceReference(OpacityProperty, "GrainOpacity");
        // Avalonia's own style lays its blue over a selected row through this part, so it has a background of its own.
        var content = new Avalonia.Controls.Presenters.ContentPresenter { Name = "PART_ContentPresenter", Background = Avalonia.Media.Brushes.Transparent };
        content.Bind(Avalonia.Controls.Presenters.ContentPresenter.ContentProperty, item.GetObservable(AvListBoxItem.ContentProperty));
        content.Bind(Avalonia.Controls.Presenters.ContentPresenter.ContentTemplateProperty, item.GetObservable(AvListBoxItem.ContentTemplateProperty));
        content.Bind(Avalonia.Controls.Presenters.ContentPresenter.PaddingProperty, item.GetObservable(AvListBoxItem.PaddingProperty));
        content.Bind(Avalonia.Controls.Presenters.ContentPresenter.HorizontalContentAlignmentProperty, item.GetObservable(AvListBoxItem.HorizontalContentAlignmentProperty));
        scope.Register(content.Name, content);

        string? fill = null;
        void Paint()
        {
            bool selected = item.IsSelected;
            string? want = selected ? "SelectionBg" : item.IsPointerOver || DropHighlight.GetIsActive(item) ? "RowHoverBrush" : null;
            grain.IsVisible = item.IsPointerOver;
            item.SetResourceReference(Avalonia.Controls.Primitives.TemplatedControl.ForegroundProperty, selected ? "SelectionFg" : "TextBrush");
            if (want == fill) return;
            fill = want;
            if (want == null) row.Background = Avalonia.Media.Brushes.Transparent;
            else row.SetResourceReference(AvBorder.BackgroundProperty, want);
        }
        item.PropertyChanged += (_, e) =>
        {
            if (e.Property == AvListBoxItem.IsSelectedProperty || e.Property == IsPointerOverProperty || e.Property == DropHighlight.IsActiveProperty) Paint();
            else if (e.Property == DataContextProperty) NameRow(item);
        };
        Paint();
        NameRow(item);
        return new Avalonia.Controls.Grid { Children = { row, grain, content } };
    }

    /// <summary>Screen readers hear the collection's name and count, as the Windows row's binding gives them.</summary>
    private static void NameRow(AvListBoxItem item)
    {
        if (item.DataContext is CollectionChoice choice) AutomationProperties.SetName(item, choice.AccessibleName);
    }

    /// <summary>The pointer stays on the tile while its card is open, so the tile's tooltip would
    /// open again on top of the card's header. Tooltips under the row stay off until the card closes.</summary>
    private static void HoldToolTips(AvListBoxItem row, ContextMenu menu)
    {
        var held = new List<AvControl>();
        foreach (var control in row.GetSelfAndVisualDescendants().OfType<AvControl>())
        {
            if (AvToolTip.GetTip(control) == null || !AvToolTip.GetServiceEnabled(control)) continue;
            AvToolTip.SetIsOpen(control, false);
            AvToolTip.SetServiceEnabled(control, false);
            held.Add(control);
        }
        if (held.Count == 0) return;
        void Release(object sender, RoutedEventArgs e)
        {
            menu.Closed -= Release;
            foreach (var control in held) control.ClearValue(AvToolTip.ServiceEnabledProperty);
        }
        menu.Closed += Release;
    }
}

public sealed partial class CollectionPreview
{
    private AvBorder? _wash;
    private AvListBoxItem? _row;

    /// <summary>The pile's name card: the background ring, and the selection wash inside it when
    /// the row is selected. Windows does this with data triggers.</summary>
    private void StyleLabel(AvBorder selectionWash)
    {
        _wash = selectionWash;
        AttachedToVisualTree += (_, _) =>
        {
            _row = this.FindAncestorOfType<AvListBoxItem>();
            if (_row != null) _row.PropertyChanged += RowChanged;
            PaintLabel();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            if (_row != null) _row.PropertyChanged -= RowChanged;
            _row = null;
        };
        DataContextChanged += (_, _) => PaintLabel();
    }

    private void RowChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == AvListBoxItem.IsSelectedProperty) PaintLabel();
    }

    private void PaintLabel()
    {
        _stroke.Picked = _row?.IsSelected == true;
        bool pile = DataContext is CollectionChoice { Style: "pile" }, card = pile && !_stroke.On;   // a stroke needs no card
        if (card) _label.SetResourceReference(AvBorder.BackgroundProperty, "BackgroundBrush");
        else _label.Background = null;
        // A 1px ring of the background around the selection wash; the text keeps its room inside the
        // wash (Refresh pads the captions).
        _label.Padding = pile ? new Thickness(1) : default;
        if (_wash == null) return;
        if (card && _row?.IsSelected == true) _wash.SetResourceReference(AvBorder.BackgroundProperty, "SelectionBg");
        else _wash.Background = null;
    }

    private void SetTip(string text) => AvToolTip.SetTip(this, text);

    /// <summary>Has the row read its new name out, after a language change.</summary>
    private static void RenameRow(AvListBoxItem row, CollectionChoice choice) => AutomationProperties.SetName(row, choice.AccessibleName);

    private static void TipFromResource(AvControl button, string key) => button.SetResourceReference(AvToolTip.TipProperty, key);

    private static void TurnAboutCenter(AvBorder frame, double angle)
    {
        frame.RenderTransformOrigin = RelativePoint.Center;
        frame.RenderTransform = new Avalonia.Media.RotateTransform(angle);
    }
}
