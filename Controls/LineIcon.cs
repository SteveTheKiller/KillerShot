using System;
using System.Windows;
using System.Windows.Media;
using KillerFamily.Controls;
#if NET48 || WINDOWS
using BorderBase = System.Windows.Controls.Border;
#else
using BorderBase = KillerFamily.Compat.DrawnBorder;   // Avalonia seals its own Border's drawing
#endif

namespace KillerShot.Controls;

/// <summary>A line as thick as it is told, drawn as the Killer icons are (CutIcon.cs): a dark body with their outline around
/// it, silver in the dark themes and white in the others. For the line thickness that is chosen, which no fixed picture can show.</summary>
internal sealed class LineIcon : BorderBase
{
    private readonly double _thick;

    /// <summary>How thick the line in it is, for the self-tests.</summary>
    internal double Thick => _thick;

    /// <param name="wide">How wide it is, outline included.</param>
    /// <param name="high">How high it is, as an icon beside it.</param>
    /// <param name="thick">How thick the line in it is, without the outline.</param>
    internal LineIcon(double wide, double high, double thick)
    {
        (Width, Height) = (wide, high);
        _thick = thick;
        IsHitTestVisible = false;
        this.SetResourceReference(ThemeTextProperty, "TextBrush");
    }

    // Whether the theme is dark shows in the color of its words, as for the icons.
    private static readonly DependencyProperty ThemeTextProperty = DependencyProperty.Register(
        "ThemeText", typeof(object), typeof(LineIcon), new PropertyMetadata(null, (d, _) => (d as LineIcon)?.InvalidateVisual()));

    private bool Silver => GetValue(ThemeTextProperty) is SolidColorBrush { Color: var ink } && ink.R + ink.G + ink.B >= 384
        && Application.Current?.TryFindResource("OneColorIcons") is not true;

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double edge = KillerIconShapes.Outline * Height / KillerIconShapes.Box;
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        // The line and its outline are whole pixels, and so is where they begin.
        double Whole(double length) => Math.Max(1, Math.Round(length * scale)) / scale;
        edge = Whole(edge);
        double thick = Whole(_thick), top = Math.Round((Height - thick) / 2 * scale) / scale;
        dc.DrawRoundedRectangle(Silver ? SilverOutline : WhiteOutline, null, new Rect(0, top - edge, Width, thick + 2 * edge), edge, edge);
        dc.DrawRectangle(Dark, null, new Rect(edge, top, Width - 2 * edge, thick));
    }

    private static readonly Brush Dark = Frozen(new SolidColorBrush(Read(KillerIconShapes.BodyColor)));
    private static readonly Brush WhiteOutline = Outline(KillerIconShapes.OutlineFrom, KillerIconShapes.OutlineTo);
    private static readonly Brush SilverOutline = Outline(KillerIconFit.SilverFrom, KillerIconFit.SilverTo);

    private static Brush Outline(string from, string to) => Frozen(new LinearGradientBrush
    {
        StartPoint = Services.GradientPoint.At(0, 0), EndPoint = Services.GradientPoint.At(1, 1),
        GradientStops = { new GradientStop(Read(from), 0), new GradientStop(Read(to), 1) },
    });

    private static Color Read(string color) => (Color)ColorConverter.ConvertFromString(color);

    private static Brush Frozen(Brush brush) { brush.Freeze(); return brush; }
}
