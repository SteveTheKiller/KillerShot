using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShot.Scenes;
using KillerShot.Services;

// Take picture on the Scenes page: a still of the scene as the camera sends it, after a count that
// leaves time to get in front of the webcam. The count is on the page only, never in the picture.
namespace KillerShot.Shell;

public partial class MainWindow
{
    private DispatcherTimer? _pictureCount;
    private int _pictureIn;
    private bool _takingPicture;

    private bool CountingDown => _pictureIn > 0;
    private int PictureGlyph => CountingDown ? 0xE711 : 0xE916;
    private string PictureLabel => Loc(CountingDown ? "Str_Btn_Cancel" : "Str_Scene_TakePicture");

    /// <summary>Starts the count, or calls it off when it runs. Without a delay the picture is taken now.</summary>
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
