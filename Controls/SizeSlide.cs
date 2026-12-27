using System.Windows.Media.Animation;

namespace KillerShot.Controls;

/// <summary>The motion of a pane or a bar that opens and shuts by its own width or height, as KillerShell's details pane
/// does.</summary>
internal static class SizeSlide
{
    internal static DoubleAnimation Line(double from, double to) => new(from, to, Anim.Length(Anim.SlideMs)) { EasingFunction = Anim.SlideEase };
}
