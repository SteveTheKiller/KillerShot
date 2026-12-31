using System.Windows;

namespace KillerShot.Shell;

/// <summary>Closes the tooltip that is open. A card opened by its key over the window doesn't move the mouse, so nothing else
/// would.</summary>
internal static class OpenTip
{
#if WINDOWS
    private static readonly WeakReference<System.Windows.Controls.ToolTip?> Last = new(null);

    /// <summary>WPF doesn't say which tooltip is open, so each one is noted as it opens. Called once, before the first window.</summary>
    internal static void Watch() => EventManager.RegisterClassHandler(typeof(System.Windows.Controls.ToolTip),
        System.Windows.Controls.ToolTip.OpenedEvent, new RoutedEventHandler((sender, _) => Last.SetTarget(sender as System.Windows.Controls.ToolTip)));

    internal static void Close(Window window)
    {
        if (Last.TryGetTarget(out var tip) && tip is { IsOpen: true }) tip.IsOpen = false;
    }
#else
    internal static void Close(Window window)
    {
        foreach (var control in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<Avalonia.Controls.Control>())
            if (Avalonia.Controls.ToolTip.GetIsOpen(control)) Avalonia.Controls.ToolTip.SetIsOpen(control, false);
    }
#endif
}
