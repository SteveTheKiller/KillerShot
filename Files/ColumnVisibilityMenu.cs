using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace KillerShot.Files;

public partial class FilesView
{
    private void DetailsHeader_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (DetailsHeader.ContextMenu is not { } menu) return;
        menu.PlacementTarget = e.OriginalSource as FrameworkElement ?? DetailsHeader;
        menu.Items.Clear();
        foreach (var (key, get, set) in new (string, Func<bool>, Action<bool>)[]
        {
            ("Str_Col_Size", () => ViewState.SizeVisible, value => ViewState.SizeVisible = value),
            ("Str_Col_Modified", () => ViewState.ModifiedVisible, value => ViewState.ModifiedVisible = value),
            ("Str_Col_Type", () => ViewState.TypeVisible, value => ViewState.TypeVisible = value),
            ("Str_Col_Created", () => ViewState.CreatedVisible, value => ViewState.CreatedVisible = value)
        })
        {
            var item = new MenuItem { IsCheckable = true, IsChecked = get() };
            item.SetResourceReference(HeaderedItemsControl.HeaderProperty, key);
            item.Checked += (_, _) => set(true);
            item.Unchecked += (_, _) => set(false);
            menu.Items.Add(item);
        }
    }
    private int _resizeColumn;
    private double _resizeStartX, _resizeStartWidth;
    private void ColGrip_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement grip || !int.TryParse(Convert.ToString(grip.Tag), out int column)) return;
        if (e.ClickCount == 2) ViewState.SetColumnWidth(column, ResultsViewState.DefaultColumnWidth(column));
        else
        {
            _resizeColumn = column;
            _resizeStartX = e.GetPosition(this).X;
            _resizeStartWidth = ViewState.GetColumnWidth(column);
            grip.CaptureMouse();
        }
        e.Handled = true;
    }
    private void ColGrip_MouseMove(object sender, MouseEventArgs e)
    {
        if (_resizeColumn == 0 || sender is not FrameworkElement { IsMouseCaptured: true }) return;
        // Saved once when the drag ends, not on every mouse move.
        ViewState.SetColumnWidth(_resizeColumn, _resizeStartWidth + e.GetPosition(this).X - _resizeStartX, false);
        e.Handled = true;
    }
    private void ColGrip_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_resizeColumn != 0) ViewState.CommitColumnWidth(_resizeColumn);
        _resizeColumn = 0;
        if (sender is FrameworkElement grip) grip.ReleaseMouseCapture();
        e.Handled = true;
    }
    private void Header_Click(object sender, RoutedEventArgs e)
    {
        int column = Grid.GetColumn((UIElement)sender);
        SetSort(column, Navigation.SortIndex == column ? !Navigation.SortAsc : true);
    }
}
