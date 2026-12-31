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

/// <summary>A line as thick as it is told, drawn as the Killer icons are (CutIcon.cs): a dark body with their white outline
/// around it. For the line thickness that is chosen, which no fixed picture can show.</summary>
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
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double edge = KillerIconShapes.Outline * Height / KillerIconShapes.Box;
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        // The line and its outline are whole pixels, and so is where they begin.
        double Whole(double length) => Math.Max(1, Math.Round(length * scale)) / scale;
        edge = Whole(edge);
        double thick = Whole(_thick), top = Math.Round((Height - thick) / 2 * scale) / scale;
        dc.DrawRoundedRectangle(Outline, null, new Rect(0, top - edge, Width, thick + 2 * edge), edge, edge);
        dc.DrawRectangle(Dark, null, new Rect(edge, top, Width - 2 * edge, thick));
    }

    private static readonly Brush Dark = Frozen(new SolidColorBrush(Read(KillerIconShapes.BodyColor)));
    private static readonly Brush Outline = Frozen(new LinearGradientBrush
    {
        StartPoint = Services.GradientPoint.At(0, 0), EndPoint = Services.GradientPoint.At(1, 1),
        GradientStops = { new GradientStop(Read(KillerIconShapes.OutlineFrom), 0), new GradientStop(Read(KillerIconShapes.OutlineTo), 1) },
    });

    private static Color Read(string color) => (Color)ColorConverter.ConvertFromString(color);

    private static Brush Frozen(Brush brush) { brush.Freeze(); return brush; }
}
