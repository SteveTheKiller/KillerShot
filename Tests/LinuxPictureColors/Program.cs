using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Text;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using SkiaSharp;

// A picture with a color profile, such as a phone's wide-gamut photo, opens in the colors it was made with, as on Windows. It
// reads pictures this test makes through the built Linux app and opens no window. Run it on Linux:
//   dotnet LinuxPictureColors.dll <folder with KillerShot.dll>
internal static class Program
{
    private static int _failed;

    // The same orange in Display P3 and in sRGB, worked out from the two standards' primaries.
    private static readonly byte[] Stored = [200, 100, 50], Meant = [215, 93, 31];

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]), work = Directory.CreateTempSubdirectory("kst-colors").FullName;
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
        var app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        AppBuilder.Configure<Application>().UseSkia().UseHarfBuzz().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).SetupWithoutStarting();
        var output = Parts.Need(app.GetType("KillerShot.Services.ImageOutput"));
        var preview = Parts.Need(app.GetType("KillerShot.Files.ImageOrientation"));
        var load = Parts.Need(output.GetMethod("Load", [typeof(string)]));
        Bitmap Open(string file) => (Bitmap)Parts.Need(load.Invoke(null, [file]));

        using var p3 = SKColorSpace.CreateRgb(SKColorSpaceTransferFn.Srgb, SKColorSpaceXyz.DisplayP3);
        string png = Make("wide.png", SKEncodedImageFormat.Png, p3), jpeg = Make("wide.jpg", SKEncodedImageFormat.Jpeg, p3), clear = Make("clear.png", SKEncodedImageFormat.Png, p3, 128);
        string plain = Make("plain.png", SKEncodedImageFormat.Png, null);
        Same("a PNG with a wide profile opens in the colors it means", Open(png), Meant, 1);
        Same("a JPEG with one too", Open(jpeg), Meant, 4);
        Same("a see-through one keeps how clear it is", Open(clear), Meant, 2, 128);
        Same("a picture with no profile is left alone", Open(plain), Stored, 0);

        // Zeros where the profile was: it can't be read, so the stored colors are all there is.
        byte[] broken = File.ReadAllBytes(jpeg);
        int at = broken.AsSpan().IndexOf("ICC_PROFILE"u8);
        broken.AsSpan(at + 14, 200).Clear();
        File.WriteAllBytes(Path.Combine(work, "broken.jpg"), broken);
        Same("one whose profile is damaged opens as stored", Open(Path.Combine(work, "broken.jpg")), Stored, 4);

        Same("the preview in Files and in scenes shows them too", (Bitmap)Parts.Need(Parts.RunStatic(preview, "Load", png, 32, false)), Meant, 1);
        Same("a tile in a long listing skips that", (Bitmap)Parts.Need(Parts.RunStatic(preview, "Load", png, 32, true)), Stored, 1);

        Directory.Delete(work, true);
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed == 0 ? 0 : 1;

        string Make(string name, SKEncodedImageFormat format, SKColorSpace? space, byte alpha = 255)
        {
            using var picture = new SKBitmap(new SKImageInfo(64, 48, SKColorType.Rgba8888, alpha == 255 ? SKAlphaType.Opaque : SKAlphaType.Unpremul, space));
            byte[] pixels = [.. Enumerable.Repeat<byte[]>([.. Stored, alpha], 64 * 48).SelectMany(p => p)];
            Marshal.Copy(pixels, 0, picture.GetPixels(), pixels.Length);
            using var image = SKImage.FromBitmap(picture);
            using var data = image.Encode(format, 100);
            string file = Path.Combine(work, name);
            File.WriteAllBytes(file, data.ToArray());
            bool tagged = Encoding.Latin1.GetString(data.ToArray()) is var text && (text.Contains("iCCP") || text.Contains("ICC_PROFILE"));
            if (tagged != (space != null)) throw new InvalidOperationException($"{name} was made {(tagged ? "with" : "without")} a color profile");
            return file;
        }
    }

    private static unsafe void Same(string what, Bitmap picture, byte[] rgb, int off, byte alpha = 255)
    {
        // Read back as straight BGRA, whichever way the app keeps it.
        var there = new byte[picture.PixelSize.Width * picture.PixelSize.Height * 4];
        fixed (byte* p = there) picture.CopyPixels(new PixelRect(picture.PixelSize), (IntPtr)p, there.Length, picture.PixelSize.Width * 4);
        int middle = (picture.PixelSize.Height / 2 * picture.PixelSize.Width + picture.PixelSize.Width / 2) * 4;
        double a = there[middle + 3], scale = picture.AlphaFormat == Avalonia.Platform.AlphaFormat.Premul && a > 0 ? 255 / a : 1;
        int[] got = [.. new[] { 2, 1, 0 }.Select(c => (int)Math.Round(there[middle + c] * scale))];
        bool good = got.Zip(rgb).All(c => Math.Abs(c.First - c.Second) <= off) && a == alpha;
        Console.WriteLine($"{(good ? "PASS" : "FAIL")} {what} ({string.Join(' ', got)}, opacity {a}, for {string.Join(' ', rgb)})");
        if (!good) _failed++;
    }
}
