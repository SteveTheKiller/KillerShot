namespace KillerShot.Services;

/// <summary>
/// Text recognition on Linux. Windows reads text with its own OCR engine, which Linux does not
/// have, and no engine is chosen for Linux yet. Until one is, this answers the way Windows does
/// when no recognition language is installed: no languages, no recognizer, and no text, which the
/// text panel, auto redact and the capture flow already show as "text recognition unavailable".
/// </summary>
internal static class TextRecognition
{
    public static IReadOnlyList<(string Tag, string Name)> Languages => [];

    /// <summary>The chosen language tag, kept so a setting made on Windows survives a move.</summary>
    public static string? LanguageTag
    {
        get => Settings.Get("OcrLanguage") is { Length: > 0 } tag ? tag : null;
        set => Settings.Set("OcrLanguage", value ?? "");
    }

    public static Func<byte[], Task<string>>? CreateRecognizer() => null;

    public static Task<string?> ReadAsync(BitmapSource image) => Task.FromResult<string?>(null);

    public static Task<IReadOnlyList<IReadOnlyList<OcrWord>>?> ReadWordsAsync(BitmapSource image)
        => Task.FromResult<IReadOnlyList<IReadOnlyList<OcrWord>>?>(null);
}
