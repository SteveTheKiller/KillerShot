using System.Windows.Media.Animation;

namespace KillerShot.Controls;

/// <summary>The motion of a pane or a bar that opens and shuts by its own width or height, as KillerShell's details pane
/// does: 160 ms, slowing down as it opens and gaining speed as it shuts.</summary>
internal static class SizeSlide
{
    internal static DoubleAnimation Line(double from, double to) => new(from, to, Anim.Length(160))
    {
        EasingFunction = new QuadraticEase { EasingMode = to > from ? EasingMode.EaseOut : EasingMode.EaseIn },
    };
}
