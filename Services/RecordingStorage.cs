using System.IO;

namespace KillerShot.Services;

internal sealed record RecordingStorageResult(long Id, long Session, Exception? CleanupError)
{
    public string? Warning(string sourcePath) => CleanupError == null ? null
        : string.Format(System.Globalization.CultureInfo.CurrentCulture,
            RecordingStorage.Encrypted ? LocaleManager.Loc("Str_Rec_PlaintextRetained") : LocaleManager.Loc("Str_Lib_Added") + " {0}. {1}",
            sourcePath, CleanupError.Message);
}

/// <summary>
/// Where finished recordings go. Nothing is chosen until the first recording, which asks once
/// (Controls/RecordingStorageDialog); the answer can be changed later in Video settings.
///
/// "folder" leaves each recording as a plain file in the recording folder, which the library
/// shows as its Recordings collection. "library" moves each one into the encrypted library's
/// Recordings collection and deletes the plain file, so the only copy is the encrypted one. A
/// recording the library cannot take (too large, locked, a failed write) stays in the folder.
/// </summary>
internal static class RecordingStorage
{
    public const string Folder = "folder";
    public const string Library = "library";

    /// <summary>"folder", "library", or null before the first recording asked.</summary>
    public static string? Choice
    {
        get => Settings.Get("RecordingStorage") is Folder or Library ? Settings.Get("RecordingStorage") : null;
        set => Settings.Set("RecordingStorage", value is Folder or Library ? value : "");
    }

    /// <summary>False only for a Linux album that neither a keyring nor a password protects.</summary>
    internal static bool Encrypted => OperatingSystem.IsWindows() || CaptureLibrary.IsEncrypted;

    /// <summary>The text for a recording in the library. Where the library is not encrypted, one that doesn't say it is.</summary>
    internal static string TextKey(string key) => Encrypted ? key : key switch
    {
        "Str_VS_KeepLibrary" or "Str_Rec_LibraryTitle" => "Str_Btn_Library",
        "Str_Rec_LibraryDetail" => "Str_CS_LibraryPlain",
        "Str_Rec_SavedToLibrary" => "Str_Lib_Added",
        "Str_Rec_MoveToLibrary" => "Str_Card_ToLibraryShort",
        _ => key,
    };

    internal static string Text(string key) => LocaleManager.Loc(TextKey(key));

    /// <summary>Moves a finished recording into the encrypted library and deletes the plain file
    /// once the copy is committed and still retained. Throws, leaving the file where it was, when the library is
    /// locked, the clip is over MaxVideoBytes, the write fails, or the history limit drops it at once. A committed copy and any
    /// failure to remove its original are returned together, so cleanup never retries the import.</summary>
    public static Task<RecordingStorageResult> MoveToLibraryAsync(string path, DateTime taken)
    {
        long session = CaptureLibrary.Session;
        return Task.Run(() =>
        {
            if (!CaptureLibrary.IsOpen) throw new InvalidOperationException(LocaleManager.Loc("Str_Rec_LibraryLocked"));
            long id = CaptureLibrary.AddVideo(path, taken, Path.GetFileNameWithoutExtension(path),
                expectedSession: session, recordingsCollection: true);
            Exception? cleanupError = null;
            // The plain file goes only while the album still holds the clip, checked under the gate
            // pruning takes, so a history limit that dropped it leaves the original in place.
            bool retained = CaptureLibrary.RunWhileRetained(id, session, () =>
            {
                try { File.Delete(path); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { cleanupError = error; }
            });
            if (!retained) throw new RecordingNotRetainedException();
            return new RecordingStorageResult(id, session, cleanupError);
        });
    }
}
