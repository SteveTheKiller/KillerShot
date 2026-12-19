using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;



namespace KillerShot.Files
{
    // Real Windows shell icons, cached per extension and per size, so a 100k-result search costs
    // a handful of shell calls rather than 100k. SHGFI_USEFILEATTRIBUTES resolves the icon from
    // the extension string alone with no disk access, except for the few types that carry a
    // per-file icon (.exe, .ico, .lnk).
    //
    // Two sources, because SHGetFileInfo can only ever hand back 16px or 32px:
    //   - 32px and below come straight from SHGetFileInfo, the cheap path the list view uses.
    //   - 48px and above go through the system image list (SHGetImageList), which is the only
    //     way to reach the 48px extra-large and 256px jumbo images the icon view needs.
    //
    // The 32px path stays the default so nothing about the list view changes: it draws at 18
    // logical px and downsampling 32 -> 18 is free, while at the 250% app zoom ceiling it is
    // still only 45px from a 32px source. Note SHGFI_LARGEICON is 0 - large is the default and
    // SMALLICON is the opt-in flag - so that OR is documentation rather than arithmetic.
    public static class IconCache
    {
        private static readonly Dictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);
        // Match the picker's 256-entry thumbnail budget. Shell and brand icons remain shared.
        private const int ThumbnailLimit = 256;

        // Per-file icons (exe, ico, lnk, folders) are one entry per path, so a long browse would
        // otherwise grow without end. Bounded like the thumbnails, least recently used first out.
        private const int PerFileLimit = 256;
        private static readonly Dictionary<string, LinkedListNode<(string Key, ImageSource? Image)>> PerFile = new(StringComparer.OrdinalIgnoreCase);
        private static readonly LinkedList<(string Key, ImageSource? Image)> PerFileLru = new();

        /// <summary>Test seam: how many per-file shell icons are held.</summary>
        internal static int PerFileIconCount { get { lock (PerFile) return PerFile.Count; } }
        private sealed record Thumbnail(string Key, string Path, long Timestamp, long Generation, ImageSource? Image);
        private static long ThumbnailGeneration;
        private static readonly Dictionary<string, LinkedListNode<Thumbnail>> Thumbnails = new(StringComparer.OrdinalIgnoreCase);
        private static readonly LinkedList<Thumbnail> ThumbnailLru = new();
        private static readonly Dictionary<string, Task<long?>> MetadataRequests = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Task<ImageSource?>> ThumbnailRequests = new(StringComparer.OrdinalIgnoreCase);

        // Formats WIC can decode directly, so these get a real thumbnail of the image itself
        // rather than the generic per-extension icon every other file type shares.
        private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".tif", ".tiff", ".webp"
        };

        // Videos get the frame Windows' thumbnail handler makes, the same poster the library shows
        // for a recording. A type with no handler installed falls back to its file-type icon.
        private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".mp4", ".m4v", ".mov", ".wmv", ".avi", ".mkv", ".webm"
        };

        private static bool HasThumbnail(string ext) => ImageExtensions.Contains(ext) || VideoExtensions.Contains(ext);

        /// <summary>True when For() answers this path with a real picture thumbnail rather than a
        /// shared file-type icon - the tiles use it to decide which art casts a drop shadow.</summary>
        public static bool IsPhoto(string filePath, bool isDirectory)
            => !isDirectory && HasThumbnail(System.IO.Path.GetExtension(filePath));

        // ── Brand icon pack (brand\icons, normalized into Resources\icons) ───────────────
        //
        // Every directory in the app is drawn from here rather than from the shell, so the tree,
        // the bookmarks, the listing, the tab strip, recents and the overflow list all agree.
        // Loaded once and FROZEN: one bitmap is shared by every row, and a frozen ImageSource is
        // safe to hand to the background threads the listing decodes on.
        //
        // A missing or unloadable resource yields null, and the caller falls through to the real
        // shell icon rather than drawing a blank row.

        /// <summary>
        /// A named icon from the brand pack (Resources\icons), loaded once and frozen. Public so
        /// the tab strip can ask for a specific one by name - TabFolderIconConverter maps a tab's
        /// kind to its art. Null if the resource is missing, so callers fall back rather than
        /// drawing blank.
        /// </summary>
        private static readonly Dictionary<string, ImageSource?> ArtCache =
            new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The icon pack the active theme draws from: the period Chicago95 art under
        /// Resources\icons\98 on a flat theme, the brand pack at Resources\icons everywhere else.
        /// Read from the live UseDialogCaption palette token rather than the theme
        /// name, the same way the rounded-corner suppression does, so any future flat theme gets
        /// it for free.
        ///
        /// The two packs carry the SAME 24 filenames at the same 160px canvas, so this is a
        /// prefix and nothing else - no per-name table to keep in sync, and a name that only the
        /// brand pack has still resolves, because a miss under 98\ falls back below.
        /// </summary>
        private static string Pack => Application.Current?.TryFindResource("UseDialogCaption") is true ? "98/" : string.Empty;

        public static ImageSource? Art(string name, int pixels = 16)
        {
            Application.Current?.Dispatcher.VerifyAccess();
            string pack = Pack;
            bool small = pack.Length > 0 && pixels < 32;

            // Cached by PACK AND name, not name alone. The tab strip asks per tab per repaint, and
            // without this every repaint would decode the PNG again; a null is cached too, so a
            // missing resource costs one failed load rather than one per frame. Keying the pack in
            // lets both sets sit in the cache at once, so switching theme and back does not redecode
            // and cannot hand back the other theme's art.
            string key = pack + (small ? "small_" : string.Empty) + name;

            lock (ArtCache)
            {
                if (ArtCache.TryGetValue(key, out var hit)) return hit;

                // Native small artwork retains details lost by shrinking dithered 32px art.
                var img = small ? Load(pack + "small_" + name) : null;
                img ??= Load(pack + name);

                // A 98 pack that is missing one of the names falls back to the brand art rather
                // than drawing blank. Nothing is missing today; this is so adding a 25th brand icon
                // cannot silently break the flat theme before its period version is drawn.
                if (img == null && pack.Length > 0) img = Load(name);

                ArtCache[key] = img;
                return img;
            }
        }

        private static BitmapImage? Load(string relative)
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri($"pack://application:,,,/Resources/icons/{relative}.png");
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                bmp.Freeze();          // frozen, so the listing's background threads can use it
                return bmp;
            }
            catch { return null; }     // missing or unreadable - the caller caches the null
        }

        /// <summary>The recents button's art, bound straight from FilePane.xaml.</summary>
        public static ImageSource? RecentsArt => Art("recents_icon");

        // Properties, NOT static readonly fields. A field would resolve the pack once at type
        // initialization and pin every folder in the app to whichever theme happened to be active
        // at startup; Art() is cached, so asking per call costs a dictionary hit.
        private static ImageSource? GenericFolder => Art("folder_icon");
        private static ImageSource? DriveArt      => Art("drive_icon");
        private static ImageSource? ThisPcArt     => Art("my_pc_icon");

        /// <summary>
        /// Special folders mapped to their art's NAME, by real path. Built once - each
        /// GetFolderPath is a registry read and this is asked per row.
        ///
        /// It holds names rather than resolved ImageSources on purpose: a map of bitmaps is built
        /// at type initialization and would pin every special folder to the icon pack that was
        /// active at startup, so switching to or from the flat theme would leave Documents,
        /// Downloads and the rest drawing the other theme's art. The name is resolved through the
        /// cached Art() at draw time instead.
        /// </summary>
        private static readonly Dictionary<string, string> FolderArt = BuildFolderArt();

        private static Dictionary<string, string> BuildFolderArt()
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            void Add(Environment.SpecialFolder f, string art)
            {
                try
                {
                    string p = Environment.GetFolderPath(f);
                    if (!string.IsNullOrEmpty(p)) map[p.TrimEnd('\\')] = art;
                }
                catch { }
            }
            Add(Environment.SpecialFolder.UserProfile,  "home_folder_icon");
            Add(Environment.SpecialFolder.Desktop,      "desktop_folder_icon");
            Add(Environment.SpecialFolder.MyDocuments,  "documents_folder_icon");
            Add(Environment.SpecialFolder.MyPictures,   "pictures_folder_icon");
            Add(Environment.SpecialFolder.MyMusic,      "music_folder_icon");
            Add(Environment.SpecialFolder.MyVideos,     "videos_folder_icon");
            Add(Environment.SpecialFolder.Favorites,    "favorites_folder_icon");
            Add(Environment.SpecialFolder.ProgramFiles, "program_files_icon");
            Add(Environment.SpecialFolder.Windows,      "windows_folder_icon");

            // Downloads has no SpecialFolder member on net48 - it is a KNOWNFOLDERID only - and
            // it is the folder people pick out by its icon more than any other.
            try
            {
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrEmpty(home))
                    map[Path.Combine(home, "Downloads").TrimEnd('\\')] = "downloads_folder_icon";
            }
            catch { }

            // NOTE: SpecialFolder.Recent has no art yet, so it is deliberately absent and falls
            // through to the generic folder. Add "recent_folder_icon" here when it exists.
            return map;
        }

        /// <summary>
        /// The brand art for a directory: its own if it is a special folder, the drive or This PC
        /// art for those, and the generic folder for everything else. Null only when the resource
        /// failed to load, which sends the caller back to the shell icon.
        /// </summary>
        private static ImageSource? FolderArtFor(string path, int pixels)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (Browser.IsThisPc(path)) return Art("my_pc_icon", pixels);
            if (path.Length <= 3) return Art("drive_icon", pixels);
            var generic = Art("folder_icon", pixels);

            return FolderArt.TryGetValue(path.TrimEnd('\\'), out var name)
                 ? Art(name, pixels) ?? generic
                 : generic;
        }

        /// <summary>The 32px icon. Kept as the default so existing callers are unaffected.</summary>
        public static ImageSource? For(string filePath) => For(filePath, 32);

        public static async Task<ImageSource?> ForAsync(string path, int pixels, bool isDirectory = false,
            CancellationToken token = default)
            => (await ForTileAsync(path, pixels, isDirectory, token)).Image;

        /// <summary>What a tile draws right now, whether it is a real picture (which casts the tile
        /// shadow), and, when the picture took longer than the wait, the still-running decode that
        /// delivers it later. The tile shows the file-type icon meanwhile, never a blank square.</summary>
        public readonly record struct TileImage(ImageSource? Image, bool IsThumbnail, Task<ImageSource?>? Late);

        // Video posters come from the shell's thumbnail handler, which can take seconds per file.
        // Two at a time keeps a folder of recordings from flooding the thread pool, and the queue
        // waits off the UI thread.
        private static readonly SemaphoreSlim PosterGate = new(2);

        public static async Task<TileImage> ForTileAsync(string path, int pixels, bool isDirectory = false,
            CancellationToken token = default)
        {
            Application.Current?.Dispatcher.VerifyAccess();
            // Capture theme resources before the worker touches the shell or decodes file bytes.
            var folderArt = isDirectory ? FolderArtFor(path, pixels) : null;
            var documentArt = Art("text_document_icon", pixels);
            string? full = null;
            try { if (!isDirectory && HasThumbnail(Path.GetExtension(path))) full = Path.GetFullPath(path); }
            catch { }
            if (full == null)
                return new(await Bounded(Task.Run(() => ForCore(path, pixels, isDirectory, folderArt, documentArt), token), token), false, null);

            Task<ImageSource?>? thumbnail = null;
            try
            {
                long started = System.Diagnostics.Stopwatch.GetTimestamp();
                Task<T> Within<T>(Func<Task<T>> start)
                {
                    token.ThrowIfCancellationRequested();
                    if (System.Diagnostics.Stopwatch.GetElapsedTime(started) >= TimeSpan.FromSeconds(2)) throw new TimeoutException();
                    var pending = start();
                    var remaining = TimeSpan.FromSeconds(2) - System.Diagnostics.Stopwatch.GetElapsedTime(started);
                    if (remaining <= TimeSpan.Zero) throw new TimeoutException();
                    return pending.WaitAsync(remaining, token);
                }
                var timestamp = await Within(() => Shared(MetadataRequests, full, () =>
                {
                    try { return File.Exists(full) ? (long?)File.GetLastWriteTimeUtc(full).Ticks : null; }
                    catch { return null; }
                }));
                if (timestamp is long version)
                {
                    int shil = ShilFor(pixels);
                    string key = full + "|" + shil + "|" + pixels + "|thumb|" + version;
                    var image = await Within(() => thumbnail = SharedAsync(ThumbnailRequests, key, () => ThumbnailWork(full, key, pixels, shil)));
                    if (image != null) return new(image, true, null);
                }
            }
            catch (TimeoutException) { }
            // No picture in time, or none at all (a video type with no thumbnail handler): the
            // type icon. A decode still running hands its result over when it lands.
            var icon = await Bounded(Task.Run(() => ForCore(path, pixels, false, null, documentArt, skipThumbnail: true), token), token);
            return new(icon, false, thumbnail is { IsCompleted: false } ? Quiet(thumbnail) : null);
        }

        // A late decode that throws just means the icon stays; the tile never sees the fault.
        private static async Task<ImageSource?> Quiet(Task<ImageSource?> work)
        {
            try { return await work; }
            catch (Exception) { return null; }
        }

        private static async Task<ImageSource?> Bounded(Task<ImageSource?> work, CancellationToken token)
        {
            try { return await work.WaitAsync(TimeSpan.FromSeconds(2), token); }
            catch (TimeoutException) { return null; }
        }

        private static async Task<ImageSource?> ThumbnailWork(string full, string key, int pixels, int shil)
        {
            if (!VideoExtensions.Contains(Path.GetExtension(full))) return ImageThumbnail(full, pixels, shil);
            // A poster already decoded skips the queue behind slow ones.
            lock (Thumbnails)
                if (Thumbnails.TryGetValue(key, out var hit))
                {
                    ThumbnailLru.Remove(hit);
                    ThumbnailLru.AddLast(hit);
                    return hit.Value.Image;
                }
            await PosterGate.WaitAsync().ConfigureAwait(false);
            try { return ImageThumbnail(full, pixels, shil); }
            finally { PosterGate.Release(); }
        }

        private static Task<T> Shared<T>(Dictionary<string, Task<T>> requests, string key, Func<T> read)
            => SharedAsync(requests, key, () => Task.FromResult(read()));

        private static Task<T> SharedAsync<T>(Dictionary<string, Task<T>> requests, string key, Func<Task<T>> read)
        {
            lock (requests)
            {
                if (requests.TryGetValue(key, out var pending)) return pending;
                var work = Task.Run(read);
                requests.Add(key, work);
                _ = work.ContinueWith(completed =>
                {
                    lock (requests)
                        if (requests.TryGetValue(key, out var current) && ReferenceEquals(current, completed)) requests.Remove(key);
                }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                return work;
            }
        }

        /// <summary>The icon at the smallest shell size that covers <paramref name="px"/>.</summary>
        /// <param name="isDirectory">
        /// Folders have no extension to key on, and the extension-only fast path would answer a
        /// folder with the generic unknown-file icon. Setting this resolves by real path instead,
        /// which costs a disk touch per folder but is also what picks up a custom folder icon.
        /// </param>
        public static ImageSource? For(string filePath, int px, bool isDirectory = false)
        {
            Application.Current?.Dispatcher.VerifyAccess();
            return ForCore(filePath, px, isDirectory, isDirectory ? FolderArtFor(filePath, px) : null,
                Art("text_document_icon", px));
        }

        private static ImageSource? ForCore(string filePath, int px, bool isDirectory,
            ImageSource? folderArt, ImageSource? documentArt, bool skipThumbnail = false)
        {
            // Directories are drawn from the brand pack, never the shell: its own art for a
            // special folder, drive or This PC art for those, the generic folder for the rest.
            if (isDirectory)
            {
                var art = folderArt;
                if (art != null) return art;
            }

            string ext;
            try { ext = Path.GetExtension(filePath); } catch { ext = string.Empty; }
            if (string.IsNullOrEmpty(ext)) ext = ".";

            // Per-file: types whose icon is baked into the file itself rather than shared by
            // every file of that type. Folders can carry a custom icon too (desktop.ini), so a
            // browsed directory is resolved by path rather than as one shared folder glyph.
            bool perFile = isDirectory
                        || ext.Equals(".exe", StringComparison.OrdinalIgnoreCase)
                        || ext.Equals(".ico", StringComparison.OrdinalIgnoreCase)
                        || ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase);

            int shil = ShilFor(px);

            // Real thumbnail rather than a shared icon, for the formats WIC can decode. Keyed on
            // the write time so an edited image's thumbnail refreshes instead of showing a stale
            // cached decode.
            //
            if (!skipThumbnail && !isDirectory && HasThumbnail(ext))
            {
                var thumb = ImageThumbnail(filePath, px, shil);
                if (thumb != null) return thumb;
                // Falls through to the generic icon below on any failure (corrupt file, unsupported
                // variant of the format, file gone by the time it is read, etc.) rather than a
                // blank tile.
            }

#if !(NET48 || WINDOWS)
            // Linux has no shell to ask for a type icon, so the file dialog's drawn page and picture stand in.
            return Services.ShellIcons.Small(filePath, isDirectory);
#else
            // Keep the document artwork when this app is the registered handler. Real image
            // thumbnails take precedence so assigning an image association never hides its contents.
            if (!isDirectory && HandledByThisApp(ext))
            {
                var doc = documentArt;
                if (doc != null) return doc;
            }

            string key = (perFile ? filePath : ext) + "|" + shil + (isDirectory ? "|d" : string.Empty);
            if (perFile)
            {
                // A rebuilt exe or an edited desktop.ini gets a new key rather than the old icon.
                long written;
                try { written = File.GetLastWriteTimeUtc(filePath).Ticks; } catch { written = 0; }
                key += "|" + written;
                lock (PerFile)
                    if (PerFile.TryGetValue(key, out var node))
                    {
                        PerFileLru.Remove(node);
                        PerFileLru.AddLast(node);
                        return node.Value.Image;
                    }
            }
            else
                lock (Cache)
                    if (Cache.TryGetValue(key, out var hit)) return hit;

            string target = perFile ? filePath : "x" + ext;
            bool real = perFile;

            BitmapSource? Load()
            {
                var loaded = shil == SHIL_LARGE ? LoadSmallPath(target, real)
                                                : LoadFromImageList(target, real, shil);
                // The image list can legitimately come up empty on a locked-down or unusual shell.
                // Falling back to the 32px path is better than a blank tile.
                if (loaded == null && shil != SHIL_LARGE) loaded = LoadSmallPath(target, real);
                return loaded;
            }

            // Several workers asking for the same type icon at once (a folder of timed-out
            // thumbnails all falling back together) made the shell hand some of them nothing.
            // Type icons are quick, so they load one at a time, and a failed load is not cached.
            // A per-file icon reads the real file, which can be slow, so it keeps its own pace.
            ImageSource? img;
            if (perFile) img = Load();
            else
            {
                lock (ShellGate)
                {
                    lock (Cache)
                        if (Cache.TryGetValue(key, out var raced) && raced != null) return raced;
                    img = Load();
                }
            }

            if (perFile)
            {
                lock (PerFile)
                {
                    if (PerFile.TryGetValue(key, out var raced)) PerFileLru.Remove(raced);
                    PerFile[key] = PerFileLru.AddLast((key, img));
                    while (PerFile.Count > PerFileLimit && PerFileLru.First is { } oldest)
                    {
                        PerFile.Remove(oldest.Value.Key);
                        PerFileLru.RemoveFirst();
                    }
                }
            }
            else if (img != null) lock (Cache) Cache[key] = img;
            return img;
#endif
        }

        private static readonly object ShellGate = new();

        private static ImageSource? ImageThumbnail(string filePath, int px, int shil)
        {
            long generation = Interlocked.Increment(ref ThumbnailGeneration);
            string key;
            string prefix;
            long timestamp;
            try
            {
                filePath = Path.GetFullPath(filePath);
                if (!File.Exists(filePath)) return null;
                timestamp = File.GetLastWriteTimeUtc(filePath).Ticks;
                prefix = filePath + "|" + shil + "|" + px + "|thumb|";
                key = prefix + timestamp;
            }
            catch { return null; }

            lock (Thumbnails)
            {
                if (Thumbnails.TryGetValue(key, out var hit))
                {
                    ThumbnailLru.Remove(hit);
                    ThumbnailLru.AddLast(hit);
                    return hit.Value.Image;
                }
            }
            ImageSource? image = VideoExtensions.Contains(Path.GetExtension(filePath))
                ? Services.VideoCaptures.Poster(filePath, Math.Max(px, 32))
                : ImageOrientation.Load(filePath, px, ignoreColorProfile: true);
            long currentTimestamp;
            try { currentTimestamp = File.GetLastWriteTimeUtc(filePath).Ticks; }
            catch { return null; }
            lock (Thumbnails)
            {
                if (Thumbnails.TryGetValue(prefix + currentTimestamp, out var published))
                {
                    ThumbnailLru.Remove(published);
                    ThumbnailLru.AddLast(published);
                    return published.Value.Image;
                }
                if (currentTimestamp != timestamp) return null;
                for (var node = ThumbnailLru.Last; node != null; node = node.Previous)
                {
                    if (node.Value.Timestamp != timestamp && node.Value.Generation > generation
                        && string.Equals(node.Value.Path, filePath, StringComparison.OrdinalIgnoreCase))
                        return node.Value.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? node.Value.Image : null;
                }
                for (var node = ThumbnailLru.First; node != null;)
                {
                    var next = node.Next;
                    if (node.Value.Timestamp != timestamp && string.Equals(node.Value.Path, filePath, StringComparison.OrdinalIgnoreCase))
                    {
                        Thumbnails.Remove(node.Value.Key);
                        ThumbnailLru.Remove(node);
                    }
                    node = next;
                }
                Thumbnails[key] = ThumbnailLru.AddLast(new Thumbnail(key, filePath, timestamp, generation, image));
                while (Thumbnails.Count > ThumbnailLimit && ThumbnailLru.First is { } oldest)
                {
                    Thumbnails.Remove(oldest.Value.Key);
                    ThumbnailLru.RemoveFirst();
                }
                return image;
            }
        }

        private static int ShilFor(int px)
            => px <= 32 ? SHIL_LARGE
             : px <= 48 ? SHIL_EXTRALARGE
                        : SHIL_JUMBO;

        // ── 32px path (SHGetFileInfo) ────────────────────────────
        /// <summary>
        /// The "This PC" icon: the brand pack's my_pc art, falling back to imageres.dll (where
        /// Explorer's own copy lives, index 104) only if that resource failed to load. This PC
        /// has no path for the shell to resolve, which is why it needs its own entry point at
        /// all - Bookmarks.cs calls straight into here rather than through For().
        /// </summary>
        public static ImageSource? ForComputer(int px)
        {
            if (ThisPcArt != null) return ThisPcArt;

            string key = ":computer:|" + px;
            lock (Cache)
                if (Cache.TryGetValue(key, out var hit)) return hit;

            ImageSource? img = null;
            IntPtr large = IntPtr.Zero, small = IntPtr.Zero;
            try
            {
                string res = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.System), "imageres.dll");

                if (ExtractIconEx(res, 104, out large, out small, 1) > 0)
                {
                    IntPtr use = px <= 16 && small != IntPtr.Zero ? small : large;
                    if (use != IntPtr.Zero) img = FromHIcon(use, crop: false);
                }
            }
            catch { /* an unusual or locked-down shell: no icon rather than a wrong one */ }
            finally
            {
                if (large != IntPtr.Zero) DestroyIcon(large);
                if (small != IntPtr.Zero) DestroyIcon(small);
            }

            lock (Cache) Cache[key] = img;
            return img;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int ExtractIconEx(string file, int index,
                                                out IntPtr large, out IntPtr small, int count);

        /// <summary>The Recycle Bin's themed art, with the Windows icon as a missing-resource fallback.</summary>
        public static ImageSource? ForRecycleBin(int px)
        {
            var art = Art("dead_shell_icon", px);
            if (art != null) return art;

            string key = ":recyclebin:|" + px;
            lock (Cache)
                if (Cache.TryGetValue(key, out var hit)) return hit;

            ImageSource? img = null;
            var info = new SHSTOCKICONINFO { cbSize = (uint)Marshal.SizeOf(typeof(SHSTOCKICONINFO)) };
            try
            {
                uint size = px <= 16 ? SHGSI_SMALLICON : SHGSI_LARGEICON;
                if (SHGetStockIconInfo(SIID_RECYCLER, SHGSI_ICON | size, ref info) == 0 && info.hIcon != IntPtr.Zero)
                    img = FromHIcon(info.hIcon, crop: false);
            }
            catch { /* an unusual or locked-down shell: no icon rather than a wrong one */ }
            finally
            {
                if (info.hIcon != IntPtr.Zero) DestroyIcon(info.hIcon);
            }

            lock (Cache) Cache[key] = img;
            return img;
        }

        private const uint SIID_RECYCLER   = 31;
        private const uint SHGSI_ICON      = 0x000000100;
        private const uint SHGSI_LARGEICON = 0x000000000;
        private const uint SHGSI_SMALLICON = 0x000000001;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHSTOCKICONINFO
        {
            public uint   cbSize;
            public IntPtr hIcon;
            public int    iSysImageIndex;
            public int    iIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szPath;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHGetStockIconInfo(uint siid, uint uFlags, ref SHSTOCKICONINFO psii);

        // ── "does this app handle that type?" ────────────────────
        //
        // One shell query per extension, cached, so a folder of ten thousand .ps1 files costs one.
        // The answer only changes when the user changes a default, which cannot happen while a
        // listing is being drawn.

        private static readonly Dictionary<string, bool> HandledCache =
            new(StringComparer.OrdinalIgnoreCase);

        // This exe's own path, read once. Process.GetCurrentProcess() made a Process (and a handle)
        // per uncached extension and never disposed it.
        private static readonly string SelfPath = Environment.ProcessPath ?? "";

        private const int ASSOCF_NONE       = 0x0000;
        private const int ASSOCSTR_EXECUTABLE = 2;

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, SetLastError = false)]
        private static extern int AssocQueryString(int flags, int str, string pszAssoc,
                                                   string? pszExtra, System.Text.StringBuilder? pszOut,
                                                   ref uint pcchOut);

        /// <summary>
        /// True when the executable Windows would launch for <paramref name="ext"/> is this one.
        /// False for everything else, including on any failure: a wrong answer here would replace
        /// a perfectly good shell icon with the generic document, so the safe direction is to
        /// leave the shell's answer alone.
        /// </summary>
        private static bool HandledByThisApp(string ext)
        {
            if (ext.Length < 2 || ext[0] != '.') return false;

            lock (HandledCache)
                if (HandledCache.TryGetValue(ext, out var hit)) return hit;

            bool mine = false;
            try
            {
                uint len = 1024;
                var sb = new System.Text.StringBuilder((int)len);
                if (AssocQueryString(ASSOCF_NONE, ASSOCSTR_EXECUTABLE, ext, null, sb, ref len) == 0)
                {
                    string handler = sb.ToString();
                    string self = SelfPath;
                    mine = handler.Length > 0 && self.Length > 0
                        && string.Equals(handler, self, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { /* unusual shell, or no association at all - leave it to the shell */ }

            lock (HandledCache) HandledCache[ext] = mine;
            return mine;
        }

        private static BitmapSource? LoadSmallPath(string pathOrName, bool real)
        {
            var info = new SHFILEINFO();
            uint flags = SHGFI_ICON | SHGFI_LARGEICON;
            if (!real) flags |= SHGFI_USEFILEATTRIBUTES;

            IntPtr r = SHGetFileInfo(pathOrName, FILE_ATTRIBUTE_NORMAL, ref info,
                                     (uint)Marshal.SizeOf<SHFILEINFO>(), flags);
            if (r == IntPtr.Zero || info.hIcon == IntPtr.Zero) return null;

            try { return FromHIcon(info.hIcon, crop: false); }
            finally { DestroyIcon(info.hIcon); }
        }

        // ── 48px / 256px path (system image list) ────────────────
        // SHGFI_SYSICONINDEX gives the file type's index into the system image list; the image
        // list for the requested size then hands back that entry as an icon we own.
        private static BitmapSource? LoadFromImageList(string pathOrName, bool real, int shil)
        {
            var info = new SHFILEINFO();
            uint flags = SHGFI_SYSICONINDEX;
            if (!real) flags |= SHGFI_USEFILEATTRIBUTES;

            IntPtr r = SHGetFileInfo(pathOrName, FILE_ATTRIBUTE_NORMAL, ref info,
                                     (uint)Marshal.SizeOf<SHFILEINFO>(), flags);
            if (r == IntPtr.Zero) return null;

            IImageList? list = null;
            IntPtr hIcon = IntPtr.Zero;
            try
            {
                var iid = IID_IImageList;
                if (SHGetImageList(shil, ref iid, out list) != 0 || list == null) return null;
                if (list.GetIcon(info.iIcon, ILD_TRANSPARENT, ref hIcon) != 0 || hIcon == IntPtr.Zero)
                    return null;

                // Jumbo only: see TrimCanvas for why.
                return FromHIcon(hIcon, crop: shil == SHIL_JUMBO);
            }
            catch { return null; }
            finally
            {
                if (hIcon != IntPtr.Zero) DestroyIcon(hIcon);
                if (list != null) Marshal.ReleaseComObject(list);
            }
        }

        private static BitmapSource? FromHIcon(IntPtr hIcon, bool crop)
        {
#if NET48 || WINDOWS
            try
            {
                var src = Imaging.CreateBitmapSourceFromHIcon(hIcon, Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                if (crop) src = TrimCanvas(src);
                src.Freeze();
                return src;
            }
            catch { return null; }
#else
            return null;   // only the Windows shell hands out icon handles
#endif
        }

        // Windows does not have a 256px icon for most file types. Ask the jumbo list for one and
        // it hands back the 32px or 48px image sitting in the middle of a 256px transparent
        // canvas, which drawn into a tile becomes a postage stamp floating in space. So measure
        // the opaque bounds and crop to them.
        //
        // Only when the content is genuinely small: an icon that fills most of the canvas is a
        // real 256px asset, and its transparent margin is deliberate design that should be kept.
        // Below 60% is well clear of that and unambiguously the centered-small-icon case.
        private static BitmapSource TrimCanvas(BitmapSource src)
        {
            int w = src.PixelWidth, h = src.PixelHeight;
            if (w <= 64 || h <= 64) return src;

            // CopyPixels below reads 4 bytes per pixel with alpha last, so make sure that is what
            // the bitmap actually is before trusting the arithmetic.
            var bgra = src;
            if (bgra.Format != PixelFormats.Bgra32)
            {
                try { bgra = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0); }
                catch { return src; }
            }

            int stride = w * 4;
            var px = new byte[stride * h];
            try { bgra.CopyPixels(px, stride, 0); }
            catch { return src; }

            int minX = w, minY = h, maxX = -1, maxY = -1;
            for (int y = 0; y < h; y++)
            {
                int row = y * stride;
                for (int x = 0; x < w; x++)
                {
                    if (px[row + (x * 4) + 3] <= 8) continue;   // effectively transparent
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }

            if (maxX < 0 || maxY < 0) return src;   // fully transparent, nothing to trim

            int cw = maxX - minX + 1, ch = maxY - minY + 1;
            if (cw > w * 0.6 || ch > h * 0.6) return src;   // a real large icon; leave it alone

            try { return new CroppedBitmap(src, new Int32Rect(minX, minY, cw, ch)); }
            catch { return src; }
        }

        // ── Interop ──────────────────────────────────────────────
        private const uint SHGFI_ICON              = 0x100;
        private const uint SHGFI_LARGEICON         = 0x0;    // the default; see the class note
        private const uint SHGFI_USEFILEATTRIBUTES = 0x10;
        private const uint SHGFI_SYSICONINDEX      = 0x4000;
        private const uint FILE_ATTRIBUTE_NORMAL   = 0x80;

        private const int SHIL_LARGE      = 0;   // 32px
        private const int SHIL_EXTRALARGE = 2;   // 48px
        private const int SHIL_JUMBO      = 4;   // 256px

        private const int ILD_TRANSPARENT = 1;

        // readonly is safe here: the one caller copies it into a local before passing it by ref
        // (a readonly static cannot itself be a ref argument).
        private static readonly Guid IID_IImageList = new("46EB5926-582E-4017-9FDF-E8998DAA0950");

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int    iIcon;
            public uint   dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]  public string szTypeName;
        }

        // Only GetIcon is ever called, but every method above it in the vtable has to be declared
        // for the slots to line up. Draw's parameter is a struct we never build, so it is left as
        // an IntPtr rather than dragging IMAGELISTDRAWPARAMS in.
        [ComImport, Guid("46EB5926-582E-4017-9FDF-E8998DAA0950"),
         InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IImageList
        {
            [PreserveSig] int Add(IntPtr hbmImage, IntPtr hbmMask, ref int pi);
            [PreserveSig] int ReplaceIcon(int i, IntPtr hicon, ref int pi);
            [PreserveSig] int SetOverlayImage(int iImage, int iOverlay);
            [PreserveSig] int Replace(int i, IntPtr hbmImage, IntPtr hbmMask);
            [PreserveSig] int AddMasked(IntPtr hbmImage, int crMask, ref int pi);
            [PreserveSig] int Draw(IntPtr pimldp);
            [PreserveSig] int Remove(int i);
            [PreserveSig] int GetIcon(int i, int flags, ref IntPtr picon);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes,
            ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

        [DllImport("shell32.dll")]
        private static extern int SHGetImageList(int iImageList, ref Guid riid, out IImageList? ppv);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr hIcon);
    }
}
