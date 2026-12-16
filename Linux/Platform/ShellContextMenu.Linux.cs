using Tmds.DBus.Protocol;

namespace KillerShot.Files;

/// <summary>
/// The Files tab's Properties on Linux: the desktop's file manager shows them, through the
/// org.freedesktop.FileManager1 interface that Nautilus, Dolphin, Nemo, Thunar and Caja share.
/// Linux has no shell context menu, so the Windows menu's entry is left out of the Files menu.
/// </summary>
public static class ShellContextMenu
{
    /// <summary>True when the file manager took the request; false with no file manager on the bus.</summary>
    public static bool ShowProperties(string path)
    {
        try
        {
            string uri = new Uri(Path.GetFullPath(path)).AbsoluteUri;
            return Task.Run(async () =>
            {
                var bus = DBusConnection.Session;
                await bus.ConnectAsync().ConfigureAwait(false);
                await bus.CallMethodAsync(Request(bus, uri)).ConfigureAwait(false);
                return true;
            }).Wait(TimeSpan.FromSeconds(3));
        }
        catch { return false; }
    }

    private static MessageBuffer Request(DBusConnection bus, string uri)
    {
        var w = bus.GetMessageWriter();
        try
        {
            w.WriteMethodCallHeader("org.freedesktop.FileManager1", "/org/freedesktop/FileManager1",
                "org.freedesktop.FileManager1", "ShowItemProperties", "ass", MessageFlags.None);
            w.WriteArray(new[] { uri });
            w.WriteString("");
            return w.CreateMessage();
        }
        finally { w.Dispose(); }
    }
}
