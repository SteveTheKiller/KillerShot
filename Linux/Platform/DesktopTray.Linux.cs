using System.IO;
using Avalonia.Threading;
using Tmds.DBus.Protocol;

namespace KillerShot.Shell;

/// <summary>
/// Whether the desktop shows icons from apps. Something on the session bus owns the tray's watcher then. Plain GNOME has none
/// until its AppIndicator extension is on, and a window that hid there could only come back through a second start.
/// </summary>
internal static class DesktopTray
{
    private const string Bus = "org.freedesktop.DBus", Watcher = "org.kde.StatusNotifierWatcher";
    private static bool _watching;

    internal static bool Available { get; private set; }

    /// <summary>Raised on the UI thread when the tray has been away for five seconds, or when none has come half a minute
    /// after the start. A desktop shell that only restarts is back sooner, and Avalonia puts the icon back with it. At
    /// sign-in the shell can start after KillerShot.</summary>
    internal static event Action? Gone;

    /// <summary>Asks whether a tray is there, and hears of it coming and going. Calling this again does nothing.</summary>
    internal static void Watch()
    {
        if (_watching) return;
        _watching = true;
        DispatcherTimer.RunOnce(() => { if (!Available) Gone?.Invoke(); }, TimeSpan.FromSeconds(30));
        _ = Task.Run(Listen);
    }

    private static async Task Listen()
    {
        try
        {
            if (DBusAddress.Session is not { } address) return;
            var bus = new DBusConnection(address);   // for as long as the app runs
            await bus.ConnectAsync();
            await bus.AddMatchAsync(
                new MatchRule { Type = MessageType.Signal, Sender = Bus, Interface = Bus, Member = "NameOwnerChanged", Arg0 = Watcher },
                static (Message message, object? _) =>
                {
                    var reader = message.GetBodyReader();
                    reader.ReadString();
                    reader.ReadString();
                    return reader.ReadString().Length > 0;   // its new owner
                },
                static (Notification<bool> change) => { if (change.HasValue) Heard(change.Value); },
                emitOnCapturedContext: false);
            Heard(await bus.CallMethodAsync(Asking(bus), static (Message message, object? _) => message.GetBodyReader().ReadBool()));
        }
        catch (Exception error) when (error is DBusExceptionBase or IOException or System.Net.Sockets.SocketException or InvalidOperationException)
        {
            System.Diagnostics.Trace.WriteLine(error.Message);   // no session bus, so no tray either
        }

        static MessageBuffer Asking(DBusConnection bus)
        {
            using var writer = bus.GetMessageWriter();
            writer.WriteMethodCallHeader(Bus, "/org/freedesktop/DBus", Bus, "NameHasOwner", "s");
            writer.WriteString(Watcher);
            return writer.CreateMessage();
        }
    }

    private static void Heard(bool there) => Dispatcher.UIThread.Post(() =>
    {
        bool left = Available && !there;
        Available = there;
        if (left) DispatcherTimer.RunOnce(() => { if (!Available) Gone?.Invoke(); }, TimeSpan.FromSeconds(5));
    });
}
