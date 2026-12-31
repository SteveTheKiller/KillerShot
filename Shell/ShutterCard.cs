using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using KillerShot.Capture;
using KillerShot.Native;
using KillerShot.Video;

namespace KillerShot.Shell;

/// <summary>
/// The self timer on the screen, for a picture of the scene that is taken while its page isn't in front: the same dial with its
/// lever running back, and the seconds in a small window like a camera's frame counter. It blinks when the picture is taken,
/// with the timer off too, and goes by itself. It never takes the keyboard, and it is gone from the screen or kept out of
/// captures before the picture, because the scene can show that screen.
/// </summary>
internal sealed class ShutterCard
{
    private const int StaysMs = 900;

    private readonly SceneShutter _shutter;
    private readonly Func<bool> _pageSeen;
    private readonly Func<TrayHost?> _tray;
    private readonly DispatcherTimer _gone = new() { Interval = TimeSpan.FromMilliseconds(StaysMs) };
    private ShutterPlate? _plate;
    private TextBlock? _number;
    private Border? _curtain;

    /// <param name="shutter">What takes the picture.</param>
    /// <param name="pageSeen">Whether the Scenes page is in front, which shows the count itself.</param>
    /// <param name="tray">What can take Escape from the program in front.</param>
    internal ShutterCard(SceneShutter shutter, Func<bool> pageSeen, Func<TrayHost?> tray)
    {
        (_shutter, _pageSeen, _tray) = (shutter, pageSeen, tray);
        shutter.Counted += Counted;
        shutter.BlinkOnScreen = Blink;
        shutter.OutOfPicture = OutOfPicture;
        _gone.Tick += (_, _) => Close();
    }

    internal Window? Window { get; private set; }
    internal bool IsShown => Window != null;
    /// <summary>The seconds it shows, or nothing during the blink.</summary>
    internal string Number { get; private set; } = "";

    private void Counted()
    {
        int left = _shutter.Left;
        if (left == 0 || _pageSeen()) { Close(); return; }
        if (Window == null || _gone.IsEnabled)
        {
            Open(left);
            _tray()?.HoldEscape(_shutter.Cancel);
        }
        _plate!.ShowCount(left);
        Number = left.ToString(CultureInfo.CurrentCulture);
        _number!.Text = Number;
        UIElementAutomationPeer.CreatePeerForElement(_number)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    /// <summary>The picture is taken: the card goes dark for a moment and says so. False when the page does that.</summary>
    private bool Blink()
    {
        if (_pageSeen()) return false;
        Open(0);
        Number = "";
        // A camera, from the icon font.
        _number!.Text = "\uE722";
        _number.FontFamily = new FontFamily("Segoe MDL2 Assets");
        _number.Margin = new Thickness(0);
        _number.FontSize = 34;
        _number.FontWeight = FontWeights.Normal;
        if (_number.Parent is Border glass)
        {
            glass.Child = null;
            glass.Child = new KillerFamily.Controls.CutIcon
                { Size = 40, Child = _number, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }
        if (Controls.Anim.Enabled && _curtain is { } curtain)
        {
            curtain.Visibility = Visibility.Visible;
            Controls.Anim.FadeOut(curtain, () => curtain.Visibility = Visibility.Collapsed);
        }
        _gone.Start();
        return true;
    }

    /// <summary>Waits until a card that Linux can't keep out of a capture is off the screen, and off the scene's picture of it.</summary>
    private async Task OutOfPicture()
    {
        bool shown = IsShown || _closed is { } at && DateTime.UtcNow - at < TimeSpan.FromMilliseconds(400);
        Close();
#if !WINDOWS
        if (shown) await Task.Delay(400);
#else
        _ = shown;
        await Task.CompletedTask;
#endif
    }

    private DateTime? _closed;

    private void Close()
    {
        _gone.Stop();
        if (Window is not { } window) return;
        (Window, _plate, _number, _curtain) = (null, null, null, null);
        Number = "";
        _closed = DateTime.UtcNow;
        _tray()?.HoldEscape(null);
        window.Close();
    }

    private void Open(int seconds)
    {
        Close();
        _plate = new ShutterPlate(new TextBlock { FlowDirection = Services.LayoutDirection.Current }, PlateShape.Dial);
        _plate.Sync(seconds, usable: true);
        _number = new TextBlock
        {
            FontSize = 46, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 8),   // a number has nothing below the line
        };
        _number.SetResourceReference(TextBlock.ForegroundProperty, "AccentFillBrush");
        _number.SetResourceReference(TextBlock.FontFamilyProperty, "UiFont");
        AutomationProperties.SetLiveSetting(_number, AutomationLiveSetting.Assertive);
        // The glass over the figures is dark in every theme, as on a camera.
        var glass = new Border
        {
            Child = _number, Width = 68, Height = 68, CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Color.FromRgb(0x0C, 0x0C, 0x0D)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x59, 0x80, 0x80, 0x80)), BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 0),
        };
        _curtain = new Border { Background = Brushes.Black, CornerRadius = new CornerRadius(6.5), Visibility = Visibility.Collapsed };
        var card = new Grid { Children = { _plate, glass, _curtain } };
        Window = CaptureChromeWindows.Notice(card, Monitor());
        // Wayland hands a new window the keyboard all the same, and then Escape comes here and nowhere else.
        Window.KeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Escape) return;
            e.Handled = true;
            _shutter.Cancel();
        };
        Window.Show();
    }

    /// <summary>The monitor of the window in front, or the first one. A desktop that doesn't tell costs the card its place,
    /// never the picture.</summary>
    private static Win32.RECT Monitor()
    {
        IReadOnlyList<MonitorBounds> monitors;
        try { monitors = FrozenDesktop.EnumerateMonitors(); }
        catch (InvalidOperationException) { monitors = []; }
        if (monitors.Count == 0) return new Win32.RECT(0, 0, 1920, 1080);
        Win32.POINT? middle = Win32.GetForegroundWindow() is var front && front != IntPtr.Zero && Win32.GetWindowRect(front, out var at)
            ? new Win32.POINT { X = at.Left + at.Width / 2, Y = at.Top + at.Height / 2 } : null;
        return (monitors.FirstOrDefault(m => middle is { } p && m.Bounds.Contains(p)) ?? monitors.FirstOrDefault(m => m.Primary) ?? monitors[0]).Bounds;
    }
}
