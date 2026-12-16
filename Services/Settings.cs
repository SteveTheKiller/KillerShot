using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace KillerShot
{
    /// <summary>
    /// Flat key/value settings in %APPDATA%\KillerShot\settings.json, the same shape the rest of the
    /// family uses. Every read and write is best-effort: a corrupt or unwritable file costs the saved
    /// choices, never a crash on startup or a failed capture.
    /// </summary>
    internal static class Settings
    {
        private static readonly object Gate = new();
        private static string Dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "KillerShot");
        private static string FilePath => Path.Combine(Dir, "settings.json");

        /// <summary>The folder the settings are in, for what is kept beside them.</summary>
        internal static string Folder { get { lock (Gate) return Dir; } }

        /// <summary>Points the settings at another folder. Used by the self-tests so a test run
        /// never touches the user's choices. Call before the first read.</summary>
        internal static void UseFolder(string dir)
        {
            lock (Gate)
            {
                Dir = dir;
                _cache = null;
                Pending.Clear();
            }
        }

        private static Dictionary<string, string>? _cache;
        // A choice that could not be written yet, with the value the file held when it was made.
        // It is replayed only while the file still holds that value, so a newer write from
        // another process wins over an older choice that failed.
        private static readonly Dictionary<string, (string Value, string? Base)> Pending = [];

        private static Dictionary<string, string> Load()
        {
            if (_cache != null) return _cache;
            // A sharing violation or denied read is usually another program holding the file for
            // a moment: retry briefly, and never cache the empty fallback, or the whole session
            // runs on empty settings (the default album instead of the chosen one, say).
            for (int attempt = 0; ; attempt++)
            {
                try { return _cache = ReadCurrent(); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException && attempt < 3)
                { Thread.Sleep(30); }
                catch { return []; }
            }
        }

        private static Dictionary<string, string> ReadCurrent(bool preserveCorrupt = false)
        {
            try
            {
                using var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);
                return JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
            }
            catch (FileNotFoundException) { return []; }
            catch (DirectoryNotFoundException) { return []; }
            catch (JsonException)
            {
                if (preserveCorrupt) PreserveCorrupt();
                return [];
            }
        }

        /// <summary>Keeps one copy of a damaged settings file. A write that keeps failing would
        /// otherwise leave a new copy on every attempt, and a failed copy never blocks the write.</summary>
        private static void PreserveCorrupt()
        {
            try
            {
                byte[] damaged = File.ReadAllBytes(FilePath);
                foreach (string copy in Directory.EnumerateFiles(Dir, "settings.json.corrupt-*"))
                {
                    try { if (new FileInfo(copy).Length == damaged.Length && File.ReadAllBytes(copy).AsSpan().SequenceEqual(damaged)) return; }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                }
                File.WriteAllBytes(FilePath + ".corrupt-" + DateTime.UtcNow.Ticks, damaged);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }

        private static FileStream AcquireWriteLock()
        {
            string path = Path.Combine(Dir, "settings.json.lock");
            var clock = Stopwatch.StartNew();
            while (true)
            {
                try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
                catch (IOException) when (clock.Elapsed < TimeSpan.FromSeconds(5)) { Thread.Sleep(25); }
            }
        }

        internal static string? Get(string key)
        {
            lock (Gate) return Pending.TryGetValue(key, out var pending) ? pending.Value : Load().TryGetValue(key, out var v) ? v : null;
        }

        internal static void Set(string key, string value)
        {
            try { SetRequired(key, value); }
            catch
            {
                lock (Gate)
                {
                    var cache = Load();
                    // An earlier failed choice for the same key keeps its base: the file has not
                    // moved on since then as far as this process knows.
                    string? baseValue = Pending.TryGetValue(key, out var earlier) ? earlier.Base
                        : cache.TryGetValue(key, out var known) ? known : null;
                    cache[key] = value;
                    Pending[key] = (value, baseValue);
                }
            }
        }

        /// <summary>Persists a setting before changing the cache. Lifecycle changes must fail
        /// visibly when they cannot record the file to reopen next time.</summary>
        /// <param name="value">Null removes the setting.</param>
        internal static void SetRequired(string key, string? value)
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Dir);
                using var writeLock = AcquireWriteLock();
                // Re-read while locked so another process's settings survive this write.
                var current = ReadCurrent(preserveCorrupt: true);
                bool hasPending = Pending.Count != 0;
                foreach (var pending in Pending)
                {
                    string? onDisk = current.TryGetValue(pending.Key, out var disk) ? disk : null;
                    if (onDisk == pending.Value.Base) current[pending.Key] = pending.Value.Value;
                }
                if (!hasPending && (value == null ? !current.ContainsKey(key) : current.TryGetValue(key, out var old) && old == value))
                {
                    _cache = current;
                    Pending.Clear();
                    return;
                }
                if (value == null) current.Remove(key);
                else current[key] = value;
                string temp = Path.Combine(Dir, $"settings.json.{Guid.NewGuid():N}.tmp");
                try
                {
                    using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        JsonSerializer.Serialize(stream, current, new JsonSerializerOptions { WriteIndented = true });
                        stream.Flush(true);
                    }
                    File.Move(temp, FilePath, true);
                    _cache = current;
                    Pending.Clear();
                }
                finally { try { File.Delete(temp); } catch { } }
            }
        }

        internal static bool GetBool(string key, bool fallback) => Get(key) switch
        {
            "1" => true,
            "0" => false,
            _ => fallback,
        };

        internal static void SetBool(string key, bool value) => Set(key, value ? "1" : "0");
    }
}
