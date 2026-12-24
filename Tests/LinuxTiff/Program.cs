using System.Buffers.Binary;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using SkiaSharp;

// TIFF pictures open on Linux as on Windows, whichever way they are packed. The files below were made with libtiff, or written
// tag by tag where it has no way to, so nothing here depends on KillerShot's own reader. It reads them through the built Linux
// app and opens no window. Run it on Linux:
//   dotnet LinuxTiff.dll <folder with KillerShot.dll> [folder with more .tif files, each beside a .png that shows the same]
internal static class Program
{
    private static int _failed;
    private static MethodInfo _load = null!;

    // What the pictures show: these colors, their gray, or for a fax rows of white and black runs, white first.
    private static (int R, int G, int B) Color(int x, int y) => (x * 19 % 256, y * 27 % 256, (x + y) * 11 % 256);
    private static (int, int, int) Gray(int x, int y) { var (r, g, b) = Color(x, y); int v = (r * 19595 + g * 38470 + b * 7471 + 0x8000) >> 16; return (v, v, v); }
    private static readonly int[][] Runs = [[0, 3, 70, 1, 9, 217], [12, 64, 5, 128, 2, 89], [300], [1, 299], [5, 5, 90, 33, 1, 1, 2, 163], [6, 5, 88, 34, 1, 2, 1, 163], [130, 17, 153]];
    private static (int, int, int) Fax(int x, int y)
    {
        int run = 0;
        for (int end = Runs[y][0]; end <= x; end += Runs[y][run]) run++;
        return run % 2 == 1 ? (0, 0, 0) : (255, 255, 255);
    }

    private static readonly (string What, int W, int H, Func<int, int, (int, int, int)> Shows, string File)[] Files =
    [
        ("LZW with a predictor", 13, 9, Color, "SUkqAFoAAACAACBBMAAuCQaCweFQmGQiHQsFgANw+GxCLRWMREbBaLxSPR2IAAoiGQRmSx4AGwWSeWSaCgBDjeWx+XQ4AKIhTOdQ0AL0mzuaUEANgsUCgQEACwAAAQMAAQAAAA0AAAABAQMAAQAAAAkAAAACAQMAAwAAAOQAAAADAQMAAQAAAAUAAAAGAQMAAQAAAAIAAAARAQQAAQAAAAgAAAAVAQMAAQAAAAMAAAAWAQMAAQAAAAkAAAAXAQQAAQAAAFEAAAAcAQMAAQAAAAEAAAA9AQMAAQAAAAIAAAAAAAAACAAIAAgA"),
        ("Deflate with a predictor", 13, 9, Color, "SUkqADwAAAB4nGNgYBBm4CaIGKS5iVJmJkaUskBFopTl6BClrN2cKGWLnIhStteXKGU3IohRBgBVtBIBCwAAAQMAAQAAAA0AAAABAQMAAQAAAAkAAAACAQMAAwAAAMYAAAADAQMAAQAAAAgAAAAGAQMAAQAAAAIAAAARAQQAAQAAAAgAAAAVAQMAAQAAAAMAAAAWAQMAAQAAAAkAAAAXAQQAAQAAADQAAAAcAQMAAQAAAAEAAAA9AQMAAQAAAAIAAAAAAAAACAAIAAgA"),
        ("PackBits in gray", 13, 9, Gray, "SUkqAIYAAAAMAAcOFRwjKjE3PkVMUwwRGB8mLTQ7QklQVl1kDCIpMDc+RUxTWmFobnUMMzpBSE9WXWRrcnmAhwxES1JZYGdudXyDipGYDFZcY2pxeH+GjZSboqkMZ250e4KJkJeepayzugx4f4aNk5qhqK+2vcTLDImQl56lq7K5wMfO1dwJAAABAwABAAAADQAAAAEBAwABAAAACQAAAAIBAwABAAAACAAAAAMBAwABAAAABYAAAAYBAwABAAAAAQAAABEBBAABAAAACAAAABYBAwABAAAACQAAABcBBAABAAAAfgAAABwBAwABAAAAAQAAAAAAAAA="),
        ("tiles", 13, 9, Color, "TU0AKgAAATR42u3KIa7kIAAAUPyXJGNQY1DVNNhqKnA4BJYgcHgIspZUklRh6icgx+MQX3KQddsTrNunHwAAgh8MXhS8GVgkWC3YAtgTEAWoBkwHbgIP/kI/EL0welO0MLRKtFm0ByQSUgWZhlxHfqLj+eQFyRuThZKVkU2S3RIRiErEFOIa8Z0ck5zP52/IF8xXyjfGd8mF5Spwk7gr3Dd+dH5Ofj1fL1CvWG9U70wLqZXVJmiXtC/6aPrs+pr6fn5cYdxw3GkULCoZjY0uRJ/iUeLZ4tXjPePn+XmDecdZ0KxYNjI7m33IR8pnyVfLd8+fmb/PrzusAldFq2HVyeptPUI9U71KvVv99PqdtT9/CDgUHoYOx4aX47DjDONK4y7j08a3jz7HL/jv3/gDRXKXvQAACgEAAAQAAAABAAAADQEBAAQAAAABAAAACQECAAMAAAADAAABsgEDAAMAAAABAAgAAAEGAAMAAAABAAIAAAEVAAMAAAABAAMAAAFCAAMAAAABABAAAAFDAAMAAAABABAAAAFEAAQAAAABAAAACAFFAAQAAAABAAABKwAAAAAACAAIAAg="),
        ("a plane for each color", 13, 9, Color, "TU0AKgAAAHB42mMQVrP0iS9qnbF638UnDHTiAACJhjQbeNpjYEAC0sjADBkEIoMcZNCODBYhg73I4AYyAAAznjFdeNpj4BZT1DF38o1IzqtsQWb3I7NnIbOXIrM3ILN3I7OPIbMvIrPvAACdCDJHAAAJAQAABAAAAAEAAAANAQEABAAAAAEAAAAJAQIAAwAAAAMAAADiAQMAAwAAAAEACAAAAQYAAwAAAAEAAgAAAREABAAAAAMAAADoARUAAwAAAAEAAwAAARcABAAAAAMAAAD0ARwAAwAAAAEAAgAAAAAAAAAIAAgACAAAAAgAAAAhAAAAQgAAABkAAAAhAAAALQ=="),
        ("16 bits a color", 13, 9, Color, "TU0AKgAAAgh42hXSoc7rIBgA0M9PksygZqqqabDVVOBwCCxB4PAQZC2pJKnC1C8g53GIX/IgN/c8wwH4DyGA12tZAN5vSgE+H8YA1lVKgG2zFmDfQwA4jpQAhCgFQKnWAIzpHcC5OQG8B8D49UII4/d7WTD+fCjFeF0Zw3jbpMR4363F+DhCwFiIlDBWqhSMjWkNY+d6x9j7OTE+TwBC3m+ECPl8loWQdaWUkG1jjJB9l5KQ47CWECFCIESplAgxphRCnGuNEO97J+Q85yTkugA4/3wQ4nxdl4XzbaOU831njPPjkJJzIazlXKkQODcmJc6dK4Vz71vj/Dx75/y65uT8vgG0XleEtN62ZdF63ynV+jgY01oIKbVWylqtjQlBa+dS0tr7UrQ+z9a0vq7etb7vObV+HoAYtw2hGPd9WWI8DkpjFIKxGJWSMkZjrI3RuRBi9D6lGM+zlBivq7UY77v3GJ9nzhi/X4Cc9x2hnI9jWXIWgtKclWIsZ2OkzNk5a3P2PoSczzOlnK+rlJzvu7Wcn6f3nL/fOXP+/QBqPQ6EahViWWpVitJajWGsVuekrNV7a2s9zxBqva6Uar3vUmp9ntZq/X57r/X3m7PW/1fGEAKhMZRaljGMoXQM5xgbw3spxzhPa8e4rhDGuO+UxnieUsb4flsb4/frfYze5xzj7+8fPcEviAAIAQAABAAAAAEAAAANAQEABAAAAAEAAAAJAQIAAwAAAAMAAAJuAQMAAwAAAAEACAAAAQYAAwAAAAEAAgAAAREABAAAAAEAAAAIARUAAwAAAAEAAwAAARcABAAAAAEAAAIAAAAAAAAQABAAEA=="),
        ("JPEG", 16, 16, (_, _) => (200, 100, 50), "SUkqADwAAAD/2P/AABEIABAAEANSEQBHEQBCEQD/2gAMA1IARwBCAAA/AP0grw+vzHooooooooor/9kACwAAAQMAAQAAABAAAAABAQMAAQAAABAAAAACAQMAAwAAAMYAAAADAQMAAQAAAAcAAAAGAQMAAQAAAAIAAAARAQQAAQAAAAgAAAAVAQMAAQAAAAMAAAAWAQMAAQAAABAAAAAXAQQAAQAAADMAAAAcAQMAAQAAAAEAAABbAQcAIQEAAMwAAAAAAAAACAAIAAgA/9j/2wBDAAIBAQEBAQIBAQECAgICAgQDAgICAgUEBAMEBgUGBgYFBgYGBwkIBgcJBwYGCAsICQoKCgoKBggLDAsKDAkKCgr/xAAfAAABBQEBAQEBAQAAAAAAAAAAAQIDBAUGBwgJCgv/xAC1EAACAQMDAgQDBQUEBAAAAX0BAgMABBEFEiExQQYTUWEHInEUMoGRoQgjQrHBFVLR8CQzYnKCCQoWFxgZGiUmJygpKjQ1Njc4OTpDREVGR0hJSlNUVVZXWFlaY2RlZmdoaWpzdHV2d3h5eoOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4eLj5OXm5+jp6vHy8/T19vf4+fr/2Q=="),
        ("fax, group 3", 300, 7, Fax, "SUkqAEAAAAAAGAPIcRdWACah9mpyNfasAE1BbBUABNU3LAATU8A8MoSQ/IUABNSwDwLiadSFAATUMjrDIAwAAAkAAAEDAAEAAAAsAQAAAQEDAAEAAAAHAAAAAgEDAAEAAAABAAAAAwEDAAEAAAADAAAABgEDAAEAAAABAAAAEQEEAAEAAAAIAAAAFgEDAAEAAAAHAAAAFwEEAAEAAAA3AAAAHAEDAAEAAAABAAAAAAAAAA=="),
        ("fax, group 3 in two dimensions", 300, 7, Fax, "SUkqADwAAAAAAcAeQ4i6sAECIfZqEZGvAAGagtgqAAFKblgAAZqeAeGUJIfkKAABW1vAAZqGR1hkAYAACgAAAQMAAQAAACwBAAABAQMAAQAAAAcAAAACAQMAAQAAAAEAAAADAQMAAQAAAAMAAAAGAQMAAQAAAAEAAAARAQQAAQAAAAgAAAAWAQMAAQAAAAcAAAAXAQQAAQAAADMAAAAcAQMAAQAAAAEAAAAkAQQAAQAAAAUAAAAAAAAA"),
        ("fax, group 4", 300, 7, Fax, "SUkqADAAAAAwB5EcSCIfZqEZGviJA8Ms1lNyyTwgeGUJFDnkKW1viQPAnrgAgAgACQAAAQMAAQAAACwBAAABAQMAAQAAAAcAAAACAQMAAQAAAAEAAAADAQMAAQAAAAQAAAAGAQMAAQAAAAEAAAARAQQAAQAAAAgAAAAWAQMAAQAAAAcAAAAXAQQAAQAAACcAAAAcAQMAAQAAAAEAAAAAAAAA"),
        ("fax without line ends", 300, 7, Fax, "SUkqADgAAACAPIcRdWA1D7NTka+1YDUFsFQ1TcsANTwDwyhJD8hQNSwDwLiadSFANQyOsMgDAAAJAAABAwABAAAALAEAAAEBAwABAAAABwAAAAIBAwABAAAAAQAAAAMBAwABAAAAAgAAAAYBAwABAAAAAQAAABEBBAABAAAACAAAABYBAwABAAAABwAAABcBBAABAAAALwAAABwBAwABAAAAAQAAAAAAAAA="),
    ];

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]), work = Directory.CreateTempSubdirectory("kst-tiff").FullName;
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
        var app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        AppBuilder.Configure<Application>().UseSkia().UseHarfBuzz().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).SetupWithoutStarting();
        _load = Parts.Need(Parts.Need(app.GetType("KillerShot.Services.ImageOutput")).GetMethod("Load", [typeof(string)]));
        var preview = Parts.Need(app.GetType("KillerShot.Files.ImageOrientation"));

        foreach (var (what, w, h, shows, text) in Files)
        {
            string file = Path.Combine(work, "one.tif");
            File.WriteAllBytes(file, Convert.FromBase64String(text));
            var (width, height, bgra, problem) = Open(file);
            int off = what == "JPEG" ? 4 : 0, wrong = 0;
            if (width == w && height == h)
                for (int i = 0; i < w * h; i++)
                {
                    var (r, g, b) = shows(i % w, i / w);
                    if (Math.Abs(bgra[i * 4 + 2] - r) > off || Math.Abs(bgra[i * 4 + 1] - g) > off || Math.Abs(bgra[i * 4] - b) > off || bgra[i * 4 + 3] != 255) wrong++;
                }
            Say($"{what}: {problem ?? $"{width} by {height}, {wrong} pixels off"}", width == w && height == h && wrong == 0);
        }

        string picture = Path.Combine(work, "preview.tif");
        File.WriteAllBytes(picture, Convert.FromBase64String(Files[0].File));
        var small = Parts.RunStatic(preview, "Load", picture, 8, false) as Bitmap;
        Say($"Files shows a preview ({small?.PixelSize.ToString() ?? "none"})", small?.PixelSize == new PixelSize(8, 5));

        // Written here, tag by tag: a way up, how clear a pixel is, and a color profile.
        byte[] two = [200, 100, 50, 255, 10, 20, 30, 255], clear = [200, 100, 50, 128, 0, 0, 0, 0];
        var turned = Made(2, 1, 4, two, (274, 3, [6, 0]), (338, 3, [2, 0]));
        Say($"a picture taken sideways stands up ({turned.W} by {turned.H})", (turned.W, turned.H) == (1, 2) && turned.Bgra[..3] is [50, 100, 200]);
        var see = Made(2, 1, 4, clear, (338, 3, [2, 0]));
        Say($"a see-through one keeps how clear it is ({see.Problem ?? string.Join(' ', see.Bgra)})", see.Bgra is [>= 49 and <= 51, >= 99 and <= 101, >= 199 and <= 201, 128, _, _, _, 0]);
        using var p3 = SKColorSpace.CreateRgb(SKColorSpaceTransferFn.Srgb, SKColorSpaceXyz.DisplayP3);
        var wide = Made(2, 1, 3, [200, 100, 50, 200, 100, 50], (34675, 7, Profile(p3)));
        Say($"one with a wide color profile shows its real colors ({wide.Problem ?? string.Join(' ', wide.Bgra[..3])})", wide.Bgra.Length == 8 && Math.Abs(wide.Bgra[2] - 215) <= 1 && Math.Abs(wide.Bgra[1] - 93) <= 1 && Math.Abs(wide.Bgra[0] - 31) <= 1);

        // Files that lie. One is turned away by its stated size, before any of it is unpacked.
        var huge = Made(60000, 60000, 3, [1, 2, 3]);
        Say($"one that says it is 3.6 billion pixels is refused ({huge.Problem})", huge.Problem?.StartsWith("ImageTooLargeException") == true);
        int opened = 0, refused = 0;
        long slowest = 0;
        string odd = "";
        var random = new Random(7);
        foreach (var (what, _, _, _, text) in Files)
            for (int i = 0; i < 120; i++)
            {
                byte[] file = Convert.FromBase64String(text);
                if (i < 30) file = file[..(file.Length * i / 30)];
                else for (int n = 0; n < 1 + i % 4; n++) file[random.Next(4, file.Length)] = (byte)random.Next(256);
                File.WriteAllBytes(picture, file);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                string? problem = Open(picture).Problem;
                slowest = Math.Max(slowest, watch.ElapsedMilliseconds);
                if (problem == null) opened++; else refused++;
                if (problem != null && !problem.StartsWith("ArgumentException") && !problem.StartsWith("ImageTooLargeException")) odd = $"{what} {i}: {problem}";
            }
        Say($"damaged files open as far as they go or are refused ({opened} and {refused}, the slowest in {slowest} ms{(odd.Length > 0 ? ", " + odd : "")})", odd.Length == 0 && opened > 100 && refused > 100);

        if (args.Length > 1)
            foreach (string file in Directory.EnumerateFiles(args[1], "*.tif").Order())
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var a = Open(file);
                long took = watch.ElapsedMilliseconds;
                var b = Open(Path.ChangeExtension(file, ".png"));
                int most = a.Bgra.Length == b.Bgra.Length ? a.Bgra.Zip(b.Bgra).Select(p => Math.Abs(p.First - p.Second)).Append(0).Max() : 999;
                Say($"{Path.GetFileName(file)}: {a.Problem ?? $"{a.W} by {a.H} in {took} ms, off by {most} at most"}", (a.W, a.H) == (b.W, b.H) && most <= (file.Contains("jpeg") ? 6 : file.Contains("rgba") ? 3 : 0));
            }

        Directory.Delete(work, true);
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed == 0 ? 0 : 1;

        (int W, int H, byte[] Bgra, string? Problem) Made(int w, int h, int samples, byte[] data, params (int Tag, int Type, byte[] Value)[] more)
        {
            static byte[] Short(int v) => [(byte)v, (byte)(v >> 8)];
            static byte[] Long(int v) { var b = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(b, v); return b; }
            var tags = new List<(int Tag, int Type, byte[] Value)>
            {
                (256, 4, Long(w)), (257, 4, Long(h)), (258, 3, [.. Enumerable.Repeat<byte[]>([8, 0], samples).SelectMany(b => b)]), (259, 3, Short(1)),
                (262, 3, Short(2)), (273, 4, Long(8)), (277, 3, Short(samples)), (278, 4, Long(h)), (279, 4, Long(data.Length)),
            };
            tags.AddRange(more);
            var file = new List<byte>([(byte)'I', (byte)'I', 42, 0, .. Long(8 + data.Length + (data.Length & 1)), .. data]);
            if ((data.Length & 1) != 0) file.Add(0);
            int after = file.Count + 2 + tags.Count * 12 + 4;
            var far = new List<byte>();
            file.AddRange(Short(tags.Count));
            foreach (var (tag, type, value) in tags.OrderBy(t => t.Tag))
            {
                file.AddRange([.. Short(tag), .. Short(type), .. Long(value.Length / (type == 3 ? 2 : type == 4 ? 4 : 1))]);
                if (value.Length <= 4) { file.AddRange([.. value, .. new byte[4 - value.Length]]); continue; }
                file.AddRange(Long(after + far.Count));
                far.AddRange(value);
            }
            string path = Path.Combine(work, "made.tif");
            File.WriteAllBytes(path, [.. file, 0, 0, 0, 0, .. far]);
            return Open(path);
        }
    }

    /// <summary>A color space's profile, taken out of a PNG that Skia wrote with it.</summary>
    private static byte[] Profile(SKColorSpace space)
    {
        using var dot = new SKBitmap(new SKImageInfo(1, 1, SKColorType.Rgba8888, SKAlphaType.Opaque, space));
        using var image = SKImage.FromBitmap(dot);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        byte[] png = data.ToArray();
        int at = png.AsSpan().IndexOf("iCCP"u8), length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at - 4)), name = png.AsSpan(at + 4).IndexOf((byte)0);
        using var unpack = new System.IO.Compression.ZLibStream(new MemoryStream(png, at + 4 + name + 2, length - name - 2), System.IO.Compression.CompressionMode.Decompress);
        var profile = new MemoryStream();
        unpack.CopyTo(profile);
        return profile.ToArray();
    }

    /// <summary>The picture as the app opens it, in straight BGRA, or what it said.</summary>
    private static unsafe (int W, int H, byte[] Bgra, string? Problem) Open(string file)
    {
        try
        {
            var picture = (Bitmap)Parts.Need(_load.Invoke(null, [file]));
            int w = picture.PixelSize.Width, h = picture.PixelSize.Height;
            var bgra = new byte[w * h * 4];
            fixed (byte* p = bgra) picture.CopyPixels(new PixelRect(picture.PixelSize), (IntPtr)p, bgra.Length, w * 4);
            if (picture.AlphaFormat == Avalonia.Platform.AlphaFormat.Premul)
                for (int i = 0; i < bgra.Length; i += 4)
                    if (bgra[i + 3] is > 0 and < 255 and var a) for (int c = 0; c < 3; c++) bgra[i + c] = (byte)Math.Min(255, (bgra[i + c] * 255 + a / 2) / a);
            picture.Dispose();
            return (w, h, bgra, null);
        }
        catch (TargetInvocationException error) when (error.InnerException is { } inner) { return (0, 0, [], $"{inner.GetType().Name}: {inner.Message}"); }
    }

    private static void Say(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) _failed++;
    }
}
