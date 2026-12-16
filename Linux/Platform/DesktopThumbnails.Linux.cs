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
            if (Find(path) is not { } cached) return null;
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
