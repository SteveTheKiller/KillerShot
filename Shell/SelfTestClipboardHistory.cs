using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShot.Services;

namespace KillerShot.Shell;

/// <summary>Captures copied while the album is password protected carry the formats that keep
/// them out of Windows clipboard history and the cloud clipboard. Builds the clipboard item
/// without placing it on the clipboard.</summary>
internal static class SelfTestClipboardHistory
{
    internal static bool TryRun(string[] args)
    {
        if (args is not ["--selftest-clipboard-history", var folderArg]) return false;
        string folder = Path.GetFullPath(folderArg);
        Directory.CreateDirectory(folder);
        var report = new List<string>();
        int code = 1;
        try
        {
            Settings.UseFolder(Path.Combine(folder, "settings"));
            CaptureLibrary.UseFolder(Path.Combine(folder, "library"));
            CaptureLibrary.BackgroundWork = false;
            var image = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 0, 0, 255, 255 }, 4);
            byte[] png = ImageOutput.EncodePng(image);

            static bool Excluded(DataObject data, string format) =>
                data.GetDataPresent(format) && data.GetData(format) is MemoryStream stream && stream.ToArray() is [0, 0, 0, 0];

            var hidden = ImageOutput.ClipboardData(png, image, null, keepOutOfHistory: true);
            var shown = ImageOutput.ClipboardData(png, image, null, keepOutOfHistory: false);
            bool hiddenOk = Excluded(hidden, "CanIncludeInClipboardHistory") && Excluded(hidden, "CanUploadToCloudClipboard") && hidden.GetDataPresent("PNG");
            bool shownOk = !shown.GetDataPresent("CanIncludeInClipboardHistory") && !shown.GetDataPresent("CanUploadToCloudClipboard") && shown.GetDataPresent("PNG");
            report.Add($"private_item_excluded={hiddenOk}; ordinary_item_unmarked={shownOk}");
            if (!hiddenOk || !shownOk) throw new InvalidOperationException("The clipboard history exclusion formats are wrong.");

            if (!CaptureLibrary.OpenAuto()) throw new InvalidOperationException(CaptureLibrary.LoadError);
            bool before = ImageOutput.KeepCopiesOutOfHistory;
            CaptureLibrary.SetPassword("clipboard history fixture");
            bool after = ImageOutput.KeepCopiesOutOfHistory;
            report.Add($"unprotected_album_hidden={before}; password_album_hidden={after}");
            if (before || !after) throw new InvalidOperationException("Copies are not kept out of history exactly while the album has a password.");
            report.Add("PASS");
            code = 0;
        }
        catch (Exception error) { report.Add("FAIL: " + error); }
        finally { CaptureLibrary.Close(); }
        File.WriteAllLines(Path.Combine(folder, "clipboard-history-report.txt"), report);
        App.Instance.Shutdown(code);
        return true;
    }
}
