using System.Globalization;
using System.Windows;
using System.Windows.Media;
using KillerFamily.Controls;

namespace KillerShot.Controls;

/// <summary>An icon painted into a picture, where no CutIcon can stand. 98SE and a contrast theme have the font's glyph in the
/// color they are given, and every other theme the Killer icon.</summary>
internal static class PaintedIcon
{
    /// <summary>Whether the theme has the Killer icons in their own colors.</summary>
    internal static bool Drawn => Application.Current?.TryFindResource("CutPaper") is true;

    /// <summary>How many of the screen's pixels one unit of an element is, with the screen's scaling and the app's own size, and
    /// where its corner is in the window, in pixels.</summary>
    internal static (double Unit, Point Corner) Place(FrameworkElement on)
    {
        Visual root = on;
        while (VisualTreeHelper.GetParent(root) is Visual up) root = up;
        double dpi = VisualTreeHelper.GetDpi(on).DpiScaleX;
        GeneralTransform toRoot = on.TransformToVisual(root);
        Point corner = toRoot.Transform(new Point(0, 0)), across = toRoot.Transform(new Point(1, 0));
        double unit = Math.Sqrt((across.X - corner.X) * (across.X - corner.X) + (across.Y - corner.Y) * (across.Y - corner.Y)) * dpi;
        return (unit > 0 ? unit : dpi, new Point(corner.X * dpi, corner.Y * dpi));
    }

    /// <param name="code">Microsoft's code.</param>
    /// <param name="middle">The icon's middle.</param>
    /// <param name="glyph">The font size of the glyph.</param>
    /// <param name="icon">How wide and high the Killer icon is.</param>
    /// <param name="ink">The glyph's color.</param>
    /// <param name="name">The Killer icon, where the code means something else.</param>
    /// <param name="fonts">The glyph's fonts.</param>
    /// <param name="unit">How many pixels one unit of the drawing is.</param>
    /// <param name="corner">Where the drawing's own corner is, in pixels.</param>
    internal static void Draw(DrawingContext dc, string code, Point middle, double glyph, double icon, Brush ink, double dpi = 1,
        string? name = null, string fonts = "Segoe MDL2 Assets", double unit = 1, Point corner = default)
    {
        // A whole number of pixels wide, and it begins on one.
        double edge = Math.Max(1, Math.Round(icon * unit)) / unit;
        double left = (Math.Round(corner.X + (middle.X - edge / 2) * unit) - corner.X) / unit;
        double top = (Math.Round(corner.Y + (middle.Y - edge / 2) * unit) - corner.Y) / unit;
        if (Drawn && CutIcon.Draw(dc, name ?? code, new Rect(left, top, edge, edge), unit: unit)) return;
        var text = new FormattedText(code, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(fonts), glyph, ink, dpi);
        dc.DrawText(text, new Point(middle.X - text.Width / 2, middle.Y - text.Height / 2));
    }
}
