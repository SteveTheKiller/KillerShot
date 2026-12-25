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
    private const string ScreenshotInterface = "org.freedesktop.portal.Screenshot";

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
        using var bus = await Portal.ConnectAsync().ConfigureAwait(false);
        string token = Portal.Token();
        // A first capture can wait on the desktop's own permission prompt.
        var results = await Portal.RequestScreenAsync(bus, token, Call(bus, token), TimeSpan.FromSeconds(60)).ConfigureAwait(false);
        if (!results.TryGetValue("uri", out var uri) || !Uri.TryCreate(uri.GetString(), UriKind.Absolute, out var address) || !address.IsFile)
            throw new InvalidOperationException("The desktop's screenshot came back without a file.");
        return address.LocalPath;
    }

    private static MessageBuffer Call(DBusConnection bus, string token)
    {
        var w = bus.GetMessageWriter();
        try
        {
            w.WriteMethodCallHeader(Portal.Bus, Portal.Path, ScreenshotInterface, "Screenshot", "sa{sv}", MessageFlags.None);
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
