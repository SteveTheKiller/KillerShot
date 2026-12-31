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

    /// <param name="code">Microsoft's code.</param>
    /// <param name="middle">The icon's middle.</param>
    /// <param name="glyph">The font size of the glyph.</param>
    /// <param name="icon">How wide and high the Killer icon is.</param>
    /// <param name="ink">The glyph's color.</param>
    /// <param name="name">The Killer icon, where the code means something else.</param>
    /// <param name="fonts">The glyph's fonts.</param>
    internal static void Draw(DrawingContext dc, string code, Point middle, double glyph, double icon, Brush ink, double dpi = 1,
        string? name = null, string fonts = "Segoe MDL2 Assets")
    {
        if (Drawn && CutIcon.Draw(dc, name ?? code, new Rect(middle.X - icon / 2, middle.Y - icon / 2, icon, icon))) return;
        var text = new FormattedText(code, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(fonts), glyph, ink, dpi);
        dc.DrawText(text, new Point(middle.X - text.Width / 2, middle.Y - text.Height / 2));
    }
}
