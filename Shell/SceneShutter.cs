using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShot.Scenes;
using KillerShot.Services;

namespace KillerShot.Shell;

/// <summary>
/// Takes a picture of the scene as the camera sends it, at once or after the self timer. It belongs to the app, not to the
/// Scenes page, because its system-wide key works with the window closed too. The page shows the count and the blink, and ShutterCard does
/// while the page isn't in front.
/// </summary>
internal sealed class SceneShutter
{
    private static readonly object Watcher = new();

    private readonly SceneStudio _studio;
    private readonly Func<CaptureController?> _capture;
    private readonly DispatcherTimer _count = new(DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(1) };
    private bool _taking, _cold;

    internal SceneShutter(SceneStudio studio, Func<CaptureController?> capture)
    {
        _studio = studio;
        _capture = capture;
        _count.Tick += (_, _) =>
        {
            Show(Left - 1);
            if (Left > 0) return;
            _count.Stop();
            Finish();
        };
    }

    /// <summary>The seconds until the picture, or 0 when none is being counted.</summary>
    internal int Left { get; private set; }
    internal bool CountingDown => Left > 0;
    /// <summary>The count was started with the system-wide key, so it doesn't need the page or the window.</summary>
    internal bool FromAnywhere { get; private set; }

    /// <summary>Left has changed.</summary>
    internal event Action? Counted;
    /// <summary>The picture is in the album.</summary>
    internal event Action? Taken;
    /// <summary>The page's blink. False when it shows none.</summary>
    internal Func<bool>? Blink { get; set; }
    /// <summary>The blink on the screen, for when the page isn't in front.</summary>
    internal Func<bool>? BlinkOnScreen { get; set; }
    /// <summary>Takes the count off the screen before the picture, which can have that screen in it.</summary>
    internal Func<Task>? OutOfPicture { get; set; }

    /// <summary>Takes the picture, after the count when the self timer is on. During the count it calls it off.</summary>
    internal void Press(bool fromAnywhere)
    {
        if (CountingDown) { Cancel(); return; }
        if (_taking || _studio.Set.Current == null) return;
        FromAnywhere = fromAnywhere;
        // The scene stays live until it is taken, with the window minimized too.
        _cold = !_studio.Running;
        _studio.Watch(Watcher, true);
        if (CaptureSettings.SceneDelaySeconds is not (> 0 and var seconds)) { Finish(); return; }
        _cold = false;   // the count is time enough
        Show(seconds);
        _count.Start();
    }

    internal void Cancel()
    {
        if (!CountingDown) return;
        _count.Stop();
        Show(0);
        _studio.Watch(Watcher, false);
    }

    private void Show(int seconds)
    {
        Left = seconds;
        Counted?.Invoke();
    }

    private async void Finish()
    {
        _taking = true;
        try
        {
            string name = _studio.Set.Current?.Name ?? "";
            // A webcam that was off takes a moment to open. One that never answers doesn't hold up the rest for good.
            for (int tries = 0; !_studio.Settled && tries < 100; tries++)
            {
                await Task.Delay(50);
                _cold |= tries > 2;
            }
            // Then its first pictures are dark, until its exposure has found the light.
            if (_cold) await Task.Delay(_studio.ShowsWebcam ? 1000 : 100);
            if (OutOfPicture is { } clear) await clear();
            byte[] pixels = new byte[SceneStudio.Width * SceneStudio.Height * 4];
            if (!_studio.CopyTo(pixels)) return;
            // Saving the picture holds up the window, so the blink goes first. The pixels are taken already.
            if (Blink?.Invoke() == true | BlinkOnScreen?.Invoke() == true) await Task.Delay(Controls.Anim.Length().TimeSpan);
            var picture = BitmapSource.Create(SceneStudio.Width, SceneStudio.Height, 96, 96, PixelFormats.Bgr32, null, pixels, SceneStudio.Width * 4);
            picture.Freeze();
            if (_capture() is { } capture && await capture.DeliverSceneAsync(picture, name)) Taken?.Invoke();
        }
        finally
        {
            _taking = false;
            _studio.Watch(Watcher, false);
        }
    }
}
