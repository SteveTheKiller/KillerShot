using System.Globalization;

namespace KillerShot.Services;

/// <summary>Sizes, places and percentages as the app shows them. In a right-to-left window a percent sign, a minus or the
/// "x" takes its place from its neighbors, so 65% drew as %65 and 1700 x 564 as x 564 1700. Each text carries the
/// invisible marks that keep its order. For display only, never for a text that is read back.</summary>
internal static class NumberText
{
    internal static string Percent(int value) => Marked($"{value}%");

    internal static string Size(int width, int height) => Marked($"{width} x {height}");

    /// <summary>A picture's size, and the pixel under the pointer while there is one.</summary>
    internal static string Picture(int width, int height, (int X, int Y)? pointer = null) =>
        Marked(pointer is { } at ? $"{width} x {height} px   {at.X}, {at.Y}" : (FormattableString)$"{width} x {height} px");

    /// <summary>A part of the screen. Its place is negative on a monitor left of or above the main one.</summary>
    internal static string Region(int width, int height, int left, int top) => Marked($"{width} x {height} @ {left}, {top}");

    private static string Marked(FormattableString text) => BidiText.LeftToRight(text.ToString(CultureInfo.CurrentCulture))!;
}
