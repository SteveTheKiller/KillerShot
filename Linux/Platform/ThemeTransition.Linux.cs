namespace KillerShot.Controls;

/// <summary>The Windows crossfade blends two RenderTargetBitmap snapshots in an adorner so ClearType
/// text keeps its weight through the fade. On Linux the theme applies at once, as in Killendar's
/// port, so a theme or accent change switches without the fade.</summary>
internal static class ThemeTransition
{
    internal static void CrossFade(Avalonia.Controls.Control surface, Action applyTheme) => applyTheme();
}
