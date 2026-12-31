using KillerShot.Capture;

namespace KillerShot.Services;

/// <summary>Typed access to the capture choices stored in <see cref="Settings"/>.</summary>
internal static class CaptureSettings
{
    /// <summary>Default shortcut per action. Plain Print Screen starts Region selection.</summary>
    public static readonly IReadOnlyDictionary<ShortcutAction, string> Defaults = new Dictionary<ShortcutAction, string>
    {
        [ShortcutAction.LastMode] = "Print Screen",
        [ShortcutAction.Window] = "Alt+Print Screen",
        [ShortcutAction.Monitor] = "Ctrl+Print Screen",
        [ShortcutAction.AllMonitors] = "Shift+Print Screen",
        [ShortcutAction.Video] = "Ctrl+Shift+Print Screen",
        [ShortcutAction.RepeatRegion] = "Ctrl+Alt+Print Screen",
        [ShortcutAction.Interval] = "",
        // One key, for a hand that holds something. No program of note uses it alone.
        [ShortcutAction.ScenePicture] = "Pause",
    };

    /// <summary>Review first: a capture opens for review and nothing is copied, saved or handed on
    /// until it is accepted. Off by default.</summary>
    public static bool ReviewFirst
    {
        get => Settings.GetBool("ReviewFirst", false);
        set => Settings.SetBool("ReviewFirst", value);
    }

    /// <summary>Also put the saved file's path on the clipboard.</summary>
    public static bool CopyFilePath
    {
        get => Settings.GetBool("CopyFilePath", false);
        set => Settings.SetBool("CopyFilePath", value);
    }

    /// <summary>Open each capture in the chosen programs.</summary>
    public static bool OpenWithApps
    {
        get => Settings.GetBool("OpenWithApps", false);
        set => Settings.SetBool("OpenWithApps", value);
    }

    /// <summary>Start a new email with each capture attached.</summary>
    public static bool EmailCapture
    {
        get => Settings.GetBool("EmailCapture", false);
        set => Settings.SetBool("EmailCapture", value);
    }

    /// <summary>Seconds between interval captures, 1 to 3600.</summary>
    public static int IntervalSeconds
    {
        get => int.TryParse(Settings.Get("IntervalSeconds"), out int s) ? Math.Clamp(s, 1, 3600) : 10;
        set => Settings.Set("IntervalSeconds", Math.Clamp(value, 1, 3600).ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>The mode used last, or Region where this desktop doesn't offer that mode.</summary>
    public static CaptureMode LastMode
    {
        get => Enum.TryParse<CaptureMode>(Settings.Get("LastMode"), out var m) && Enum.IsDefined(m) && CaptureChoices.Offered(m) ? m : CaptureMode.Region;
        set => Settings.Set("LastMode", value.ToString());
    }

    /// <summary>The stored shortcut text, the default when nothing is stored, or empty when the
    /// user turned the shortcut off.</summary>
    public static string ShortcutText(ShortcutAction action)
    {
        string? stored = Settings.Get("Shortcut." + action);
        // A chord Windows owns, put in the settings file by hand, is never registered.
        if (stored != null && Shortcut.TryParse(stored, out var shortcut) && Shortcut.IsReserved(shortcut)) return Defaults[action];
        return stored ?? Defaults[action];
    }

    /// <summary>The set shortcut as menus show it, for example "Alt+PrtScn", or null when it is off. Another program can
    /// have that key; TrayHost.KeyOf knows.</summary>
    public static string? ShortKey(ShortcutAction action) => Shortcut.TryParse(ShortcutText(action), out var shortcut) ? shortcut.Short : null;

    /// <summary>Whether this key is set for a capture, also when another program has it now. KillerShot's own use of it steps
    /// aside then.</summary>
    public static bool IsCaptureKey(string keys) => Shortcut.TryParse(keys, out var wanted)
        && Defaults.Keys.Any(action => Shortcut.TryParse(ShortcutText(action), out var set) && (set.Modifiers, set.Key) == (wanted.Modifiers, wanted.Key));

    /// <summary>Stores the shortcut; a chord Windows owns (Shortcut.IsReserved) is refused.</summary>
    public static void SetShortcutText(ShortcutAction action, string text)
    {
        if (Shortcut.TryParse(text, out var shortcut) && Shortcut.IsReserved(shortcut)) return;
        Settings.Set("Shortcut." + action, text);
    }

    /// <summary>Open the editor after every capture. Off by default: the clipboard is the point.</summary>
    public static bool OpenEditorAfterCapture
    {
        get => Settings.GetBool("OpenEditorAfterCapture", false);
        set => Settings.SetBool("OpenEditorAfterCapture", value);
    }

    /// <summary>Copy each capture to the clipboard. On by default: the clipboard is the point.</summary>
    public static bool CopyToClipboard
    {
        get => Settings.GetBool("CopyToClipboard", true);
        set => Settings.SetBool("CopyToClipboard", value);
    }

    /// <summary>Save each capture straight to the output folder, with no dialog.</summary>
    public static bool SaveToFolder
    {
        get => Settings.GetBool("SaveToFolder", true);
        set => Settings.SetBool("SaveToFolder", value);
    }

    /// <summary>The output folder, or Windows' own Screenshots folder when none is chosen.</summary>
    public static string OutputFolder
    {
        get => Settings.Get("OutputFolder") is { Length: > 0 } f ? f : OutputFiles.DefaultFolder;
        set => Settings.Set("OutputFolder", value);
    }

    public const string DefaultFileNamePattern = "KillerShot {yyyy}-{MM}-{dd} {HH}{mm}{ss}";

    public static string FileNamePattern
    {
        get => Settings.Get("FileNamePattern") is { Length: > 0 } p ? p : DefaultFileNamePattern;
        set => Settings.Set("FileNamePattern", value);
    }

    /// <summary>"png" or "jpg".</summary>
    public static string Format
    {
        get => Settings.Get("Format") == "jpg" ? "jpg" : "png";
        set => Settings.Set("Format", value == "jpg" ? "jpg" : "png");
    }

    public static int JpegQuality
    {
        get => int.TryParse(Settings.Get("JpegQuality"), out int q) ? Math.Clamp(q, 10, 100) : 90;
        set => Settings.Set("JpegQuality", Math.Clamp(value, 10, 100).ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>Seconds to wait before freezing the desktop, so a menu or hover state can be opened.</summary>
    public static int DelaySeconds
    {
        get => int.TryParse(Settings.Get("DelaySeconds"), out int d) ? Math.Clamp(d, 0, 30) : 0;
        set => Settings.Set("DelaySeconds", Math.Clamp(value, 0, 30).ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>The self timer: seconds to count down before a picture of a scene, 0 when it is off.</summary>
    public static int SceneDelaySeconds
    {
        get => int.TryParse(Settings.Get("SceneDelaySeconds"), out int d) ? Math.Clamp(d, 0, 30) : 0;
        set => Settings.Set("SceneDelaySeconds", Math.Clamp(value, 0, 30).ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>Show the save dialog after each capture.</summary>
    public static bool AskToSave
    {
        get => Settings.GetBool("AskToSave", false);
        set => Settings.SetBool("AskToSave", value);
    }

    public static bool IncludeCursor
    {
        get => Settings.GetBool("IncludeCursor", false);
        set => Settings.SetBool("IncludeCursor", value);
    }

    public static bool PlaySound
    {
        get => Settings.GetBool("PlaySound", false);
        set => Settings.SetBool("PlaySound", value);
    }

    /// <summary>Window mode lets the user click the window to capture instead of taking the
    /// active one.</summary>
    public static bool PickWindow
    {
        get => Settings.GetBool("PickWindow", false);
        set => Settings.SetBool("PickWindow", value);
    }

    /// <summary>A window capture brings the dialogs the window has open over it, and the window
    /// shortcut on a dialog takes the window it belongs to. Off, every window is captured alone.</summary>
    public static bool WindowDialogs
    {
        get => Settings.GetBool("WindowDialogs", true);
        set => Settings.SetBool("WindowDialogs", value);
    }

    public static bool PrintShrink
    {
        get => Settings.GetBool("PrintShrink", true);
        set => Settings.SetBool("PrintShrink", value);
    }

    public static bool PrintEnlarge
    {
        get => Settings.GetBool("PrintEnlarge", false);
        set => Settings.SetBool("PrintEnlarge", value);
    }

    public static bool PrintRotate
    {
        get => Settings.GetBool("PrintRotate", true);
        set => Settings.SetBool("PrintRotate", value);
    }

    /// <summary>Show a notification after each capture.</summary>
    public static bool Notify
    {
        get => Settings.GetBool("NotifyAfterCapture", true);
        set => Settings.SetBool("NotifyAfterCapture", value);
    }
}
