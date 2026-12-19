using System.Windows.Controls;

namespace KillerShot.Files;

/// <summary>
/// The Linux side of the Files view. The XAML translator drops the names of grid rows and columns,
/// so the details pane's preview column is found through the grid that holds it.
/// </summary>
public partial class FilesView
{
    private ColumnDefinition DetailsPreviewCol => DetailsPaneContent.ColumnDefinitions[2];

    /// <summary>
    /// WPF gives the keyboard back to the list when the row holding it is rebuilt, as after a paste.
    /// Avalonia leaves it nowhere, and the file keys stop until the next click, so the list takes it here.
    /// </summary>
    protected override void OnInitialized()
    {
        base.OnInitialized();
        ResultsList.ContainerClearing += (_, e) =>
        {
            if (!e.Container.IsKeyboardFocusWithin) return;
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (ResultsList.IsEffectivelyVisible && Avalonia.Controls.TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is null)
                    ResultsList.Focus();
            });
        };
    }
}
