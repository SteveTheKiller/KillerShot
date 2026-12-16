using System.Windows.Controls;

namespace KillerShot.Files;

/// <summary>
/// The Linux side of the Files view. The XAML translator drops the names of grid rows and columns,
/// so the details pane's preview column is found through the grid that holds it.
/// </summary>
public partial class FilesView
{
    private ColumnDefinition DetailsPreviewCol => DetailsPaneContent.ColumnDefinitions[2];
}
