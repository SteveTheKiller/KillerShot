using System.Globalization;
using System.Runtime.InteropServices;
using KillerFamily.Compat;

namespace KillerShot.Services;

/// <summary>
/// Text recognition on Linux, with the distribution's own Tesseract 5 and its installed language
/// files, the way KillerPDF reads text on Linux. Nothing is bundled or downloaded: a language is a
/// tesseract-ocr language package. With none installed this answers the way Windows does when no
/// recognition language is installed: no languages, no recognizer, and no text.
/// </summary>
internal static partial class TextRecognition
{
    /// <summary>The strings that name the default language and say none is installed.</summary>
    internal const string DefaultKey = "Str_Ocr_DefaultLinux", UnavailableKey = "Str_Ocr_UnavailableLinux";

    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static Tesseract? _engine;

    /// <summary>The folder of language files: TESSDATA_PREFIX when set, then where Debian, Ubuntu,
    /// Fedora and Arch put them. Null when none holds a language.</summary>
    private static string? DataFolder()
    {
        string?[] places =
        [
            Environment.GetEnvironmentVariable("TESSDATA_PREFIX"),
            "/usr/share/tesseract-ocr/5/tessdata", "/usr/share/tesseract-ocr/4.00/tessdata",
            "/usr/share/tessdata", "/usr/local/share/tessdata",
        ];
        foreach (string? place in places)
        {
            if (string.IsNullOrEmpty(place)) continue;
            // TESSDATA_PREFIX names the tessdata folder itself in Tesseract 4 and later, and its parent before.
            foreach (string folder in new[] { place, Path.Combine(place, "tessdata") })
                if (Directory.Exists(folder) && Codes(folder).Any()) return folder;
        }
        return null;
    }

    /// <summary>The language codes in a folder. Script detection and the math model are not languages.</summary>
    private static IEnumerable<string> Codes(string folder) =>
        Directory.EnumerateFiles(folder, "*.traineddata")
            .Select(Path.GetFileNameWithoutExtension).OfType<string>()
            .Where(code => code is not ("osd" or "equ"));

    /// <summary>The installed recognition languages as (code, display name).</summary>
    public static IReadOnlyList<(string Tag, string Name)> Languages
    {
        get
        {
            if (!Tesseract.Installed || DataFolder() is not { } folder) return [];
            return [.. Codes(folder).Select(code => (code, NameOf(code))).OrderBy(l => l.Item2, StringComparer.CurrentCulture)];
        }
    }

    /// <summary>The chosen language code, or null for the system language.</summary>
    public static string? LanguageTag
    {
        get => Settings.Get("OcrLanguage") is { Length: > 0 } tag ? tag : null;
        set => Settings.Set("OcrLanguage", value ?? "");
    }

    /// <summary>The language of a code, or null for one the system doesn't know.</summary>
    internal static CultureInfo? CultureOf(string code)
    {
        // The Chinese models name their script; the rest are three-letter language codes.
        string? named = code switch { "chi_sim" => "zh-Hans", "chi_tra" => "zh-Hant", _ => null };
        if (named != null) return CultureInfo.GetCultureInfo(named);
        string language = code.Split('_')[0];
        if (language == "nor") return CultureInfo.GetCultureInfo("nb");
        return CultureInfo.GetCultures(CultureTypes.NeutralCultures)
            .FirstOrDefault(c => c.ThreeLetterISOLanguageName == language);
    }

    private static string NameOf(string code) => CultureOf(code)?.DisplayName is { Length: > 0 } name ? name : code;

    /// <summary>The installed code a tag stands for. A tag chosen on Windows (de-DE) finds its language here.</summary>
    private static string? Match(string? tag, ICollection<string> installed)
    {
        if (string.IsNullOrEmpty(tag)) return null;
        if (installed.Contains(tag)) return tag;
        try
        {
            var culture = CultureInfo.GetCultureInfo(tag);
            string three = culture.ThreeLetterISOLanguageName;
            if (culture.Name.StartsWith("zh", StringComparison.Ordinal))
                three = culture.Name.Contains("Hant") || culture.Name is "zh-TW" or "zh-HK" or "zh-MO" ? "chi_tra" : "chi_sim";
            // Tesseract has one Norwegian for both written forms.
            if (three is "nob" or "nno") three = "nor";
            return installed.Contains(three) ? three : null;
        }
        catch (CultureNotFoundException) { return null; }
    }

    /// <summary>The language to read with: the chosen one, else the system language, else English, else any.</summary>
    private static string? ChosenCode(string folder)
    {
        var installed = Codes(folder).ToHashSet(StringComparer.Ordinal);
        if (installed.Count == 0) return null;
        return Match(LanguageTag, installed) ?? Match(CultureInfo.CurrentUICulture.Name, installed)
            ?? (installed.Contains("eng") ? "eng" : installed.Order(StringComparer.Ordinal).First());
    }

    /// <summary>A recognizer of PNG files, or null when Tesseract or a language is missing.</summary>
    public static Func<byte[], Task<string>>? CreateRecognizer()
    {
        if (!Tesseract.Installed || DataFolder() is not { } folder || ChosenCode(folder) == null) return null;
        return async png =>
        {
            using var picture = new Avalonia.Media.Imaging.Bitmap(new MemoryStream(png));
            return Text(await ReadPageAsync(picture)) ?? "";
        };
    }

    /// <summary>The text in a picture, or null when no language is installed.</summary>
    public static async Task<string?> ReadAsync(BitmapSource image) => Text(await ReadPageAsync(image));

    /// <summary>The words in a picture, line by line, with boxes in the picture's pixels; null when
    /// no language is installed.</summary>
    public static async Task<IReadOnlyList<IReadOnlyList<OcrWord>>?> ReadWordsAsync(BitmapSource image)
        => (await ReadPageAsync(image))?.Lines;

    private static string? Text(Page? page) =>
        page == null ? null : string.Join("\n", page.Lines.Select(line => string.Join(" ", line.Select(word => word.Text))));

    private sealed record Page(IReadOnlyList<IReadOnlyList<OcrWord>> Lines);

    /// <summary>Reads a picture off the UI thread. One engine reads at a time, kept for its language.</summary>
    private static async Task<Page?> ReadPageAsync(BitmapSource image)
    {
        if (!Tesseract.Installed || DataFolder() is not { } folder || ChosenCode(folder) is not { } code) return null;
        int width = image.PixelSize.Width, height = image.PixelSize.Height;
        if (width <= 0 || height <= 0) return new Page([]);
        byte[] gray = Gray(PixelLayout.Read(image, System.Windows.Media.PixelFormats.Pbgra32), width, height);
        await Gate.WaitAsync();
        try
        {
            return await Task.Run(() =>
            {
                if (_engine is not { } engine || engine.Code != code || engine.Folder != folder)
                {
                    _engine?.Dispose();
                    _engine = null;
                    _engine = engine = new Tesseract(folder, code);
                }
                return new Page(engine.Read(gray, width, height));
            });
        }
        catch (Exception error) when (error is InvalidOperationException or DllNotFoundException or EntryPointNotFoundException) { return null; }
        finally { Gate.Release(); }
    }

    /// <summary>Premultiplied BGRA as gray over white, so clear pixels read as paper rather than ink.</summary>
    private static byte[] Gray(byte[] bgra, int width, int height)
    {
        var gray = new byte[width * height];
        for (int i = 0, p = 0; i < gray.Length; i++, p += 4)
        {
            int luma = (bgra[p] * 114 + bgra[p + 1] * 587 + bgra[p + 2] * 299) / 1000;
            gray[i] = (byte)Math.Min(255, luma + 255 - bgra[p + 3]);
        }
        return gray;
    }

    /// <summary>One Tesseract engine for one language, over the distribution's libtesseract.</summary>
    private sealed partial class Tesseract : IDisposable
    {
        private const string Library = "killershot-tesseract";
        private const int TextLine = 2, Word = 3;   // tesseract's PageIteratorLevel
        private IntPtr _api;

        private static readonly Lazy<IntPtr> Handle = new(() =>
        {
            // The file is named after the major version, or after the minor one too.
            string[] names = ["libtesseract.so.5", .. Enumerable.Range(0, 10).Reverse().Select(minor => $"libtesseract.so.5.{minor}")];
            foreach (string name in names)
                if (NativeLibrary.TryLoad(name, out IntPtr handle)) return handle;
            return IntPtr.Zero;
        });

        static Tesseract() => NativeLibrary.SetDllImportResolver(typeof(Tesseract).Assembly,
            (name, _, _) => name == Library ? Handle.Value : IntPtr.Zero);

        internal static bool Installed => Handle.Value != IntPtr.Zero;

        public string Folder { get; }
        public string Code { get; }

        public Tesseract(string folder, string code)
        {
            (Folder, Code) = (folder, code);
            _api = TessBaseAPICreate();
            // It writes its notes to the terminal otherwise.
            TessBaseAPISetVariable(_api, "debug_file", "/dev/null");
            if (TessBaseAPIInit2(_api, folder, code, 3) == 0) return;   // OEM_DEFAULT
            Dispose();
            throw new InvalidOperationException($"The Tesseract language \"{code}\" in {folder} could not be read.");
        }

        /// <summary>The words of an 8-bit gray picture, line by line.</summary>
        public unsafe IReadOnlyList<IReadOnlyList<OcrWord>> Read(byte[] gray, int width, int height)
        {
            var lines = new List<IReadOnlyList<OcrWord>>();
            fixed (byte* pixels = gray)
            {
                TessBaseAPISetPageSegMode(_api, 3);   // PSM_AUTO
                TessBaseAPISetImage(_api, (IntPtr)pixels, width, height, 1, width);   // it keeps a copy
                try
                {
                    if (TessBaseAPIRecognize(_api, IntPtr.Zero) != 0) throw new InvalidOperationException("Tesseract could not read the picture.");
                    IntPtr words = TessBaseAPIGetIterator(_api);
                    if (words == IntPtr.Zero) return lines;   // nothing on the page
                    try
                    {
                        IntPtr places = TessResultIteratorGetPageIterator(words);
                        var line = new List<OcrWord>();
                        do
                        {
                            string text = Utf8(TessResultIteratorGetUTF8Text(words, Word)).Trim();
                            if (text.Length > 0 && TessPageIteratorBoundingBox(places, Word, out int left, out int top, out int right, out int bottom) != 0)
                                line.Add(new OcrWord(text, new Rect(left, top, right - left, bottom - top)));
                            if (TessPageIteratorIsAtFinalElement(places, TextLine, Word) != 0 && line.Count > 0)
                            {
                                lines.Add(line);
                                line = [];
                            }
                        }
                        while (TessResultIteratorNext(words, Word) != 0);
                        if (line.Count > 0) lines.Add(line);
                    }
                    finally { TessResultIteratorDelete(words); }
                }
                finally { TessBaseAPIClear(_api); }
            }
            return lines;
        }

        private static string Utf8(IntPtr text)
        {
            if (text == IntPtr.Zero) return "";
            try { return Marshal.PtrToStringUTF8(text) ?? ""; }
            finally { TessDeleteText(text); }
        }

        public void Dispose()
        {
            if (_api == IntPtr.Zero) return;
            TessBaseAPIDelete(_api);
            _api = IntPtr.Zero;
        }

        [LibraryImport(Library)] private static partial IntPtr TessBaseAPICreate();
        [LibraryImport(Library)] private static partial void TessBaseAPIDelete(IntPtr api);
        [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)] private static partial int TessBaseAPIInit2(IntPtr api, string dataPath, string language, int mode);
        [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)] private static partial int TessBaseAPISetVariable(IntPtr api, string name, string value);
        [LibraryImport(Library)] private static partial void TessBaseAPISetPageSegMode(IntPtr api, int mode);
        [LibraryImport(Library)] private static partial void TessBaseAPISetImage(IntPtr api, IntPtr pixels, int width, int height, int bytesPerPixel, int bytesPerLine);
        [LibraryImport(Library)] private static partial int TessBaseAPIRecognize(IntPtr api, IntPtr monitor);
        [LibraryImport(Library)] private static partial IntPtr TessBaseAPIGetIterator(IntPtr api);
        [LibraryImport(Library)] private static partial void TessBaseAPIClear(IntPtr api);
        [LibraryImport(Library)] private static partial void TessDeleteText(IntPtr text);
        [LibraryImport(Library)] private static partial void TessResultIteratorDelete(IntPtr iterator);
        [LibraryImport(Library)] private static partial IntPtr TessResultIteratorGetPageIterator(IntPtr iterator);
        [LibraryImport(Library)] private static partial int TessResultIteratorNext(IntPtr iterator, int level);
        [LibraryImport(Library)] private static partial IntPtr TessResultIteratorGetUTF8Text(IntPtr iterator, int level);
        [LibraryImport(Library)] private static partial int TessPageIteratorIsAtFinalElement(IntPtr iterator, int level, int element);
        [LibraryImport(Library)] private static partial int TessPageIteratorBoundingBox(IntPtr iterator, int level, out int left, out int top, out int right, out int bottom);
    }
}
