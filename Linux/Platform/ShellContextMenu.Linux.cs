using Tmds.DBus.Protocol;

namespace KillerShot.Files;

/// <summary>
/// Properties and "show in its folder" on Linux: the desktop's file manager does both, through the
/// org.freedesktop.FileManager1 interface that Nautilus, Dolphin, Nemo, Thunar and Caja share.
/// Linux has no shell context menu, so the Windows menu's entry is left out of the Files menu.
/// </summary>
public static class ShellContextMenu
{
    /// <summary>What to say when one of these comes back false.</summary>
    internal static string Missing => string.Format(Services.LocaleManager.Loc("Str_Handoff_AppMissing"), Services.LocaleManager.Loc("Str_Tab_Explorer"));

    /// <summary>True when the file manager took the request; false with no file manager on the bus.</summary>
    public static Task<bool> ShowProperties(string path) => Task.Run(() => Ask("ShowItemProperties", path));

    /// <summary>Opens a folder, or the folder a file is in with the file selected. With no file
    /// manager on the bus, the desktop's own program for folders opens it without the selection.
    /// False when nothing on this desktop opens folders.</summary>
    public static Task<bool> ShowInFolder(string path) => Task.Run(async () =>
    {
        try
        {
            bool folder = Directory.Exists(path);
            if (await Ask(folder ? "ShowFolders" : "ShowItems", path).ConfigureAwait(false)) return true;
            string open = folder ? path : Path.GetDirectoryName(Path.GetFullPath(path)) ?? "/";
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(open) { UseShellExecute = true })?.Dispose();
            return true;
        }
        catch { return false; }
    });

    private static async Task<bool> Ask(string method, string path)
    {
        try
        {
            string uri = new Uri(Path.GetFullPath(path)).AbsoluteUri;
            await Send().WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
            return true;

            async Task Send()
            {
                var bus = DBusConnection.Session;
                await bus.ConnectAsync().ConfigureAwait(false);
                await bus.CallMethodAsync(Request(bus, method, uri)).ConfigureAwait(false);
            }
        }
        // One that has not answered yet is still starting and has the request. One that is not there answers with an error at once.
        catch (TimeoutException) { return true; }
        catch { return false; }
    }

    private static MessageBuffer Request(DBusConnection bus, string method, string uri)
    {
        var w = bus.GetMessageWriter();
        try
        {
            w.WriteMethodCallHeader("org.freedesktop.FileManager1", "/org/freedesktop/FileManager1",
                "org.freedesktop.FileManager1", method, "ass", MessageFlags.None);
            w.WriteArray(new[] { uri });
            w.WriteString("");
            return w.CreateMessage();
        }
        finally { w.Dispose(); }
    }
}
