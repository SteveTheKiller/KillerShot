using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace KillerShot.Controls;

using Window = Avalonia.Controls.Window;   // the kit has its own

/// <summary>
/// Alt+right-drag sizing that the window does itself. The window manager can't be asked: X11 is told the left button
/// started it, so nothing happens, and GNOME's Wayland session goes on sizing after the right button is let go.
/// </summary>
internal static class AltSize
{
    private static (Window Window, WindowEdge Edge, PixelPoint Pointer, PixelPoint Place, Size Size)? _from;

    /// <summary>Takes the kit's Alt+right-drag over from the window manager.</summary>
    internal static void Register() => AltDrag.Resize = Start;

    private static void Start(Window window, WindowEdge edge, PointerPressedEventArgs e)
    {
        if (_from is { } last) End(last.Window);
        _from = (window, edge, Pointer(window, e), window.Position, window.ClientSize);
        e.Pointer.Capture(window);
        window.AddHandler(InputElement.PointerMovedEvent, Move, RoutingStrategies.Tunnel, handledEventsToo: true);
        window.AddHandler(InputElement.PointerReleasedEvent, Release, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    private static PixelPoint Pointer(Window window, PointerEventArgs e) =>
        window.Position + PixelPoint.FromPoint(e.GetPosition(null), window.RenderScaling);

    private static void Move(object? sender, PointerEventArgs e)
    {
        if (_from is not { } from || sender != from.Window) return;
        var window = from.Window;
        if (!e.GetCurrentPoint(null).Properties.IsRightButtonPressed) { End(window); return; }
        e.Handled = true;
        var (across, down) = Sides(from.Edge);
        // Wayland lets no window move itself, so there the right and bottom sides follow the pointer from anywhere.
        bool fixedPlace = App.OnWayland;
        if (fixedPlace) (across, down) = (Math.Abs(across), Math.Abs(down));
        double scale = window.RenderScaling;
        var by = Pointer(window, e) - from.Pointer;
        double width = Math.Clamp(from.Size.Width + across * by.X / scale, Math.Max(window.MinWidth, 120), Math.Max(window.MaxWidth, 120));
        double height = Math.Clamp(from.Size.Height + down * by.Y / scale, Math.Max(window.MinHeight, 40), Math.Max(window.MaxHeight, 40));
        (window.Width, window.Height) = (width, height);
        if (fixedPlace) return;
        // The side opposite the one that moves stays where it is.
        window.Position = new(from.Place.X + (across < 0 ? (int)Math.Round((from.Size.Width - width) * scale) : 0),
            from.Place.Y + (down < 0 ? (int)Math.Round((from.Size.Height - height) * scale) : 0));
    }

    private static (int Across, int Down) Sides(WindowEdge edge) => (
        edge is WindowEdge.West or WindowEdge.NorthWest or WindowEdge.SouthWest ? -1 : edge is WindowEdge.East or WindowEdge.NorthEast or WindowEdge.SouthEast ? 1 : 0,
        edge is WindowEdge.North or WindowEdge.NorthWest or WindowEdge.NorthEast ? -1 : edge is WindowEdge.South or WindowEdge.SouthWest or WindowEdge.SouthEast ? 1 : 0);

    private static void Release(object? sender, PointerReleasedEventArgs e)
    {
        if (_from is not { } from || sender != from.Window) return;
        e.Pointer.Capture(null);
        End(from.Window);   // the kit's AltDrag keeps the release from opening a menu
    }

    private static void End(Window window)
    {
        _from = null;
        window.RemoveHandler(InputElement.PointerMovedEvent, Move);
        window.RemoveHandler(InputElement.PointerReleasedEvent, Release);
    }
}
