using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Data.Sqlite;

namespace KillerShot.Services;

/// <summary>One capture in the library, without its pixels.</summary>
internal sealed record CaptureItem(long Id, DateTime Taken, int Width, int Height, string Mode,
    string? Window, string? Process, long? CollectionId, string? Note, bool HasQr = false, long Session = 0);

/// <summary>A collection (a folder inside the library) and how many captures it holds.</summary>
internal sealed record CaptureCollection(long Id, string Name, int Count, long Session = 0);

/// <summary>
/// Every capture KillerShot keeps, in one SQLCipher database (Library.kshot, AES-256) under
/// %LOCALAPPDATA%\KillerShot. Each row holds the full PNG, a thumbnail, when it was taken, its
/// size and mode, the window and program it came from, its collection, a note, and the text
/// Windows OCR read from it, which feeds the FTS5 search index.
///
/// THE KEY. By default the database key is a random 256-bit key sealed with DPAPI to the Windows
/// account (Library.key), so the library opens without a prompt and is unreadable to anyone
/// else, on this PC or off it. With a password set, the database is keyed with the password
/// instead and Library.key is removed, so nothing opens it without the password. Both changes go
/// through sqlcipher_export (CaptureLibrary.Password.cs), never PRAGMA rekey.
///
/// The rules every Killer app with SQLCipher follows apply here too: the static provider with the
/// vendored native, the key in the connection string and never as a PRAGMA after Open, a forced
/// key check right after Open, and ClearAllPools before any file swap.
///
/// One connection serves the whole app; every use of it holds _gate. Writes that encode images
/// run off the UI thread. Changed is raised on whichever thread made the change.
/// </summary>
internal static partial class CaptureLibrary
{
    // The provider installs once per process, before the first open, and the native has to be on
    // the loader path first. raw.SetProvider, not Batteries_V2.Init().
    static CaptureLibrary()
    {
        SqlCipherBootstrap.EnsureLoaded();
        SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_e_sqlcipher());
    }

    private const int SchemaVersion = 4;
    private const int ThumbLongSide = 512;
    private static readonly byte[] KeyEntropy = "KillerShot.Library.v1"u8.ToArray();

    private static readonly object _gate = new();
    private static SqliteConnection? _db;
    private static string _folder = DefaultFolder;
    private static string? _activeFileName;
    private static long _session = 1;
    public static long Session => Volatile.Read(ref _session);
    public static bool IsCurrent(CaptureItem item) => FolderCaptures.IsFolderId(item.Id) || item.Session == Session;
    private static bool _keyedByPassword;

    public static string DefaultFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "KillerShot");

    public static string FilePath
    {
        get
        {
            lock (_gate)
            {
                if (_activeFileName == null)
                {
                    try { _activeFileName = Path.GetFileName(AlbumPath(Settings.Get("ActiveAlbum") ?? "Library.kshot")); }
                    catch (ArgumentException) { _activeFileName = "Library.kshot"; }
                }
                return Path.Combine(_folder, _activeFileName);
            }
        }
    }
    private static string KeyPath => Path.ChangeExtension(FilePath, ".key");

    /// <summary>Serializes album creation, opening, and key swaps across app and CLI processes.
    /// The file stays in the folder so waiters always lock the same file after a process exits.</summary>
    private static FileStream AcquireTransitionLock(string? albumPath = null)
    {
        string path = Path.ChangeExtension(albumPath ?? FilePath, ".open.lock");
        var wait = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException ex) when (wait.Elapsed < TimeSpan.FromMinutes(2) && IsLockHeld(ex)) { Thread.Sleep(75); }
        }
    }

    /// <summary>Whether a lock file couldn't be opened because another process has it. .NET passes on the system's own number,
    /// which on Linux is EAGAIN.</summary>
    private static bool IsLockHeld(IOException error) => OperatingSystem.IsWindows()
        ? (uint)error.HResult is 0x80070020u or 0x80070021u : error.HResult == 11;

    /// <summary>The old plain-PNG history folder that the first open imports and empties.</summary>
    private static string _recentFolder = RecentCaptures.Folder;

    /// <summary>Points the library at another folder. Used by the self-tests and the demo, so
    /// neither touches the user's captures. The old history folder moves with it, to a Recent
    /// folder inside, so the import never takes files from the user's real history. Call before
    /// the first open.</summary>
    internal static void UseFolder(string dir)
    {
        lock (_gate)
        {
            Close();
            _session++;
            _folder = dir;
            _activeFileName = null;
            _recentFolder = Path.Combine(dir, "Recent");
        }
    }

    public static bool IsOpen => _db != null;

    /// <summary>Off in the command line, whose process can end at any moment: no import of the
    /// old Recent folder and no OCR there.</summary>
    public static bool BackgroundWork { get; set; } = true;

    /// <summary>The library exists but is keyed with a password that has not been given yet.</summary>
    public static bool NeedsPassword { get; private set; }

    /// <summary>The library is protected by the user's password rather than the Windows account.</summary>
    public static bool HasPassword => IsOpen ? _keyedByPassword : NeedsPassword;

    /// <summary>Why the last open failed, when it failed for anything but a missing password.</summary>
    public static string? LoadError { get; private set; }

    /// <summary>Raised after captures or collections change, on the thread that changed them.</summary>
    public static event Action? Changed;

    /// <summary>Raised when a capture could not be stored and remains in memory.</summary>
    public static event Action<string>? WriteFailed;

    private static void RaiseChanged()
    {
        var listeners = Changed;
        if (listeners == null) return;
        foreach (Action listener in listeners.GetInvocationList())
            try { listener(); }
            catch (Exception error) { System.Diagnostics.Trace.TraceWarning("Album notification failed: {0}", error.Message); }
    }

    internal static void ReportWriteFailure(Exception error)
    {
        var listeners = WriteFailed;
        if (listeners == null) return;
        foreach (Action<string> listener in listeners.GetInvocationList())
            try { listener(error.Message); }
            catch (Exception notificationError) { System.Diagnostics.Trace.TraceWarning("Album error notification failed: {0}", notificationError.Message); }
    }

    // ============================================================
    // Open, unlock, close
    // ============================================================

    /// <summary>
    /// Opens the library with the Windows-account key, creating it on first use. Returns false
    /// when it needs a password (NeedsPassword) or could not be opened (LoadError). Never throws.
    /// </summary>
    /// <summary>The open started at startup. The library screen shows its loading screen until
    /// this finishes.</summary>
    public static Task<bool> Opening { get; private set; } = Task.FromResult(false);

    /// <summary>Starts OpenAuto off the interface thread, so the window can paint first.</summary>
    public static Task<bool> BeginOpen() => Opening = Task.Run(OpenAuto);

    /// <summary>BeginOpen with <paramref name="before"/> run first on the same background task, so
    /// startup cleanup finishes before the album opens without holding up the UI thread.</summary>
    public static Task<bool> BeginOpenAfter(Action before) => Opening = Task.Run(() =>
    {
        before();
        return OpenAuto();
    });

    /// <summary>BeginOpen, then <paramref name="afterOpen"/> on the same background task once the
    /// library is open. Demo mode fills its scratch library this way.</summary>
    public static Task<bool> BeginOpen(Action afterOpen) => Opening = Task.Run(() =>
    {
        bool open = OpenAuto();
        if (open) afterOpen();
        return open;
    });

    public static bool OpenAuto()
    {
        lock (_gate)
        {
            if (_db != null) return true;
            LoadError = null;
            NeedsPassword = false;
            try
            {
                RequireLocalAlbumFolder(_folder);
                Directory.CreateDirectory(_folder);
                using var catalogLock = AcquireCatalogLock();
                RecoverAlbumRenames();
                using var transitionLock = AcquireTransitionLock();
                if (!OpenAutoUnderTransitionLock()) return false;
            }
            catch (Exception ex)
            {
                Close();
                LoadError = ex.Message;
                return false;
            }
        }
        AfterOpen();
        return true;
    }

    /// <summary>Opens a fresh album and keeps the cross-process transition lock until the
    /// command-line capture is committed and its connection is closed.</summary>
    public static bool TryAddNowFromCli(BitmapSource bmp, DateTime taken, string mode,
        string? window, string? process, out long id)
        => TryAddNowFromCli(bmp, taken, mode, window, process, out id, out _);

    public static bool TryAddNowFromCli(BitmapSource bmp, DateTime taken, string mode,
        string? window, string? process, out long id, out string? reference)
    {
        bool saved = TryUseAlbumFromCli(() =>
        {
            long stored = AddNow(bmp, taken, mode, window, process);
            return (Id: stored, Reference: CaptureReference(stored));
        }, out var result);
        id = result.Id;
        reference = result.Reference;
        if (saved) NotifyExternalChange();
        return saved;
    }

    /// <summary>Deletes one capture for the command line, under the same locks as a command-line add.</summary>
    public static bool TryDeleteFromCli(long id) => TryWriteForCli(() => Delete([id]));

    /// <summary>Runs a command-line album change under the same locks as a command-line add, and
    /// tells a running KillerShot the album changed.</summary>
    public static bool TryWriteForCli(Action write)
    {
        bool written = TryUseAlbumFromCli(() => { write(); return true; }, out _);
        if (written) NotifyExternalChange();
        return written;
    }

    /// <summary>Loads command-line recent data while holding the transition lock. The caller
    /// performs clipboard, file, and editor actions after this returns.</summary>
    public static bool TryReadForCli(Action read) =>
        TryUseAlbumFromCli(() => { read(); return true; }, out _);

    private static bool TryUseAlbumFromCli<T>(Func<T> operation, out T result)
    {
        lock (PendingWriter)
        lock (_gate)
        {
            result = default!;
            // A connection opened before a password swap may point at the replaced file.
            Close();
            LoadError = null;
            NeedsPassword = false;
            FileStream? catalogLock = null;
            FileStream transitionLock;
            try
            {
                Directory.CreateDirectory(_folder);
                catalogLock = AcquireCatalogLock();
                RecoverAlbumRenames();
                transitionLock = AcquireTransitionLock();
            }
            catch (Exception ex)
            {
                catalogLock?.Dispose();
                LoadError = ex.Message;
                return false;
            }
            using (catalogLock)
            using (transitionLock)
            {
                try
                {
                    try { if (!OpenAutoUnderTransitionLock()) return false; }
                    catch (Exception ex)
                    {
                        LoadError = ex.Message;
                        return false;
                    }
                    result = operation();
                    return true;
                }
                finally { Close(); }
            }
        }
    }

    // The caller holds _gate and Library.open.lock through this entire recovery and open.
    private static bool OpenAutoUnderTransitionLock()
    {
        // The move-based password swap can stop after moving the old album to .bak
        // but before moving the exported album into place. Restore a copy first so
        // first-run creation cannot replace its matching sealed key.
        string backup = FilePath + ".bak";
        string creatingKey = KeyPath + ".creating";
        if (File.Exists(backup) && (!File.Exists(FilePath) || new FileInfo(FilePath).Length == 0))
            File.Copy(backup, FilePath, true);
        if (File.Exists(FilePath))
        {
            string stagedKey = KeyPath + ".next";
            bool opened = false;
            if (File.Exists(KeyPath))
            {
                try { OpenWith(ReadSealedKey(), byPassword: false); opened = true; }
                catch (SqliteException ex) when (IsKeyFailure(ex)) { }
            }
            if (!opened && File.Exists(stagedKey))
            {
                try { OpenWith(ReadSealedKey(stagedKey), byPassword: false); opened = true; }
                catch (SqliteException ex) when (IsKeyFailure(ex)) { }
                if (opened) File.Move(stagedKey, KeyPath, true);
            }
            // A password change that stopped before its swap: the retired account key still opens it.
            string retiredKey = KeyPath + ".retire";
            if (!opened && !File.Exists(KeyPath) && File.Exists(retiredKey))
            {
                try { OpenWith(ReadSealedKey(retiredKey), byPassword: false); opened = true; }
                catch (SqliteException ex) when (IsKeyFailure(ex)) { }
                if (opened) File.Move(retiredKey, KeyPath, true);
            }
            if (!opened && !File.Exists(KeyPath) && !File.Exists(stagedKey) && File.Exists(creatingKey))
            {
                string key = ReadSealedKey(creatingKey);
                try { OpenWith(key, byPassword: false); }
                catch (InvalidDataException)
                {
                    // Creation stopped before the schema was complete. Keep those bytes
                    // under a unique name and retry with the same pending key.
                    string incomplete = FilePath + ".incomplete-" + Guid.NewGuid().ToString("N");
                    File.Move(FilePath, incomplete);
                    OpenWith(key, byPassword: false, create: true);
                }
                File.Move(creatingKey, KeyPath, true);
                opened = true;
            }
            if (!opened) { NeedsPassword = true; return false; }
            // A verified active file makes interrupted swap artifacts unnecessary.
            try { if (File.Exists(creatingKey)) File.Delete(creatingKey); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            try { if (File.Exists(stagedKey)) File.Delete(stagedKey); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            try { if (File.Exists(backup)) File.Delete(backup); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            // A password change stopped after writing its rekeyed copy: a full album under a key
            // nobody kept, which would also block this album's name.
            try { if (File.Exists(FilePath + ".rekey")) File.Delete(FilePath + ".rekey"); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        else
        {
            if (!string.Equals(Path.GetFileName(FilePath), "Library.kshot", StringComparison.OrdinalIgnoreCase))
                throw new FileNotFoundException(Loc("Str_Album_Missing"), FilePath);
            if (File.Exists(KeyPath) || File.Exists(KeyPath + ".next") || File.Exists(FilePath + ".rekey"))
                throw new IOException(Loc("Str_Album_Missing"));
            string key = File.Exists(creatingKey) ? ReadSealedKey(creatingKey) : NewAccountKey();
            if (!File.Exists(creatingKey)) WriteSealedKey(key, creatingKey);
            OpenWith(key, byPassword: false, create: true);
            File.Move(creatingKey, KeyPath, true);
        }
        return true;
    }

    /// <summary>Opens a password-protected library. Returns false for a wrong password.</summary>
    public static bool Unlock(string password)
    {
        lock (_gate)
        {
            if (_db != null) return true;
            LoadError = null;
            try
            {
                Directory.CreateDirectory(_folder);
                using var catalogLock = AcquireCatalogLock();
                RecoverAlbumRenames();
                using var transitionLock = AcquireTransitionLock();
                OpenWith(password, byPassword: true);
            }
            catch (SqliteException ex) when (IsKeyFailure(ex)) { NeedsPassword = true; return false; }
            catch (Exception ex)
            {
                Close();
                LoadError = ex.Message;
                return false;
            }
            NeedsPassword = false;
        }
        AfterOpen();
        return true;
    }

    public static void Close() => Close(retirePlayback: true);

    /// <param name="retirePlayback">False when the same album reopens under the same session, as
    /// a rename does, so its decrypted playback copies stay usable.</param>
    internal static void Close(bool retirePlayback)
    {
        lock (_gate)
        {
            _externalChanges?.Dispose();
            _externalChanges = null;
            if (_db != null)
            {
                // Album switch and close retire this session; its decrypted playback copies go
                // too. Queued, since callers hold this gate and playback takes its own lock
                // before this one.
                if (retirePlayback)
                {
                    long closing = _session;
                    _ = Task.Run(() => VideoCaptures.ForgetPlayback(closing));
                }
                // Fold the write-ahead log into the album file, so a rename, copy, backup or
                // password swap that follows moves one complete file.
                try { Exec(_db, "PRAGMA wal_checkpoint(TRUNCATE)"); }
                catch (SqliteException) { }
            }
            _db?.Dispose();
            _db = null;
            _keyedByPassword = false;
            ClearThumbCache();
            // Dispose does NOT release the file handle; the pool keeps it.
            SqliteConnection.ClearAllPools();
        }
    }

    /// <summary>Opens and proves the connection before publishing it to _db, so IsOpen never
    /// reports a connection that failed to open or failed its key check.</summary>
    private static void OpenWith(string key, bool byPassword, bool create = false)
    {
        _db = byPassword ? OpenPasswordAlbumConnection(FilePath, key) : OpenAlbumConnection(FilePath, key, create);
        _keyedByPassword = byPassword;
        ObserveExternalChanges();
    }

    private static SqliteConnection OpenPasswordAlbumConnection(string path, string password)
    {
        var db = OpenAlbumConnection(path, password);
        try
        {
            // Password validation must succeed before account-readable recovery artifacts go.
            string keyPath = Path.ChangeExtension(path, ".key");
            File.Delete(keyPath);
            File.Delete(keyPath + ".next");
            File.Delete(path + ".bak");
            File.Delete(path + ".rekey");
            File.Delete(keyPath + ".retire");
            return db;
        }
        catch
        {
            db.Dispose();
            SqliteConnection.ClearAllPools();
            throw;
        }
    }

    /// <summary>Albums use SQLite's write-ahead log, so a long read such as a recording export never
    /// blocks a write. The log's shared-memory file does not work over a network share, so an
    /// album folder there is refused with a plain message instead of risking the album. On Linux nothing is
    /// refused: the album is always in the person's own home folder, and refusing would lock out
    /// everyone whose home is on a server.</summary>
    private static void RequireLocalAlbumFolder(string path)
    {
        string full = Path.GetFullPath(path);
        bool network = full.StartsWith(@"\\", StringComparison.Ordinal)
            && !(full.StartsWith(@"\\?\", StringComparison.Ordinal) && full.Length > 6 && full[5] == ':');
        if (!network && full.Length >= 3 && full[1] == ':')
            try { network = new DriveInfo(full[..3]).DriveType == DriveType.Network; }
            catch (ArgumentException) { }
        if (network) throw new IOException(Loc("Str_Album_NetworkFolder"));
    }

    private static SqliteConnection OpenAlbumConnection(string path, string key, bool create = false)
    {
        RequireLocalAlbumFolder(path);
        if (!create && new FileInfo(path).Length == 0)
            throw new InvalidDataException("The existing album file is empty.");
        var db = new SqliteConnection(Cs(path, key, create));
        try
        {
            db.Open();
            // Open() on its own validates nothing; this is where a wrong key fails.
            using var probe = db.CreateCommand();
            probe.CommandText = "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name IN ('meta', 'captures')";
            int coreTables = Convert.ToInt32(probe.ExecuteScalar());
            if (!create && coreTables != 2)
                throw new InvalidDataException("The existing album schema is incomplete.");
            // Before anything writes to the file: an album a newer KillerShot made stays as it is.
            if (coreTables == 2) RequireKnownSchema(db);
            Exec(db, "PRAGMA journal_mode = WAL");
            Exec(db, "PRAGMA foreign_keys = ON");
            EnsureSchema(db);
            InitializeAlbumSettings(db, path);
        }
        catch
        {
            db.Dispose();
            SqliteConnection.ClearAllPools();
            throw;
        }
        return db;
    }

    /// <summary>The key rides in the connection string, which is part of the pool key, so a wrong
    /// key gets its own handle and fails with SQLite error 26 instead of reusing a keyed one.</summary>
    private static string Cs(string path, string key, bool create)
    {
        var b = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Password = key,
            DefaultTimeout = 30,
            Mode = create ? SqliteOpenMode.ReadWriteCreate : SqliteOpenMode.ReadWrite
        };
        return b.ConnectionString;
    }

    /// <summary>SQLCipher reports a bad key as "file is not a database" (26).</summary>
    private static bool IsKeyFailure(SqliteException ex) =>
        ex.SqliteErrorCode == 26 || ex.SqliteExtendedErrorCode == 26;

    /// <summary>Work that follows every successful open, off the caller's thread: pending
    /// captures from while the library was locked, the old Recent folder, the history limit and
    /// the OCR backlog.</summary>
    private static void AfterOpen()
    {
        SqliteConnection? database;
        string recent;
        bool importLegacy;
        lock (_gate)
        {
            database = _db;
            recent = _recentFolder;
            importLegacy = string.Equals(Path.GetFileName(FilePath), "Library.kshot", StringComparison.OrdinalIgnoreCase);
        }
        lock (_ocrFailed) _ocrFailed.Clear();
        RaiseChanged();
        if (!BackgroundWork) return;
        Task.Run(() =>
        {
            FlushPending();
            try { RemoveUnfinishedVideos(database); }
            catch (SqliteException error) { System.Diagnostics.Trace.TraceWarning("Unfinished recordings stay until the next open: {0}", error.Message); }
            if (importLegacy) ImportRecentFolder(database, recent);
            Prune(database);
            StartOcr();
            StartQrReading();
        });
    }

    // ============================================================
    // The Windows-account key
    // ============================================================

    /// <summary>A random 256-bit key in SQLCipher's raw-key form, which skips the passphrase
    /// key derivation because the key is already full strength.</summary>
    private static string NewRawKey() => "x'" + Convert.ToHexString(RandomNumberGenerator.GetBytes(32)) + "'";

#if NET48 || WINDOWS
    /// <summary>The key a new or password-free library gets. On Linux it is empty, an unencrypted
    /// library, when no desktop keyring is running (Linux/Platform/CaptureLibrary.Linux.cs).</summary>
    private static string NewAccountKey() => NewRawKey();
#endif

    /// <summary>False only for an open Linux library that no keyring or password protects.</summary>
    public static bool IsEncrypted
    {
        get
        {
            lock (_gate)
                return _db == null || new SqliteConnectionStringBuilder(_db.ConnectionString).Password.Length > 0;
        }
    }

    private static void WriteSealedKey(string key, string? path = null)
    {
#if NET48 || WINDOWS
        byte[] sealedKey = ProtectedData.Protect(System.Text.Encoding.UTF8.GetBytes(key), KeyEntropy, DataProtectionScope.CurrentUser);
#else
        byte[] sealedKey = SealWithKeyring(System.Text.Encoding.UTF8.GetBytes(key), KeyEntropy);
#endif
        path ??= KeyPath;
        string tmp = path + ".tmp";
        // Flush through the disk cache before the rename, so a power cut cannot publish a key
        // file whose bytes never reached the disk.
        using (var file = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            file.Write(sealedKey);
            file.Flush(true);
        }
        File.Move(tmp, path, true);
    }

    private static string ReadSealedKey(string? path = null) =>
#if NET48 || WINDOWS
        System.Text.Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(path ?? KeyPath), KeyEntropy, DataProtectionScope.CurrentUser));
#else
        System.Text.Encoding.UTF8.GetString(UnsealWithKeyring(File.ReadAllBytes(path ?? KeyPath), KeyEntropy));
#endif

    // ============================================================
    // Schema
    // ============================================================

    private static void EnsureSchema(SqliteConnection db)
    {
        Exec(db, """
            CREATE TABLE IF NOT EXISTS meta(key TEXT PRIMARY KEY, value TEXT);
            CREATE TABLE IF NOT EXISTS collections(
                id INTEGER PRIMARY KEY,
                name TEXT NOT NULL,
                created_utc INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS captures(
                id INTEGER PRIMARY KEY,
                taken_utc INTEGER NOT NULL,
                width INTEGER NOT NULL,
                height INTEGER NOT NULL,
                mode TEXT NOT NULL,
                window_title TEXT,
                process_name TEXT,
                collection_id INTEGER REFERENCES collections(id) ON DELETE SET NULL,
                note TEXT,
                ocr_text TEXT,
                thumb BLOB NOT NULL,
                image BLOB NOT NULL);
            CREATE INDEX IF NOT EXISTS captures_taken ON captures(taken_utc DESC);
            CREATE INDEX IF NOT EXISTS captures_collection ON captures(collection_id);
            CREATE TABLE IF NOT EXISTS capture_qr(
                capture_id INTEGER PRIMARY KEY REFERENCES captures(id) ON DELETE CASCADE,
                results TEXT NOT NULL,
                text TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS capture_revisions(
                capture_id INTEGER PRIMARY KEY REFERENCES captures(id) ON DELETE CASCADE,
                revision INTEGER NOT NULL);
            """ + MarksSchema + VideosSchema + """
            CREATE VIRTUAL TABLE IF NOT EXISTS capture_search USING fts5(
                title, process, note, ocr, collection, tokenize = 'unicode61 remove_diacritics 2');
            INSERT INTO capture_search(rowid, title, process, note, ocr, collection)
            SELECT c.id, c.window_title, c.process_name, c.note,
                COALESCE(c.ocr_text, '') || char(10) || COALESCE(q.text, ''), k.name
            FROM captures c LEFT JOIN collections k ON k.id = c.collection_id
            LEFT JOIN capture_qr q ON q.capture_id = c.id
            WHERE NOT EXISTS (SELECT 1 FROM capture_search s WHERE s.rowid = c.id);
            INSERT INTO meta(key, value) VALUES ('capture_id', (SELECT COALESCE(MAX(id), 0) FROM captures))
            ON CONFLICT(key) DO UPDATE SET value = MAX(CAST(meta.value AS INTEGER), CAST(excluded.value AS INTEGER));
            """);
        // Older builds could index original QR pixels after a redaction. Only derived data is
        // invalidated, once and transactionally; source images, edits and notes stay intact.
        using (var repair = db.BeginTransaction())
        {
            using var migration = db.CreateCommand();
            migration.Transaction = repair;
            migration.CommandText = """
                UPDATE captures SET ocr_text = NULL WHERE id IN (SELECT capture_id FROM capture_marks)
                    AND NOT EXISTS(SELECT 1 FROM meta WHERE key='recognition_safe_output_v1');
                DELETE FROM capture_qr WHERE capture_id IN (SELECT capture_id FROM capture_marks)
                    AND NOT EXISTS(SELECT 1 FROM meta WHERE key='recognition_safe_output_v1');
                UPDATE capture_search SET ocr = '' WHERE rowid IN (SELECT capture_id FROM capture_marks)
                    AND NOT EXISTS(SELECT 1 FROM meta WHERE key='recognition_safe_output_v1');
                INSERT OR IGNORE INTO meta(key, value) VALUES ('recognition_safe_output_v1', '1');
                """;
            migration.ExecuteNonQuery();
            repair.Commit();
        }
        // Only ever raised: an album is never marked older than the newest build that opened it.
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            INSERT INTO meta(key, value) VALUES ('schema', $v)
            ON CONFLICT(key) DO UPDATE SET value = excluded.value WHERE CAST(meta.value AS INTEGER) < excluded.value
            """;
        cmd.Parameters.AddWithValue("$v", SchemaVersion);
        cmd.ExecuteNonQuery();
    }

    /// <summary>Refuses an album whose schema is newer than this build knows, before anything
    /// writes to it, so opening it here can never downgrade or damage it.</summary>
    private static void RequireKnownSchema(SqliteConnection db)
    {
        using var read = db.CreateCommand();
        read.CommandText = "SELECT CAST(value AS INTEGER) FROM meta WHERE key = 'schema'";
        if (read.ExecuteScalar() is long stored && stored > SchemaVersion)
            throw new NewerAlbumException(Loc("Str_Album_NewerSchema"));
    }

    /// <summary>An album made by a newer KillerShot. Not an InvalidDataException, so the recovery
    /// that sets a damaged half-created album aside never moves it.</summary>
    private sealed class NewerAlbumException(string message) : IOException(message);

    private static void Exec(string sql) => Exec(Db, sql);

    private static void Exec(SqliteConnection db, string sql)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static SqliteConnection Db => _db ?? throw new InvalidOperationException(Loc("Str_Lib_NotOpen"));

    /// <summary>The SQLCipher version the open album runs on, for the engine compatibility self-test.</summary>
    internal static string CipherVersion()
    {
        lock (_gate)
        {
            using var cmd = Db.CreateCommand();
            cmd.CommandText = "PRAGMA cipher_version";
            return cmd.ExecuteScalar() as string ?? "";
        }
    }

    private static string Loc(string key) => LocaleManager.Loc(key);

    // ============================================================
    // Adding captures
    // ============================================================

    private static readonly List<(BitmapSource Bmp, DateTime Taken, string Mode, string? Window, string? Process)> _pending = [];

    /// <summary>The most pixel memory waiting captures may hold while the album is locked or
    /// failing: 1 GiB, about eight 8K screenshots.</summary>
    public static long PendingBudgetBytes { get; set; } = 1L << 30;

    private static long _pendingBytes;

    /// <summary>Pixel memory held by captures waiting for the album.</summary>
    public static long PendingBytes { get { lock (_pending) return _pendingBytes; } }

    internal static bool HasPending(BitmapSource image)
    {
        lock (_pending) return _pending.Any(item => ReferenceEquals(item.Bmp, image));
    }

    private static long SizeOf(BitmapSource bmp) => (long)bmp.PixelWidth * bmp.PixelHeight * 4;

    /// <summary>Queues a capture immediately, then stores it in the background. A locked album
    /// or failed write keeps it in memory until a later retry succeeds. Returns false, keeping
    /// everything already queued, when holding this capture would pass the pending budget.</summary>
    public static bool Add(BitmapSource bmp, DateTime taken, string mode, string? window, string? process)
    {
        if (!bmp.IsFrozen) bmp.Freeze();
        long size = SizeOf(bmp);
        lock (_gate)
        lock (_pending)
        {
            if (_pending.Count > 0 && _pendingBytes + size > PendingBudgetBytes) return false;
            _pending.Add((bmp, taken, mode, window, process));
            _pendingBytes += size;
        }
        RaiseChanged();
        _ = RetryPendingAsync();
        return true;
    }

    /// <summary>Stores a capture before returning and gives its id. Throws when the library is
    /// not open. The command line uses this, because its process can end before a background
    /// write finishes.</summary>
    public static long AddNow(BitmapSource bmp, DateTime taken, string mode, string? window, string? process)
    {
        lock (PendingWriter) return AddNowCore(bmp, taken, mode, window, process);
    }

    private static long AddNowCore(BitmapSource bmp, DateTime taken, string mode, string? window, string? process, string? importKey = null)
    {
        if (!bmp.IsFrozen) bmp.Freeze();
        byte[] image = ImageOutput.EncodePng(bmp);
        byte[] thumb = EncodeThumb(bmp);
        long id;
        SqliteConnection album;
        lock (_gate)
        {
            album = Db;
            using var transaction = album.BeginTransaction();
            id = AllocateCaptureId(album, transaction);
            using var cmd = Db.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = """
                INSERT INTO captures(id, taken_utc, width, height, mode, window_title, process_name, thumb, image)
                VALUES ($id, $t, $w, $h, $m, $win, $proc, $thumb, $image);
                """;
            cmd.Parameters.AddWithValue("$id", id);
            cmd.Parameters.AddWithValue("$t", taken.ToUniversalTime().Ticks);
            cmd.Parameters.AddWithValue("$w", bmp.PixelWidth);
            cmd.Parameters.AddWithValue("$h", bmp.PixelHeight);
            cmd.Parameters.AddWithValue("$m", mode);
            cmd.Parameters.AddWithValue("$win", (object?)Trimmed(window) ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$proc", (object?)Trimmed(process) ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$thumb", thumb);
            cmd.Parameters.AddWithValue("$image", image);
            cmd.ExecuteNonQuery();
            IndexText(id, transaction);
            if (importKey != null)
            {
                // Recorded with the capture, so an import whose source cannot be removed is
                // never stored twice.
                using var mark = album.CreateCommand();
                mark.Transaction = transaction;
                mark.CommandText = "INSERT INTO meta(key, value) VALUES ($k, $id);";
                mark.Parameters.AddWithValue("$k", importKey);
                mark.Parameters.AddWithValue("$id", id);
                mark.ExecuteNonQuery();
            }
            transaction.Commit();
            // Keep the committed identity available even before the editor subscribes, or while
            // its notification is queued. Weak keys do not retain old capture bitmaps.
            StoredCaptures.AddOrUpdate(bmp, new StoredCapture(id, _session));
        }
        // The capture is committed. Later indexing, pruning or listeners cannot turn it back
        // into a pending capture and create a duplicate on retry.
        RaiseCaptureStored(bmp, id);
        try
        {
            if (mode == "qr") ReadInitialQr(id, album);
            Prune(album);
            RaiseChanged();
            if (BackgroundWork)
            {
                StartOcr();
                StartQrReading();
            }
        }
        catch (Exception ex) { ReportWriteFailure(ex); }
        if (!_flushingPendingOnThisThread && PendingCount > 0) _ = RetryPendingAsync();
        return id;
    }

    private static string? Trimmed(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static readonly object PendingWriter = new();
    [ThreadStatic] private static bool _flushingPendingOnThisThread;

    /// <summary>Retries retained captures and completes after this attempt finishes. A failed
    /// capture stays queued, so callers can check PendingCount before allowing the app to quit.</summary>
    public static Task RetryPendingAsync() => Task.Run(FlushPending);

    private static void FlushPending()
    {
        lock (PendingWriter)
        {
            _flushingPendingOnThisThread = true;
            try
            {
                while (true)
                {
                    lock (_gate) if (_db == null) return;
                    (BitmapSource Bmp, DateTime Taken, string Mode, string? Window, string? Process) item;
                    lock (_pending)
                    {
                        if (_pending.Count == 0) return;
                        item = _pending[0];
                    }
                    try { AddNow(item.Bmp, item.Taken, item.Mode, item.Window, item.Process); }
                    catch (Exception ex) { ReportWriteFailure(ex); return; }
                    lock (_pending) { _pending.RemoveAt(0); _pendingBytes -= SizeOf(item.Bmp); }
                    RaiseChanged();
                }
            }
            finally { _flushingPendingOnThisThread = false; }
        }
    }

    /// <summary>Captures still waiting for a successful album write.</summary>
    public static int PendingCount { get { lock (_pending) return _pending.Count; } }

    /// <summary>A JPEG of at most 512 pixels on its long side. Thumbnails are what the library
    /// screen draws, so a screen of them never decodes a full capture.</summary>
    private static byte[] EncodeThumb(BitmapSource bmp)
    {
        double scale = Math.Min(1.0, (double)ThumbLongSide / Math.Max(bmp.PixelWidth, bmp.PixelHeight));
        BitmapSource small = scale < 1.0 ? new TransformedBitmap(bmp, new ScaleTransform(scale, scale)) : bmp;
        var enc = new JpegBitmapEncoder { QualityLevel = 88 };
        enc.Frames.Add(BitmapFrame.Create(small));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    /// <summary>Moves the PNGs the old Recent history kept in plain files into the library, then
    /// removes them, so no capture stays readable outside it.</summary>
    private static void ImportRecentFolder(SqliteConnection? database, string recent)
    {
        try
        {
            var dir = new DirectoryInfo(recent);
            if (!dir.Exists) return;
            // A picture the history limit would prune the moment it arrived stays a file in Recent:
            // importing it would store it, prune it and then delete the file, losing it entirely.
            string? kind;
            int amount, room;
            lock (_gate)
            {
                if (!ReferenceEquals(_db, database) || database == null) return;
                (kind, amount) = ParseKeep(Keep);
                room = kind == "count" ? Math.Max(0, amount - Count) : int.MaxValue;
            }
            DateTime cutoff = kind == "days" ? DateTime.Now.AddDays(-amount) : DateTime.MinValue;
            var keep = dir.GetFiles("*.png")
                .Where(f => (RecentCaptures.TakenFrom(f) ?? f.LastWriteTime) >= cutoff)
                .OrderByDescending(f => RecentCaptures.TakenFrom(f) ?? f.LastWriteTime).Take(room)
                .Select(f => f.FullName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var file in dir.GetFiles("*.png").OrderBy(f => f.Name, StringComparer.Ordinal))
            {
                if (!keep.Contains(file.FullName)) continue;
                try
                {
                    lock (PendingWriter)
                    {
                        lock (_gate) if (!ReferenceEquals(_db, database) || database == null) return;
                        // The file's name and contents: identical pictures saved at different
                        // times are separate captures, the same file seen again is not.
                        string key = "legacy_import:" + file.Name + ":" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file.FullName)));
                        if (!HasMeta(database, key))
                            AddNowCore(ImageOutput.Load(file.FullName), RecentCaptures.TakenFrom(file) ?? file.LastWriteTime, "", null, null, key);
                        file.Delete();
                    }
                }
                catch { /* a file that will not load or delete stays where it was */ }
            }
            if (!dir.EnumerateFileSystemInfos().Any()) dir.Delete();
        }
        catch { }
    }

    private static bool HasMeta(SqliteConnection database, string key)
    {
        lock (_gate)
        {
            using var cmd = database.CreateCommand();
            cmd.CommandText = "SELECT 1 FROM meta WHERE key = $k;";
            cmd.Parameters.AddWithValue("$k", key);
            return cmd.ExecuteScalar() != null;
        }
    }

    // ============================================================
    // Reading
    // ============================================================

    /// <summary>Every capture, newest first, or those matching a search. A search matches words
    /// in the window title, the program, the note, the collection and the text in the picture,
    /// each word as a prefix, all words required.</summary>
    public static IReadOnlyList<CaptureItem> Items(string? search = null)
    {
        string? match = MatchExpression(search);
        lock (_gate)
        {
            if (_db == null) return [];
            using var cmd = _db.CreateCommand();
            cmd.CommandText = match == null
                ? "SELECT id, taken_utc, width, height, mode, window_title, process_name, collection_id, note, EXISTS(SELECT 1 FROM capture_qr q WHERE q.capture_id=captures.id AND q.results <> '[]') FROM captures ORDER BY taken_utc DESC"
                : """
                  SELECT id, taken_utc, width, height, mode, window_title, process_name, collection_id, note,
                  EXISTS(SELECT 1 FROM capture_qr q WHERE q.capture_id=captures.id AND q.results <> '[]') FROM captures
                  WHERE id IN (SELECT rowid FROM capture_search WHERE capture_search MATCH $q)
                  ORDER BY taken_utc DESC
                  """;
            if (match != null) cmd.Parameters.AddWithValue("$q", match);
            var list = new List<CaptureItem>();
            try
            {
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    list.Add(new CaptureItem(r.GetInt64(0),
                        new DateTime(r.GetInt64(1), DateTimeKind.Utc).ToLocalTime(),
                        r.GetInt32(2), r.GetInt32(3), r.GetString(4),
                        r.IsDBNull(5) ? null : r.GetString(5),
                        r.IsDBNull(6) ? null : r.GetString(6),
                        r.IsDBNull(7) ? null : r.GetInt64(7),
                        r.IsDBNull(8) ? null : r.GetString(8), r.GetBoolean(9), _session));
                }
            }
            catch (SqliteException) { return []; }   // a search FTS5 cannot parse matches nothing
            return list;
        }
    }

    /// <summary>Turns typed words into an FTS5 expression: each word quoted, as a prefix.</summary>
    private static string? MatchExpression(string? search)
    {
        if (string.IsNullOrWhiteSpace(search)) return null;
        var words = search.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w.Replace("\"", ""))
            .Where(w => w.Length > 0)
            .Select(w => "\"" + w + "\"*");
        string expr = string.Join(" ", words);
        return expr.Length == 0 ? null : expr;
    }

    public static int Count
    {
        get
        {
            lock (_gate)
            {
                if (_db == null) return 0;
                using var cmd = _db.CreateCommand();
                cmd.CommandText = "SELECT count(*) FROM captures";
                return Convert.ToInt32(cmd.ExecuteScalar());
            }
        }
    }

    public static int CountItems(string source)
    {
        lock (_gate)
        {
            if (_db == null) return 0;
            using var command = _db.CreateCommand();
            command.CommandText = source switch
            {
                "all" => "SELECT COUNT(*) FROM captures",
                "c0" => "SELECT COUNT(*) FROM captures c WHERE c.collection_id IS NULL OR NOT EXISTS(SELECT 1 FROM collections k WHERE k.id=c.collection_id)",
                _ => "SELECT COUNT(*) FROM captures WHERE collection_id=$id"
            };
            if (source is not ("all" or "c0"))
            {
                if (!source.StartsWith('c') || !long.TryParse(source.AsSpan(1), System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out long id) || id <= 0) return 0;
                command.Parameters.AddWithValue("$id", id);
            }
            return Convert.ToInt32(command.ExecuteScalar());
        }
    }

    public static IReadOnlyList<CaptureCollection> Collections()
    {
        lock (_gate)
        {
            if (_db == null) return [];
            using var cmd = _db.CreateCommand();
            cmd.CommandText = """
                SELECT c.id, c.name, (SELECT count(*) FROM captures WHERE collection_id = c.id)
                FROM collections c ORDER BY c.name COLLATE NOCASE
                """;
            var list = new List<CaptureCollection>();
            using var r = cmd.ExecuteReader();
            while (r.Read()) list.Add(new CaptureCollection(r.GetInt64(0), r.GetString(1), r.GetInt32(2), _session));
            return list;
        }
    }

    /// <summary>The full capture at its exact pixel size.</summary>
    public static BitmapSource LoadImage(CaptureItem item) => Decode(LoadPng(item), exactPixels: true);

    public static BitmapSource LoadImage(long id)
    {
        if (FolderCaptures.IsFolderId(id)) return FolderCaptures.LoadImage(id);
        byte[] png;
        lock (_gate)
        {
            using var cmd = Db.CreateCommand();
            cmd.CommandText = "SELECT image FROM captures WHERE id = $id";
            cmd.Parameters.AddWithValue("$id", id);
            png = cmd.ExecuteScalar() as byte[] ?? throw new InvalidOperationException(Loc("Str_Lib_Missing"));
        }
        return Decode(png, exactPixels: true);
    }

    /// <summary>The PNG exactly as stored, for exporting without re-encoding.</summary>
    public static byte[] LoadPng(CaptureItem item)
    {
        lock (_gate)
        {
            if (!IsCurrent(item)) throw new InvalidOperationException(Loc("Str_Album_Changed"));
            return LoadPng(item.Id);
        }
    }

    public static byte[] LoadPng(long id)
    {
        if (FolderCaptures.IsFolderId(id)) return FolderCaptures.LoadPng(id);
        lock (_gate)
        {
            using var cmd = Db.CreateCommand();
            cmd.CommandText = "SELECT image FROM captures WHERE id = $id";
            cmd.Parameters.AddWithValue("$id", id);
            return cmd.ExecuteScalar() as byte[] ?? throw new InvalidOperationException(Loc("Str_Lib_Missing"));
        }
    }

    /// <summary>A larger, bounded decode for the album's selected photo. The view owns its single cached result.</summary>
    public static BitmapSource LoadPreview(CaptureItem item)
    {
        // A recording in a folder has no picture of its own to decode, only the poster Windows makes.
        if (FolderCaptures.IsFolderId(item.Id) && VideoCaptures.IsVideo(item))
            return FolderCaptures.LoadPoster(item.Id, 2048) ?? throw new InvalidOperationException(LocaleManager.Loc("Str_Lib_Missing"));
        using Stream stream = FolderCaptures.IsFolderId(item.Id)
            ? new FileStream(FolderCaptures.PathOf(item.Id) ?? throw new InvalidOperationException(LocaleManager.Loc("Str_Lib_Missing")),
                FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)
            : new MemoryStream(LoadOutputPng(item));
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile,
            BitmapCacheOption.None);
        var frame = decoder.Frames[0];
        int width = frame.PixelWidth, height = frame.PixelHeight;
        stream.Position = 0;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.PreservePixelFormat;
        if (width >= height) image.DecodePixelWidth = Math.Min(2048, width);
        else image.DecodePixelHeight = Math.Min(2048, height);
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    /// <summary>A capture's thumbnail, cached. Null when it no longer exists.</summary>
    public static BitmapSource? LoadThumb(CaptureItem item)
    {
        return FolderCaptures.IsFolderId(item.Id) ? FolderCaptures.LoadThumb(item.Id) : LoadStoredThumb(item.Id, item.Session);
    }

    public static BitmapSource? LoadThumb(long id)
    {
        return FolderCaptures.IsFolderId(id) ? FolderCaptures.LoadThumb(id) : LoadStoredThumb(id, Volatile.Read(ref _session));
    }

    private static long _thumbnailGeneration;

    private static BitmapSource? LoadStoredThumb(long id, long session)
    {
        long generation = Volatile.Read(ref _thumbnailGeneration);
        if (session != Volatile.Read(ref _session)) return null;
        if (ThumbnailCache.Get(session, id) is { } cached) return cached;
        byte[] jpg;
        lock (_gate)
        {
            if (_db == null || session != _session) return null;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT thumb FROM captures WHERE id = $id";
            cmd.Parameters.AddWithValue("$id", id);
            if (cmd.ExecuteScalar() is not byte[] bytes) return null;
            jpg = bytes;
        }
        var bmp = Decode(jpg, exactPixels: false);
        lock (_gate)
        {
            if (_db == null || session != _session || generation != _thumbnailGeneration) return null;
            ThumbnailCache.Put(session, id, bmp);
        }
        return bmp;
    }

    private static void ClearThumbCache()
    {
        _thumbnailGeneration++;
        ThumbnailCache.Clear(folders: false);
    }

    private static BitmapSource Decode(byte[] bytes, bool exactPixels) =>
        ImageOutput.Load(bytes, exactPixels ? ImageOutput.MaxPixels : (long)ThumbLongSide * ThumbLongSide);

    // ============================================================
    // Changing captures and collections
    // ============================================================

    private static void RequireSession(long? expectedSession)
    {
        if (expectedSession.HasValue && (_db == null || _session != expectedSession.Value))
            throw new InvalidOperationException(Loc("Str_Album_Changed"));
    }

    public static void Delete(IEnumerable<long> ids, long? expectedSession = null)
    {
        var deleted = new List<long>();
        long session;
        lock (_gate)
        {
            RequireSession(expectedSession);
            session = _session;
            using var tx = Db.BeginTransaction();
            foreach (long id in ids)
            {
                using var cmd = Db.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "DELETE FROM captures WHERE id = $id; DELETE FROM capture_search WHERE rowid = $id;";
                cmd.Parameters.AddWithValue("$id", id);
                cmd.ExecuteNonQuery();
                ThumbnailCache.Remove(_session, id);
                deleted.Add(id);
            }
            tx.Commit();
        }
        // A deleted recording's decrypted playback copy goes with it. Queued, since a caller may
        // still hold this gate and playback takes its own lock before this one.
        _ = Task.Run(() => { foreach (long id in deleted) VideoCaptures.ForgetPlayback(session, id); });
        RaiseChanged();
    }

    /// <summary>Puts captures in a collection, or takes them out of any with null.</summary>
    public static void Move(IEnumerable<long> ids, long? collectionId, long? expectedSession = null)
    {
        lock (_gate)
        {
            RequireSession(expectedSession);
            using var tx = Db.BeginTransaction();
            foreach (long id in ids)
            {
                using var cmd = Db.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "UPDATE captures SET collection_id = $c WHERE id = $id";
                cmd.Parameters.AddWithValue("$c", (object?)collectionId ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$id", id);
                cmd.ExecuteNonQuery();
                IndexText(id, tx);
            }
            tx.Commit();
        }
        RaiseChanged();
    }

    public static void SetNote(long id, string? note, long? expectedSession = null)
    {
        lock (_gate)
        {
            RequireSession(expectedSession);
            using var tx = Db.BeginTransaction();
            using var cmd = Db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE captures SET note = $n WHERE id = $id";
            cmd.Parameters.AddWithValue("$n", (object?)Trimmed(note) ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
            IndexText(id, tx);
            tx.Commit();
        }
        RaiseChanged();
    }

    public static long CreateCollection(string name, IEnumerable<long>? moveIn = null, long? expectedSession = null)
    {
        long id;
        lock (_gate)
        {
            RequireSession(expectedSession);
            using var tx = Db.BeginTransaction();
            using var cmd = Db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "INSERT INTO collections(name, created_utc) VALUES ($n, $t); SELECT last_insert_rowid();";
            cmd.Parameters.AddWithValue("$n", name.Trim());
            cmd.Parameters.AddWithValue("$t", DateTime.UtcNow.Ticks);
            id = (long)cmd.ExecuteScalar()!;
            if (moveIn != null)
                foreach (long capture in moveIn)
                {
                    using var move = Db.CreateCommand();
                    move.Transaction = tx;
                    move.CommandText = "UPDATE captures SET collection_id = $collection WHERE id = $capture";
                    move.Parameters.AddWithValue("$collection", id);
                    move.Parameters.AddWithValue("$capture", capture);
                    move.ExecuteNonQuery();
                    IndexText(capture, tx);
                }
            tx.Commit();
        }
        RaiseChanged();
        return id;
    }

    public static void RenameCollection(long id, string name, long? expectedSession = null)
    {
        lock (_gate)
        {
            RequireSession(expectedSession);
            using var tx = Db.BeginTransaction();
            using var cmd = Db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE collections SET name = $n WHERE id = $id";
            cmd.Parameters.AddWithValue("$n", name.Trim());
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
            ReindexCollection(id, tx);
            tx.Commit();
        }
        RaiseChanged();
    }

    /// <summary>Removes a collection. Its captures stay in the library, in no collection.</summary>
    public static void DeleteCollection(long id, long? expectedSession = null)
    {
        lock (_gate)
        {
            RequireSession(expectedSession);
            using var tx = Db.BeginTransaction();
            var members = MembersOf(id, tx);
            using var cmd = Db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE captures SET collection_id = NULL WHERE collection_id = $id; DELETE FROM collections WHERE id = $id; DELETE FROM meta WHERE key = $color;";
            cmd.Parameters.AddWithValue("$id", id);
            cmd.Parameters.AddWithValue("$color", "setting.CollectionColor." + id.ToString(System.Globalization.CultureInfo.InvariantCulture));
            cmd.ExecuteNonQuery();
            foreach (long m in members) IndexText(m, tx);
            tx.Commit();
        }
        RaiseChanged();
    }

    private static List<long> MembersOf(long collectionId, SqliteTransaction? tx = null)
    {
        using var cmd = Db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT id FROM captures WHERE collection_id = $id";
        cmd.Parameters.AddWithValue("$id", collectionId);
        var ids = new List<long>();
        using var r = cmd.ExecuteReader();
        while (r.Read()) ids.Add(r.GetInt64(0));
        return ids;
    }

    private static void ReindexCollection(long collectionId, SqliteTransaction tx)
    {
        foreach (long m in MembersOf(collectionId, tx)) IndexText(m, tx);
    }

    /// <summary>Rewrites one capture's row in the search index from its current values.</summary>
    private static void IndexText(long id, SqliteTransaction? tx = null)
    {
        using var cmd = (tx?.Connection ?? Db).CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            DELETE FROM capture_search WHERE rowid = $id;
            INSERT INTO capture_search(rowid, title, process, note, ocr, collection)
            SELECT c.id, c.window_title, c.process_name, c.note, COALESCE(c.ocr_text, '') || char(10) || COALESCE(q.text, ''), k.name
            FROM captures c LEFT JOIN collections k ON k.id = c.collection_id
            LEFT JOIN capture_qr q ON q.capture_id = c.id WHERE c.id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    // ============================================================
    // History limit
    // ============================================================

    /// <summary>"all" (the default), "count:N" or "days:N", chosen in Capture settings.</summary>
    public static string Keep
    {
        get => GetAlbumSetting("LibraryKeep") is string k && ParseKeep(k).Kind != null ? k : "all";
        set
        {
            SqliteConnection database;
            lock (_gate) { SetAlbumSetting("LibraryKeep", value); database = Db; }
            // A failed prune is reported like a failed write, never lost with the task.
            Task.Run(() =>
            {
                try { Prune(database); }
                catch (Exception error) { ReportWriteFailure(error); }
            });
        }
    }

    private const int MaxKeepDays = 36500;

    public static (string? Kind, int Amount) ParseKeep(string keep)
    {
        if (keep == "all") return ("all", 0);
        var parts = keep.Split(':');
        if (parts.Length == 2 && parts[0] is ("count" or "days") &&
            int.TryParse(parts[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int n) && n > 0)
            // A day count past a century would overflow the cutoff date; nothing that old exists.
            return (parts[0], parts[0] == "days" ? Math.Min(n, MaxKeepDays) : n);
        return (null, 0);
    }

    /// <summary>How many captures a history limit would delete from the open album now.</summary>
    internal static int CountBeyond(string keep)
    {
        lock (_gate)
        {
            if (_db == null) return 0;
            using var cmd = _db.CreateCommand();
            if (BeyondKeep(cmd, keep, DateTime.UtcNow) is not { } beyond) return 0;
            cmd.CommandText = $"SELECT count(*) FROM ({beyond})";
            return Convert.ToInt32(cmd.ExecuteScalar());
        }
    }

    /// <summary>The query for the captures beyond a limit, with its value set on the command. Null when there is no limit.</summary>
    private static string? BeyondKeep(SqliteCommand command, string keep, DateTime now)
    {
        var (kind, amount) = ParseKeep(keep);
        if (kind == "count")
        {
            command.Parameters.AddWithValue("$n", amount);
            return "SELECT id FROM captures ORDER BY taken_utc DESC LIMIT -1 OFFSET $n";
        }
        if (kind != "days") return null;
        command.Parameters.AddWithValue("$t", now.AddDays(-amount).Ticks);
        return "SELECT id FROM captures WHERE taken_utc < $t";
    }

    /// <summary>Removes the captures beyond the history limit, oldest first.</summary>
    private static void Prune(SqliteConnection? expectedDatabase = null)
    {
        var removed = new List<long>();
        long session;
        lock (_gate)
        {
            if (_db == null || (expectedDatabase != null && !ReferenceEquals(_db, expectedDatabase))) return;
            session = _session;
            string keep = Keep;
            var now = DateTime.UtcNow;
            using var transaction = _db.BeginTransaction();
            // The ids first, so the pruned recordings' playback copies can go with them.
            using (var select = _db.CreateCommand())
            {
                select.Transaction = transaction;
                if (BeyondKeep(select, keep, now) is not { } ids) return;
                select.CommandText = ids;
                using var rows = select.ExecuteReader();
                while (rows.Read()) removed.Add(rows.GetInt64(0));
            }
            if (removed.Count == 0) return;
            using var cmd = _db.CreateCommand();
            cmd.Transaction = transaction;
            string beyond = BeyondKeep(cmd, keep, now)!;
            cmd.CommandText = $"""
                DELETE FROM capture_search WHERE rowid IN ({beyond});
                DELETE FROM captures WHERE id IN ({beyond});
                """;
            cmd.ExecuteNonQuery();
            transaction.Commit();
            ClearThumbCache();
        }
        // Queued, like Close: playback takes its own lock before PendingWriter and this gate, and
        // a capture save prunes while holding PendingWriter.
        _ = Task.Run(() => { foreach (long id in removed) VideoCaptures.ForgetPlayback(session, id); });
        RaiseChanged();
    }
}
