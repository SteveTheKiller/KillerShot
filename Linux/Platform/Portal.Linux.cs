using Tmds.DBus.Protocol;

namespace KillerShot.Capture;

/// <summary>The person said no in the desktop's own dialog.</summary>
internal sealed class PortalCancelledException(string message = "Cancelled on the desktop.") : InvalidOperationException(message);

/// <summary>The desktop said no by itself, or nothing in time.</summary>
internal sealed class PortalRefusedException(string message) : InvalidOperationException(message);

/// <summary>
/// One desktop portal request (org.freedesktop.portal.Request): the portal answers a call through a
/// Response signal on a request object named from the caller's bus name and a token, so the signal is
/// watched before the call goes out and a fast answer cannot slip past.
/// </summary>
internal static class Portal
{
    public const string Bus = "org.freedesktop.portal.Desktop", Path = "/org/freedesktop/portal/desktop";
    private const string RequestInterface = "org.freedesktop.portal.Request";

    /// <summary>A new token for handle_token or session_handle_token.</summary>
    public static string Token() => "killershot" + Guid.NewGuid().ToString("N");

    /// <summary>Sends <paramref name="call"/> (which must carry <paramref name="token"/> as its
    /// handle_token) and returns the response's results. Throws InvalidOperationException when the
    /// person cancels, the desktop refuses, or nothing answers within <paramref name="wait"/>.</summary>
    public static async Task<Dictionary<string, VariantValue>> RequestAsync(DBusConnection bus, string token, MessageBuffer call, TimeSpan wait)
    {
        // The request path needs this caller's bus name, so the connection must be one of our own
        // (the shared session connection has none until its first call).
        string sender = (bus.UniqueName ?? throw new InvalidOperationException("The session bus gave no name.")).TrimStart(':').Replace('.', '_');
        string request = $"{Path}/request/{sender}/{token}";
        var done = new TaskCompletionSource<(uint Code, Dictionary<string, VariantValue> Results)>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watch = await bus.AddMatchAsync(
            new MatchRule { Type = MessageType.Signal, Path = request, Interface = RequestInterface, Member = "Response" },
            static (m, _) => { var r = m.GetBodyReader(); return (r.ReadUInt32(), r.ReadDictionaryOfStringToVariantValue()); },
            answer => { if (answer.HasValue) done.TrySetResult(answer.Value); }, emitOnCapturedContext: false).ConfigureAwait(false);
        await bus.CallMethodAsync(call).ConfigureAwait(false);
        var finished = await Task.WhenAny(done.Task, Task.Delay(wait)).ConfigureAwait(false);
        if (finished != done.Task) throw new PortalRefusedException("The desktop did not answer.");
        var (code, results) = await done.Task.ConfigureAwait(false);
        if (code == 1) throw new PortalCancelledException();
        if (code != 0) throw new PortalRefusedException("The desktop refused.");
        return results;
    }

    /// <summary>The same for a request to see the screen. The person reads why it failed, so that is in the app's language.</summary>
    public static async Task<Dictionary<string, VariantValue>> RequestScreenAsync(DBusConnection bus, string token, MessageBuffer call, TimeSpan wait)
    {
        try { return await RequestAsync(bus, token, call, wait).ConfigureAwait(false); }
        catch (PortalCancelledException) { throw new PortalCancelledException(Services.LocaleManager.Loc("Str_Cap_PortalCancelled")); }
        catch (PortalRefusedException error) { throw new InvalidOperationException(Services.LocaleManager.Loc("Str_Cap_PortalRefused"), error); }
    }

    /// <summary>KillerShot's app id, which is also its desktop file's name.</summary>
    public const string AppId = "net.thekiller.KillerShot";

    /// <summary>A connection of KillerShot's own to the session bus, connected and registered with the
    /// portal under <see cref="AppId"/>. Some portals (GlobalShortcuts on GNOME) refuse a program
    /// that has no app id, and a program not started from a desktop file has none until it says so.</summary>
    public static async Task<DBusConnection> ConnectAsync()
    {
        var bus = new DBusConnection(DBusAddress.Session ?? throw new InvalidOperationException("No session bus."));
        try
        {
            await bus.ConnectAsync().ConfigureAwait(false);
            EnsureDesktopFile();
            try { await bus.CallMethodAsync(Register(bus)).ConfigureAwait(false); }
            catch (DBusErrorReplyException) { }   // a portal older than the host registry (1.19) or one that knows us already
            return bus;
        }
        catch { bus.Dispose(); throw; }
    }

    private static MessageBuffer Register(DBusConnection bus)
    {
        var w = bus.GetMessageWriter();
        try
        {
            w.WriteMethodCallHeader(Bus, Path, "org.freedesktop.host.portal.Registry", "Register", "sa{sv}", MessageFlags.None);
            w.WriteString(AppId);
            w.WriteDictionaryEnd(w.WriteDictionaryStart());
            return w.CreateMessage();
        }
        finally { w.Dispose(); }
    }

    /// <summary>
    /// The portal accepts an app id only when a desktop file of that name is installed. A package puts
    /// one in /usr/share/applications; a copy run from a folder writes its own to the person's
    /// applications folder, pointing at itself, so its shortcuts and permissions work the same way. That
    /// one follows the copy when it's moved, and goes once a package has its own, whose menu entry it
    /// would hide. A file the person changed is left alone. The dock's right-click list is in it too, so the app
    /// also calls this as it starts.
    /// </summary>
    internal static void EnsureDesktopFile()
    {
        string home = Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } h ? h
            : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        var dirs = (Environment.GetEnvironmentVariable("XDG_DATA_DIRS") is { Length: > 0 } d ? d : "/usr/local/share:/usr/share")
            .Split(':', StringSplitOptions.RemoveEmptyEntries)
            // Some desktops search the person's own folder here too, and the file in it is no package's.
            .Where(dir => System.IO.Path.TrimEndingDirectorySeparator(dir) != System.IO.Path.TrimEndingDirectorySeparator(home));
        using var packaged = new StreamReader(typeof(App).Assembly.GetManifestResourceStream("KillerShot.desktop")!);
        using var icon = new MemoryStream();
        using (var picture = typeof(App).Assembly.GetManifestResourceStream("killershot.png")!) picture.CopyTo(icon);
        MenuEntry.Keep(home, dirs, packaged.ReadToEnd(), App.LaunchCommandLine(), icon.ToArray());
    }

    /// <summary>A string or object path result as text.</summary>
    public static string? Text(VariantValue value) => value.Type switch
    {
        VariantValueType.String => value.GetString(),
        VariantValueType.ObjectPath => value.GetObjectPathAsString(),
        _ => null,
    };
}
