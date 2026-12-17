using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media.Imaging;

namespace KillerShot.Services;

/// <summary>
/// The freedesktop thumbnail cache every Linux file manager shares: a PNG named for the MD5 of the
/// file's URI, under $XDG_CACHE_HOME/thumbnails in one folder per size. The desktop's thumbnailers
/// fill it, so a video another app already showed has a poster here. A thumbnail older than the
/// file is stale and ignored, as the spec says.
/// </summary>
internal static class DesktopThumbnails
{
    private static readonly string[] Sizes = ["xx-large", "x-large", "large", "normal"];

    internal static BitmapSource? Load(string path, int longSide)
    {
        try
        {
            if ((Find(path) ?? Poster(path, longSide)) is not { } cached) return null;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = longSide;
            using (var stream = new FileStream(cached, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                bmp.StreamSource = stream;
                bmp.EndInit();
            }
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }

    /// <summary>
    /// A new recording has no desktop thumbnail yet, so KillerShot draws its first frame through
    /// GStreamer into a cache of its own (never the shared one, whose files carry metadata other
    /// programs check). A poster older than its video is drawn again.
    /// </summary>
    private static string? Poster(string path, int longSide)
    {
        var file = new FileInfo(Path.GetFullPath(path));
        if (!file.Exists) return null;
        int width = Math.Clamp(longSide, 64, 1024);
        string cache = Environment.GetEnvironmentVariable("XDG_CACHE_HOME") is { Length: > 0 } set
            ? set : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache");
        string key = Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(file.FullName + "|" + width))).ToLowerInvariant();
        var poster = new FileInfo(Path.Combine(cache, "KillerShot", "posters", key + ".png"));
        if (poster.Exists && poster.LastWriteTimeUtc >= file.LastWriteTimeUtc) return poster.FullName;
        Directory.CreateDirectory(poster.DirectoryName!);
        string temp = poster.FullName + ".part";
        var start = new System.Diagnostics.ProcessStartInfo("gst-launch-1.0") { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var a in new[] { "-q", "filesrc", $"location={file.FullName}", "!", "decodebin", "!", "videoconvert", "!", "videoscale", "!",
            $"video/x-raw,format=RGB,width={width},pixel-aspect-ratio=1/1", "!", "pngenc", "snapshot=true", "!", "filesink", $"location={temp}" })
            start.ArgumentList.Add(a);
        try
        {
            using var gst = System.Diagnostics.Process.Start(start);
            if (gst == null) return null;
            gst.StandardError.ReadToEndAsync();
            gst.StandardOutput.ReadToEndAsync();
            if (!gst.WaitForExit(15_000)) { gst.Kill(); return null; }
            if (gst.ExitCode != 0 || !File.Exists(temp) || new FileInfo(temp).Length == 0) { File.Delete(temp); return null; }
            File.Move(temp, poster.FullName, overwrite: true);
            return poster.FullName;
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or InvalidOperationException) { return null; }
    }

    private static string? Find(string path)
    {
        var file = new FileInfo(Path.GetFullPath(path));
        if (!file.Exists) return null;
        string uri = new Uri(file.FullName).AbsoluteUri;
        string name = Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(uri))).ToLowerInvariant() + ".png";
        string cache = Environment.GetEnvironmentVariable("XDG_CACHE_HOME") is { Length: > 0 } set
            ? set : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache");
        foreach (string size in Sizes)
        {
            var thumb = new FileInfo(Path.Combine(cache, "thumbnails", size, name));
            if (thumb.Exists && thumb.LastWriteTimeUtc >= file.LastWriteTimeUtc) return thumb.FullName;
        }
        return null;
    }
}
