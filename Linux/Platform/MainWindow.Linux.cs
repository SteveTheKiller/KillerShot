namespace KillerShot.Shell;

/// <summary>
/// The Linux side of the window chrome. Shell/Chrome.cs and Chrome.Extras.cs drive WPF's
/// WindowChrome and the Win32 caption, so the Linux build leaves them out, as Killendar's does, and
/// this file declares the hooks the shared window files fill in.
/// </summary>
public partial class MainWindow
{
    partial void BeforeWorkAreaFit();

    /// <summary>On Windows the window fades out on its way to the tray and a Show during the fade
    /// calls the hide off. The Linux window hides at once, so there is never a fade to call off.</summary>
    internal void CancelHideToTray() { }
}
