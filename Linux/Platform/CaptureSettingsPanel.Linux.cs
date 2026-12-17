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
    private void LinuxShortcutRows()
    {
        ShortcutConflictText.Inlines?.Clear();
        ShortcutConflictText.Inlines?.Add(ShortcutConflictRun);
        if (!DesktopSession.IsWayland) return;

        var commands = App.ShortcutCommands().ToDictionary(c => c.Action, c => c.Command);
        foreach (var grid in new[] { ShortcutRows, VideoShortcutRows })
            foreach (var button in grid.Children.OfType<Button>().Where(b => b.Tag is ShortcutAction).ToList())
            {
                var box = new TextBox
                {
                    Text = commands[(ShortcutAction)button.Tag!],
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
        WaylandShortcutsText.IsVisible = true;
    }
}
