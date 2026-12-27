using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;

// Take picture on the Scenes page: a still of the scene as the camera sends it. It works as on a camera (ShutterPlate): a
// release that takes it at once, and a self timer beside it whose count leaves time to get in front of the webcam.
// SceneShutter.cs takes it. The count and the shutter's blink are never in the picture. ShutterCard.cs shows them while
// this page isn't in front.
namespace KillerShot.Shell;

public partial class MainWindow
{
    private static SceneShutter Shutter => App.Instance.Shutter;

    private bool CountingDown => Shutter.CountingDown;
    /// <summary>The page is where somebody looks, so it shows the count itself.</summary>
    internal bool ShowsSceneInFront => _scenesShown && IsVisible && IsActive && WindowState != WindowState.Minimized;
    // The camera is for the title bar's menu, which takes glyphs only: the icon font has no shutter.
    private int PictureGlyph => CountingDown ? 0xE711 : 0xE722;
    private string PictureLabel => Loc(CountingDown ? "Str_Btn_Cancel" : "Str_Scene_TakePicture");
    /// <summary>Every key that does what the button does now.</summary>
    private string PictureKeys => CountingDown ? "Esc"
        : KeyOf(Capture.ShortcutAction.ScenePicture) is { Length: > 0 } anywhere ? "Space / Ctrl+T / " + anywhere : "Space / Ctrl+T";

    private string TimerText(int seconds) => seconds == 0 ? Loc("Str_CS_Off") : string.Format(CultureInfo.CurrentCulture, Loc("Str_CS_Seconds"), seconds);

    /// <summary>Space means something of its own to a text box, a list, a button and the self timer's lever.</summary>
    private bool SpaceIsFree => Keyboard.FocusedElement is not { } focused || ReferenceEquals(focused, this) || ReferenceEquals(focused, _scenesPage?.Stage);

    private void TakePicture()
    {
        if (!CountingDown) StatusText.Text = "";
        Shutter.Press(fromAnywhere: false);
    }

    private void CancelPicture() => Shutter.Cancel();

    /// <summary>Out of sight nobody sees the page's count, and a picture would come as a surprise. The system-wide key
    /// is pressed out of its sight, so its count goes on.</summary>
    private void EndUnseenCount()
    {
        if (!Shutter.FromAnywhere) Shutter.Cancel();
    }

    private void ConnectShutter()
    {
        var page = _scenesPage!;
        void Counted()
        {
            page.ShowCount(Shutter.Left);
            ApplySceneBar();
        }
        void Taken()
        {
            if (!_scenesShown) return;
            StatusText.Text = Loc("Str_Scene_PictureTaken");
            AutomationProperties.SetLiveSetting(StatusText, AutomationLiveSetting.Polite);
            UIElementAutomationPeer.CreatePeerForElement(StatusText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
        Shutter.Counted += Counted;
        Shutter.Taken += Taken;
        Shutter.Blink = () => _scenesShown && IsVisible && page.Blink();
        this.IsVisibleChanged += (_, _) => { if (!IsVisible) EndUnseenCount(); };
        Closed += (_, _) =>
        {
            Shutter.Counted -= Counted;
            Shutter.Taken -= Taken;
            Shutter.Blink = null;
            EndUnseenCount();
        };
        if (CountingDown) page.ShowCount(Shutter.Left);
    }
}
