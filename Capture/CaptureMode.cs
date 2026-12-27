namespace KillerShot.Capture;

/// <summary>What a picture is of. Scene is one taken on the Scenes page, which no capture command offers.</summary>
internal enum CaptureMode { Region, Window, Monitor, AllMonitors, Qr, Scene }

/// <summary>What a global shortcut does. LastMode is the saved key for the Region shortcut.</summary>
internal enum ShortcutAction { LastMode, Window, Monitor, AllMonitors, Video, RepeatRegion, Interval, ScenePicture }

/// <summary>What this desktop can capture. A Wayland desktop shows no program's windows to another, so a
/// Window capture there would take the whole screen: it is offered nowhere, and a request for one, such as a key
/// someone set up for it in the desktop's own settings, opens the capture bar on Region instead.</summary>
internal static class CaptureChoices
{
#if WINDOWS
    private static bool Windows => true;
#else
    private static bool Windows => !DesktopSession.IsWayland;
#endif

    public static bool Offered(CaptureMode mode) => mode != CaptureMode.Scene && (mode != CaptureMode.Window || Windows);
    public static bool Offered(ShortcutAction action) => action != ShortcutAction.Window || Windows;
}
