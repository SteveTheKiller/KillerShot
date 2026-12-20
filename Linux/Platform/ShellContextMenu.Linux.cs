using Tmds.DBus.Protocol;

namespace KillerShot.Files;

/// <summary>
/// Properties and "show in its folder" on Linux: the desktop's file manager does both, through the
/// org.freedesktop.FileManager1 interface that Nautilus, Dolphin, Nemo, Thunar and Caja share.
/// Linux has no shell context menu, so the Windows menu's entry is left out of the Files menu.
/// </summary>
public static class ShellContextMenu
{
    /// <summary>True when the file manager took the request; false with no file manager on the bus.</summary>
    public static bool ShowProperties(string path) => Ask("ShowItemProperties", path);

    /// <summary>Opens a folder, or the folder a file is in with the file selected. With no file
    /// manager on the bus, the desktop's own program for folders opens it without the selection.
    /// The window does not wait: a file manager can take seconds to start.</summary>
    public static void ShowInFolder(string path) => Task.Run(() =>
    {
        try
        {
            bool folder = Directory.Exists(path);
            if (Ask(folder ? "ShowFolders" : "ShowItems", path)) return;
            string open = folder ? path : Path.GetDirectoryName(Path.GetFullPath(path)) ?? "/";
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(open) { UseShellExecute = true })?.Dispose();
        }
        catch { }   // nothing on this desktop opens folders
    });

    private static bool Ask(string method, string path)
    {
        try
        {
            string uri = new Uri(Path.GetFullPath(path)).AbsoluteUri;
            // One that has not answered yet is still starting and has the request. One that is not there answers with an error at once.
            Task.Run(async () =>
            {
                var bus = DBusConnection.Session;
                await bus.ConnectAsync().ConfigureAwait(false);
                await bus.CallMethodAsync(Request(bus, method, uri)).ConfigureAwait(false);
            }).Wait(TimeSpan.FromSeconds(3));
            return true;
        }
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
