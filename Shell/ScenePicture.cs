using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using KillerShot.Controls;
using KillerShot.Scenes;
using KillerShot.Services;
using Path = System.Windows.Shapes.Path;

// Take picture on the Scenes page: a still of the scene as the camera sends it. It works as on a camera: a shutter
// button that takes it at once, and a self timer beside it whose count leaves time to get in front of the webcam.
// The count and the shutter's blink are on the page only, never in the picture.
namespace KillerShot.Shell;

public partial class MainWindow
{
    private DispatcherTimer? _pictureCount;
    private int _pictureIn;
    private bool _takingPicture;

    private bool CountingDown => _pictureIn > 0;
    // The camera is for the title bar's menu, which takes glyphs only: the icon font has no shutter.
    private int PictureGlyph => CountingDown ? 0xE711 : 0xE722;
    private string PictureLabel => Loc(CountingDown ? "Str_Btn_Cancel" : "Str_Scene_TakePicture");
    private ContextMenu? _timerMenu;

    private string TimerText(int seconds) => seconds == 0 ? Loc("Str_CS_Off") : string.Format(CultureInfo.CurrentCulture, Loc("Str_CS_Seconds"), seconds);

    /// <summary>What the self timer can be set to, under its button.</summary>
    private void OpenSelfTimer()
    {
        _timerMenu = new ContextMenu { PlacementTarget = _selfTimer, Placement = PlacementMode.Bottom };
        foreach (int seconds in new[] { 0, 3, 5, 10 })
        {
            var item = new MenuItem { Header = TimerText(seconds), IsCheckable = true, IsChecked = CaptureSettings.SceneDelaySeconds == seconds };
            item.Click += (_, _) =>
            {
                CaptureSettings.SceneDelaySeconds = seconds;
                ApplySceneBar();
            };
            _timerMenu.Items.Add(item);
        }
        _timerMenu.IsOpen = true;
        Anim.FadeIn(_timerMenu);
    }

    /// <summary>A lens shutter: six blades closing on a hexagon. Drawn in the button's own color, whatever its state.</summary>
    private static Path ShutterIcon(Button on, double size)
    {
        double center = size / 2, line = size / 13, outer = center - line / 2, inner = outer * .46;
        Point At(double radius, double degrees) => new(center + radius * Math.Cos(degrees * Math.PI / 180), center + radius * Math.Sin(degrees * Math.PI / 180));
        string Spot(Point p) => FormattableString.Invariant($"{p.X:0.###},{p.Y:0.###}");
        // Each blade's edge is a side of the hexagon that runs on to the ring.
        double reach = Math.Sqrt(outer * outer - inner * inner * 3 / 4) + inner / 2;
        string shape = FormattableString.Invariant($"M {Spot(At(outer, 0))} A {outer:0.###},{outer:0.###} 0 1 1 {Spot(At(outer, 180))} A {outer:0.###},{outer:0.###} 0 1 1 {Spot(At(outer, 0))} Z");
        for (int blade = 0; blade < 6; blade++)
        {
            Point from = At(inner, blade * 60), next = At(inner, blade * 60 + 60);
            var end = new Point(from.X + (next.X - from.X) / inner * reach, from.Y + (next.Y - from.Y) / inner * reach);
            shape += $" M {Spot(from)} L {Spot(end)}";
        }
        var icon = new Path { Data = Geometry.Parse(shape), StrokeThickness = line, Width = size, Height = size };
        icon.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { Source = on });
        return icon;
    }

    /// <summary>Takes the picture, after the count when the self timer is on. During the count it calls it off.</summary>
    private void TakePicture()
    {
        if (CountingDown) { CancelPicture(); return; }
        if (_takingPicture || Studio.Set.Current == null) return;
        StatusText.Text = "";
        // The scene stays live until it is taken, with the window minimized too.
        Studio.Watch(PictureWatcher, true);
        if (CaptureSettings.SceneDelaySeconds is not (> 0 and var seconds)) { FinishPicture(); return; }
        if (_pictureCount == null)
        {
            _pictureCount = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(1) };
            _pictureCount.Tick += (_, _) =>
            {
                if (_pictureIn > 1) { _scenesPage!.ShowCount(--_pictureIn); return; }
                EndCount();
                FinishPicture();
            };
            // Out of the window's sight nobody sees the count, and a picture would come as a surprise.
            this.IsVisibleChanged += (_, _) => { if (!IsVisible) CancelPicture(); };
            Closed += (_, _) => CancelPicture();
        }
        _pictureIn = seconds;
        _scenesPage!.ShowCount(seconds);
        _pictureCount.Start();
        ApplySceneBar();
    }

    private static readonly object PictureWatcher = new();

    private void CancelPicture()
    {
        if (!CountingDown) return;
        EndCount();
        Studio.Watch(PictureWatcher, false);
    }

    private void EndCount()
    {
        _pictureCount!.Stop();
        _pictureIn = 0;
        _scenesPage!.ShowCount(0);
        ApplySceneBar();
    }

    private async void FinishPicture()
    {
        _takingPicture = true;
        try
        {
            string name = Studio.Set.Current?.Name ?? "";
            byte[] pixels = new byte[SceneStudio.Width * SceneStudio.Height * 4];
            // The first frame can still be on its way.
            for (int tries = 0; !Studio.CopyTo(pixels); tries++)
            {
                if (tries == 60) return;
                await Task.Delay(50);
            }
            // Saving the picture holds up the window, so the blink goes first. The pixels are taken already.
            if (_scenesPage?.Blink() == true) await Task.Delay(Anim.Length().TimeSpan);
            var picture = BitmapSource.Create(SceneStudio.Width, SceneStudio.Height, 96, 96, PixelFormats.Bgr32, null, pixels, SceneStudio.Width * 4);
            picture.Freeze();
            if (App.Instance.Capture is not { } capture || !await capture.DeliverSceneAsync(picture, name) || !_scenesShown) return;
            StatusText.Text = Loc("Str_Scene_PictureTaken");
            AutomationProperties.SetLiveSetting(StatusText, AutomationLiveSetting.Polite);
            UIElementAutomationPeer.CreatePeerForElement(StatusText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
        finally
        {
            _takingPicture = false;
            Studio.Watch(PictureWatcher, false);
        }
    }
}
