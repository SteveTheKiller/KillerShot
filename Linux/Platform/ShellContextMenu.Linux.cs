using KillerFamily.Shell;

namespace KillerShot.Files;

/// <summary>
/// Properties and "show in its folder" on Linux: the desktop's file manager does both (Kit/FolderView.cs).
/// Linux has no shell context menu, so the Windows menu's entry is left out of the Files menu.
/// </summary>
public static class ShellContextMenu
{
    /// <summary>What to say when one of these comes back false.</summary>
    internal static string Missing => string.Format(Services.LocaleManager.Loc("Str_Handoff_AppMissing"), Services.LocaleManager.Loc("Str_Tab_Explorer"));

    /// <summary>True when the file manager took the request; false with no file manager on the bus.</summary>
    public static Task<bool> ShowProperties(string path) => FolderView.Properties(path);

    /// <summary>Opens a folder, or the folder a file is in with the file selected. False when nothing on this desktop
    /// opens folders.</summary>
    public static Task<bool> ShowInFolder(string path) => FolderView.Show(path);
}
