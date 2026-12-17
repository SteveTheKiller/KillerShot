using SkiaSharp;
using Tmds.DBus.Protocol;

namespace KillerShot.Capture;

/// <summary>
/// Screen capture on a Wayland desktop. Wayland gives no program the screen's pixels directly, so
/// the picture comes from the desktop portal's Screenshot call (org.freedesktop.portal.Screenshot)
/// without its own dialog, and KillerShot's selector then works on that still as it does on a frozen
/// X11 or Windows desktop. The portal hands back a file; it is read and deleted, since the person
/// asked for a capture in KillerShot's library and not a second copy in their Pictures folder.
/// </summary>
internal static class ScreenshotPortal
{
    private const string Bus = "org.freedesktop.portal.Desktop", Path = "/org/freedesktop/portal/desktop";
    private const string ScreenshotInterface = "org.freedesktop.portal.Screenshot", RequestInterface = "org.freedesktop.portal.Request";

    /// <summary>The whole desktop as BGRA rows. Throws InvalidOperationException with a sentence the
    /// person can act on when no portal answers or the desktop refuses.</summary>
    public static (int Width, int Height, byte[] Pixels) Grab()
    {
        string file;
        try { file = Task.Run(RequestAsync).GetAwaiter().GetResult(); }
        catch (InvalidOperationException) { throw; }
        catch (Exception error)
        {
            throw new InvalidOperationException(Services.LocaleManager.Loc("Str_Cap_PortalMissing") + " (" + error.Message + ")", error);
        }
        try
        {
            using var decoded = SKBitmap.Decode(file) ?? throw new InvalidOperationException("The desktop's screenshot could not be read.");
            using var bgra = decoded.ColorType == SKColorType.Bgra8888 && decoded.AlphaType != SKAlphaType.Unpremul ? null : decoded.Copy(SKColorType.Bgra8888);
            var source = bgra ?? decoded;
            int w = source.Width, h = source.Height;
            var pixels = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
                System.Runtime.InteropServices.Marshal.Copy(source.GetPixels() + y * source.RowBytes, pixels, y * w * 4, w * 4);
            for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 0xFF;
            return (w, h, pixels);
        }
        finally
        {
            try { File.Delete(file); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    private static async Task<string> RequestAsync()
    {
        // A connection of its own: the request path needs this caller's bus name before the call, and
        // the shared session connection has none until its first call (and refuses ConnectAsync).
        using var bus = new DBusConnection(DBusAddress.Session ?? throw new InvalidOperationException("No session bus."));
        await bus.ConnectAsync().ConfigureAwait(false);
        string token = "killershot" + Guid.NewGuid().ToString("N");
        // The portal answers on a request object named from the caller and the token, watched before
        // the call so a fast answer cannot arrive first.
        string sender = (bus.UniqueName ?? throw new InvalidOperationException("The session bus gave no name.")).TrimStart(':').Replace('.', '_');
        string request = $"{Path}/request/{sender}/{token}";
        var done = new TaskCompletionSource<(uint Code, Dictionary<string, VariantValue> Results)>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watch = await bus.AddMatchAsync(
            new MatchRule { Type = MessageType.Signal, Path = request, Interface = RequestInterface, Member = "Response" },
            static (m, _) => { var r = m.GetBodyReader(); return (r.ReadUInt32(), r.ReadDictionaryOfStringToVariantValue()); },
            (Exception? lost, (uint Code, Dictionary<string, VariantValue> Results) answer, object? _, object? _) =>
            {
                if (lost != null) done.TrySetException(lost);
                else done.TrySetResult(answer);
            }, null, null, false, ObserverFlags.None).ConfigureAwait(false);
        await bus.CallMethodAsync(Call(bus, token)).ConfigureAwait(false);
        var finished = await Task.WhenAny(done.Task, Task.Delay(TimeSpan.FromSeconds(30))).ConfigureAwait(false);
        if (finished != done.Task) throw new InvalidOperationException("The desktop did not finish the screenshot.");
        var (code, results) = await done.Task.ConfigureAwait(false);
        if (code != 0) throw new InvalidOperationException(code == 1 ? "The screenshot was cancelled." : "The desktop refused the screenshot.");
        if (!results.TryGetValue("uri", out var uri) || !Uri.TryCreate(uri.GetString(), UriKind.Absolute, out var address) || !address.IsFile)
            throw new InvalidOperationException("The desktop's screenshot came back without a file.");
        return address.LocalPath;
    }

    private static MessageBuffer Call(DBusConnection bus, string token)
    {
        var w = bus.GetMessageWriter();
        try
        {
            w.WriteMethodCallHeader(Bus, Path, ScreenshotInterface, "Screenshot", "sa{sv}", MessageFlags.None);
            w.WriteString("");
            var start = w.WriteDictionaryStart();
            w.WriteDictionaryEntryStart();
            w.WriteString("handle_token");
            w.WriteVariantString(token);
            w.WriteDictionaryEntryStart();
            w.WriteString("interactive");
            w.WriteVariantBool(false);
            w.WriteDictionaryEnd(start);
            return w.CreateMessage();
        }
        finally { w.Dispose(); }
    }
}
