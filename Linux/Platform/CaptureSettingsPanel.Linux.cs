using Avalonia.Controls;
using Avalonia.Layout;
using KillerShot.Capture;

namespace KillerShot.Shell;

/// <summary>
/// Linux's changes to the shortcut rows in Settings. There is no Windows Print Screen setting to
/// open, so a key another program holds is named without that link. On Wayland no program may read
/// keys outside its own windows, so each recorder gives way to the command the desktop's own
/// keyboard settings should run for it, ready to select and copy.
/// </summary>
public partial class MainWindow
{
    partial void ShowWaylandKeys()
    {
        if (DesktopSession.IsWayland && (CaptureSettingsOpen || VideoSettingsOpen)) BuildShortcutRows();
    }

    private void LinuxShortcutRows()
    {
        ShortcutConflictText.Inlines?.Clear();
        ShortcutConflictText.Inlines?.Add(ShortcutConflictRun);
        UpdatePrintScreenOwner();
        // Both are about capturing a window.
        PickWindowToggle.IsVisible = WindowDialogsToggle.IsVisible = CaptureChoices.Offered(CaptureMode.Window);
        // Wayland's screenshot service leaves the pointer out and has no choice for it.
        CursorToggle.IsVisible = !DesktopSession.IsWayland;
        if (!DesktopSession.IsWayland) return;

        var commands = App.ShortcutCommands().ToDictionary(c => c.Action, c => c.Command);
        // Keys the desktop bound through its shortcuts portal show as keys; the rest show a command.
        var bound = _shortcutHost?.PortalBound ?? new Dictionary<ShortcutAction, string>();
        foreach (var grid in new[] { ShortcutRows, VideoShortcutRows })
            foreach (var button in grid.Children.OfType<Button>().Where(b => b.Tag is ShortcutAction).ToList())
            {
                var action = (ShortcutAction)button.Tag!;
                if (bound.TryGetValue(action, out var keys))
                {
                    var shown = new TextBlock
                    {
                        Text = keys,
                        FontFamily = new Avalonia.Media.FontFamily("Consolas"),
                        FontSize = 12,
                        Margin = new Avalonia.Thickness(10, 3, 0, 3),
                        VerticalAlignment = VerticalAlignment.Center,
                    };
                    shown.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
                    Grid.SetRow(shown, Grid.GetRow(button));
                    Grid.SetColumn(shown, 1);
                    grid.Children[grid.Children.IndexOf(button)] = shown;
                    continue;
                }
                var box = new TextBox
                {
                    Text = commands[action],
                    IsReadOnly = true,
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                    Height = double.NaN,   // the family text box style pins one line
                    MinHeight = 0,
                    FontFamily = new Avalonia.Media.FontFamily("Consolas"),
                    FontSize = 11,
                    Margin = button.Margin,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                // A text box wraps only when it cannot scroll sideways.
                ScrollViewer.SetHorizontalScrollBarVisibility(box, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
                Grid.SetRow(box, Grid.GetRow(button));
                Grid.SetColumn(box, 1);
                grid.Children[grid.Children.IndexOf(button)] = box;
            }
        // The hint under the rows explains the commands instead of the recorders.
        ShortcutHintText.IsVisible = false;
        WaylandShortcutsText.IsVisible = bound.Count == 0;
        PortalShortcutsText.IsVisible = bound.Count > 0;
    }

    /// <summary>On GNOME, one button hands Print Screen to KillerShot or gives it back to the shell.</summary>
    private void UpdatePrintScreenOwner()
    {
        bool gnome = Services.GnomeScreenshotKeys.Available;
        PrintScreenOwnerButton.IsVisible = gnome;
        if (gnome)
            PrintScreenOwnerButton.SetResourceReference(ContentControl.ContentProperty,
                Services.GnomeScreenshotKeys.HandedOver ? "Str_CS_GnomeGiveBack" : "Str_CS_GnomeHandOver");
    }

    private void TogglePrintScreenOwner()
    {
        StopRecording(apply: null);
        if (Services.GnomeScreenshotKeys.HandedOver)
        {
            // GNOME takes a key back a moment after its setting changes, and only if nobody holds it then. On Wayland its
            // portal also needs a moment to let go of KillerShot's.
            _shortcutHost?.ReleaseKeys();
            if (DesktopSession.IsWayland) Thread.Sleep(300);
            Services.GnomeScreenshotKeys.GiveBack();
            Thread.Sleep(300);
            _shortcutHost?.Resume();
        }
        else
        {
            Services.GnomeScreenshotKeys.HandOver();
            _shortcutHost?.ClaimFreedKeys();
        }
        // On X11 the rows name the keys another program holds.
        if (DesktopSession.IsWayland) UpdatePrintScreenOwner();
        else BuildShortcutRows();
    }
}
