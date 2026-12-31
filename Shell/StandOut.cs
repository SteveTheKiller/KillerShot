using System.Windows;
using System.Windows.Controls;
using KillerShot.Controls;

namespace KillerShot.Shell;

/// <summary>A bar that floats over the picture or the desktop, or a color square, stands out from what is under it: 1px, light
/// at the top and left and dark at the bottom and right, mixed from its own fill as on a tool bar (kit PaneEdge). Where nothing is cut
/// from paper, in 98SE and a contrast theme, it keeps its plain line.</summary>
internal sealed class StandOut
{
    private static readonly DependencyProperty PaperProperty = DependencyProperty.RegisterAttached(
        "Paper", typeof(object), typeof(StandOut), new PropertyMetadata(null, (on, _) => Draw((FrameworkElement)on)));
    private static readonly DependencyProperty PlainProperty = DependencyProperty.RegisterAttached(
        "Plain", typeof(string), typeof(StandOut), new PropertyMetadata(null));

    /// <param name="piece">A Border, or a control whose template draws its BorderBrush.</param>
    /// <param name="plain">The theme's brush for the plain line, or null for a piece that has none.</param>
    internal static void Give(FrameworkElement piece, string? plain)
    {
        piece.SetValue(PlainProperty, plain);
        PaneEdge.SetIsBar(piece, true);   // a button's strong light, not a pane's soft one
        piece.SetResourceReference(PaperProperty, "CutPaper");
        Draw(piece);
    }

    private static void Draw(FrameworkElement piece)
    {
        bool raised = piece.TryFindResource("CutPaper") is true;
        string? plain = piece.GetValue(PlainProperty) as string;
        if (plain == null) piece.SetValue(Border.BorderThicknessProperty, new Thickness(raised ? 1 : 0));
        // PaneEdge raises the edge that has the panes' own line, and draws any other as it is.
        piece.SetResourceReference(PaneEdge.LineProperty, raised || plain == null ? "PaneBorderBrush" : plain);
    }
}
