// The window card on this platform, as in the other apps: the same tiles, opened and carried out without Windows' messages.
using System.Windows;
using System.Windows.Input;
using Avalonia.Interactivity;

namespace KillerShot.Shell;

public partial class MainWindow
{
    private int _armedCommand;

    private void InitializeSystemMenu()
    {
        TitleBarGrid.PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton != Avalonia.Input.MouseButton.Right || InChrome(e.Source as Avalonia.Visual)) return;
            e.Handled = true;
            ShowSystemMenu(e.GetPosition(this), false);
        };
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape && _armedCommand != 0) { Arm(0); e.Handled = true; }
            else if (e.Key == Key.Space && e.KeyModifiers == Avalonia.Input.KeyModifiers.Alt) { e.Handled = true; ShowSystemMenu(new Point(8, 36), true); }
        }, RoutingStrategies.Tunnel);
        // Wayland only lets a window move or resize while a button is held, so Move and Size take hold at the next press.
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            int command = _armedCommand;
            if (command == 0) return;
            Arm(0);
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            if (command == SC_MOVE) { BeginMoveDrag(e); return; }
            var at = e.GetPosition(this);
            bool left = at.X < Bounds.Width / 2, top = at.Y < Bounds.Height / 2;
            BeginResizeDrag(top ? left ? Avalonia.Controls.WindowEdge.NorthWest : Avalonia.Controls.WindowEdge.NorthEast
                : left ? Avalonia.Controls.WindowEdge.SouthWest : Avalonia.Controls.WindowEdge.SouthEast, e);
        }, RoutingStrategies.Tunnel);
    }

    private void Arm(int command)
    {
        _armedCommand = command;
        if (command == 0) ClearValue(CursorProperty);
        else Cursor = new Avalonia.Input.Cursor(command == SC_MOVE ? Avalonia.Input.StandardCursorType.SizeAll : Avalonia.Input.StandardCursorType.BottomRightCorner);
    }

    private void ShowSystemMenu(Point at, bool keyboard)
    {
        if (_sysMenu is { IsOpen: true }) _sysMenu.IsOpen = false;
        SystemMenuOpening();
        var menu = _sysMenu = BuildSystemMenu(WindowState == WindowState.Maximized);
        menu.PlacementTarget = this;
        menu.Placement = Avalonia.Controls.PlacementMode.AnchorAndGravity;
        menu.PlacementAnchor = Avalonia.Controls.Primitives.PopupPositioning.PopupAnchor.TopLeft;
        menu.PlacementGravity = Avalonia.Controls.Primitives.PopupPositioning.PopupGravity.BottomRight;
        menu.PlacementRectangle = new Rect(at, new Size(1, 1));
        if (keyboard && _sysMenuTiles is { } tiles)
            menu.Opened += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (menu.IsOpen) FindTiles(tiles).FirstOrDefault(tile => tile.IsEnabled && tile.IsVisible && tile.Focusable)?.Focus();
            }, Avalonia.Threading.DispatcherPriority.Input);
        menu.IsOpen = true;
        Controls.Anim.FadeIn(menu);
    }

    private void SendSysCommand(int command)
    {
        switch (command)
        {
            case SC_MINIMIZE: WindowState = WindowState.Minimized; break;
            case SC_MAXIMIZE: WindowState = WindowState.Maximized; break;
            case SC_RESTORE: WindowState = WindowState.Normal; break;
            case SC_CLOSE: Close(); break;
            default: Arm(command); break;
        }
    }
}
