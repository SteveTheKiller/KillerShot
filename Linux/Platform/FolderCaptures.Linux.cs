using System.Runtime.InteropServices;
using System.Text;

namespace KillerShot.Services;

/// <summary>
/// Linux's Recycle Bin is the desktop's trash, in the freedesktop.org Trash layout every file
/// manager reads: the home trash for files on the home filesystem, and a .Trash-uid folder at the
/// top of any other local mount. A network mount gets no trash, as a share gets no Recycle Bin on
/// Windows, so the library asks before deleting there for good.
/// </summary>
internal static partial class FolderCaptures
{
    private static readonly HashSet<string> NetworkFileSystems = new(StringComparer.Ordinal)
    {
        "nfs", "nfs4", "cifs", "smb3", "smbfs", "sshfs", "fuse.sshfs", "9p", "afs", "ceph", "glusterfs", "davfs", "fuse.rclone",
        "fuse.glusterfs", "fuse.ceph-fuse", "fuse.s3fs", "fuse.curlftpfs", "fuse.smbnetfs",
        // The places GNOME and Plasma put the shares opened in their file managers.
        "fuse.gvfsd-fuse", "fuse.kio-fuse",
    };

    /// <summary>Whether a folder is on a network mount, or on a mount the automounter hasn't made yet, which could be
    /// one. It reads only the list of mounts and the links on local disks, since even asking whether a folder is there
    /// waits for a share that is slow or gone. The drive types are Windows'.</summary>
    internal static bool IsNetworkPath(string path, Func<string, DriveType>? _ = null)
    {
        try
        {
            var mounts = Mounts();
            bool Remote(string at) => MountOf(at, mounts) is { } mount && (mount.Type == "autofs" || NetworkFileSystems.Contains(mount.Type));
            string at = "/";
            var parts = new Stack<string>(Path.GetFullPath(path).Split('/').Reverse());
            for (int links = 0; parts.TryPop(out string? part);)
            {
                if (part is "" or ".") continue;
                if (part == "..") { at = Path.GetDirectoryName(at) ?? "/"; continue; }
                string next = Path.Combine(at, part);
                if (Remote(next)) return true;
                if (new FileInfo(next).LinkTarget is not { } target) { at = next; continue; }
                if (++links > 40) return false;   // as the system gives up on links that go round
                if (target.StartsWith('/')) at = "/";
                foreach (string step in target.Split('/').Reverse()) parts.Push(step);
            }
            return Remote(at);
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException) { return false; }
    }

    /// <summary>Whether a local folder has a file with a wanted name, without touching a network mount a link in it leads
    /// to. Such a link counts as a file, since only the share knows. The folder's own entries say what each one is.</summary>
    internal static bool HasFile(string folder, Func<string, bool> wanted)
    {
        IntPtr open = OpenDir(folder);
        if (open == IntPtr.Zero) return false;
        try
        {
            // struct dirent on 64-bit Linux: the type is the byte at 18, and the name follows it.
            for (IntPtr entry; (entry = ReadDir(open)) != IntPtr.Zero;)
            {
                const byte Unknown = 0, Regular = 8, Link = 10;
                byte type = Marshal.ReadByte(entry, 18);
                if (type is not (Unknown or Regular or Link) || Marshal.PtrToStringUTF8(entry + 19) is not { } name || !wanted(name)) continue;
                string path = Path.Combine(folder, name);
                if (type == Regular || IsNetworkPath(path) || File.Exists(path)) return true;
            }
            return false;
        }
        finally { CloseDir(open); }
    }

    private sealed record Trash(string Root, string? TopDir)
    {
        public string Files => Path.Combine(Root, "files");
        public string Info => Path.Combine(Root, "info");
    }

    private sealed record Mount(string Point, string Type);

    /// <summary>Whether a delete in this folder can go to the trash.</summary>
    public static bool CanRecycle(string path)
    {
        try { return TrashFor(path, create: false) is not null; }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException) { return false; }
    }

    /// <summary>Moves a folder picture to the trash, so a mistaken delete can be undone from the
    /// file manager, and rescans the collections that showed it. The owner window has no use here.</summary>
    public static void Recycle(long id, IntPtr owner = default)
    {
        string path = Path.GetFullPath(PathOf(id) ?? throw new InvalidOperationException(LocaleManager.Loc("Str_Lib_Missing")));
        MoveToTrash(path);
        Forget(path);
    }

    /// <summary>Whether two paths are on one mount, so a rename can carry a file between them.</summary>
    internal static bool SameMount(string a, string b) => SameMount([a], b);

    /// <summary>The same for many paths, reading the list of mounts once: a drag asks on every move.</summary>
    internal static bool SameMount(IEnumerable<string> paths, string target)
    {
        try
        {
            var mounts = Mounts();
            // Files dragged together mostly share a folder, and its links are followed once.
            var folders = new Dictionary<string, string>(StringComparer.Ordinal);
            return MountOf(Followed(target), mounts) is { } mount && paths.All(path => MountOf(InFollowedFolder(path, folders), mounts)?.Point == mount.Point);
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException) { return false; }
    }

    /// <summary>The path with every link in it followed, so a folder linked from another disk counts as being
    /// there. Parts that don't exist yet stay as written.</summary>
    private static string Followed(string path)
    {
        path = Path.GetFullPath(path);
        for (string? known = path; known != null; known = Path.GetDirectoryName(known))
        {
            IntPtr real = RealPath(known, IntPtr.Zero);
            if (real == IntPtr.Zero) continue;
            try { return Path.Combine(Marshal.PtrToStringUTF8(real)!, Path.GetRelativePath(known, path) is var rest && rest != "." ? rest : ""); }
            finally { Free(real); }
        }
        return path;
    }

    /// <summary>The path with the links in its folder followed. A link that is itself moved or deleted is not.</summary>
    private static string InFollowedFolder(string path, Dictionary<string, string>? known = null)
    {
        path = Path.GetFullPath(path).TrimEnd('/');
        if (Path.GetDirectoryName(path) is not { } folder) return "/";
        // Asking for something inside the folder is what makes the automounter mount it; following its links doesn't.
        Access(folder + "/.", 0);
        if (known == null) return Path.Combine(Followed(folder), Path.GetFileName(path));
        if (!known.TryGetValue(folder, out string? followed)) known[folder] = followed = Followed(folder);
        return Path.Combine(followed, Path.GetFileName(path));
    }

    /// <summary>Moves a file or folder to the trash of the disk it is on.</summary>
    internal static void MoveToTrash(string path)
    {
        path = InFollowedFolder(path);
        var trash = TrashFor(path, create: true) ?? throw new IOException(new UnauthorizedAccessException().Message);
        const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        Directory.CreateDirectory(trash.Files, Private);
        Directory.CreateDirectory(trash.Info, Private);

        string name = Path.GetFileName(path), stem = Path.GetFileNameWithoutExtension(name), extension = Path.GetExtension(name);
        string recorded = trash.TopDir is { } top ? Path.GetRelativePath(top, path) : path;
        for (int n = 1; ; n++)
        {
            // The info file is made first and only if it is new, which claims the name; the picture
            // follows it, and a failed move takes the claim back.
            string candidate = n == 1 ? name : $"{stem}.{n}{extension}";
            string info = Path.Combine(trash.Info, candidate + ".trashinfo"), target = Path.Combine(trash.Files, candidate);
            FileStream stream;
            try { stream = new FileStream(info, FileMode.CreateNew, FileAccess.Write); }
            catch (IOException) when (File.Exists(info)) { continue; }
            // From here the name is ours, so an error, such as a full disk, is an error and not a taken name.
            try
            {
                using (stream) stream.Write(Encoding.UTF8.GetBytes($"[Trash Info]\nPath={Escape(recorded)}\nDeletionDate={DateTime.Now:yyyy-MM-ddTHH:mm:ss}\n"));
            }
            catch { File.Delete(info); throw; }
            if (File.Exists(target) || Directory.Exists(target)) { File.Delete(info); continue; }
            try { if (Directory.Exists(path)) Directory.Move(path, target); else File.Move(path, target); }
            catch { File.Delete(info); throw; }
            break;
        }
    }

    /// <summary>The trash a file on this path goes to, or null when it has none.</summary>
    private static Trash? TrashFor(string path, bool create)
    {
        // Followed first, as that also has the automounter mount the folder.
        path = InFollowedFolder(path);
        var mounts = Mounts();
        if (MountOf(path, mounts) is not { } mount ||NetworkFileSystems.Contains(mount.Type)) return null;

        string? data = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if (string.IsNullOrEmpty(data) || !Path.IsPathRooted(data))
            data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        if (MountOf(Followed(data), mounts)?.Point == mount.Point) return new Trash(Path.Combine(data, "Trash"), null);

        // Another local mount. An administrator's shared .Trash comes first, but only as the spec
        // trusts it: a real folder, not a link, with the sticky bit set. Then its own .Trash-uid at
        // the top, made on first use.
        uint uid = GetUid();
        string shared = Path.Combine(mount.Point, ".Trash");
        var sharedInfo = new DirectoryInfo(shared);
        if (sharedInfo.Exists && sharedInfo.LinkTarget == null && (sharedInfo.UnixFileMode & UnixFileMode.StickyBit) != 0)
        {
            string own = Path.Combine(shared, uid.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (Directory.Exists(own) ? Access(own, WriteOk | ExecuteOk) == 0 : Access(shared, WriteOk | ExecuteOk) == 0)
            {
                if (create) Directory.CreateDirectory(own, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                return new Trash(own, mount.Point);
            }
        }
        string root = Path.Combine(mount.Point, $".Trash-{uid}");
        if (Directory.Exists(root)) return Access(root, WriteOk | ExecuteOk) == 0 ? new Trash(root, mount.Point) : null;
        if (Access(mount.Point, WriteOk | ExecuteOk) != 0) return null;
        if (create) Directory.CreateDirectory(root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return new Trash(root, mount.Point);
    }

    /// <summary>The deepest mount holding the path. Of two at one place the last is on top, such as a
    /// share over the automounter's own entry.</summary>
    private static Mount? MountOf(string path, List<Mount> mounts) =>
        mounts.Where(m => m.Point == "/" || path == m.Point || path.StartsWith(m.Point + "/", StringComparison.Ordinal))
            .OrderBy(m => m.Point.Length).LastOrDefault();

    /// <summary>The mounts this process sees, from /proc/self/mountinfo: the fifth field is the
    /// mount point, with spaces and the like written in octal, and the type follows the lone dash.</summary>
    private static List<Mount> Mounts()
    {
        var mounts = new List<Mount>();
        foreach (string line in File.ReadLines("/proc/self/mountinfo"))
        {
            string[] fields = line.Split(' ');
            int dash = Array.IndexOf(fields, "-");
            if (fields.Length < 5 || dash < 0 || dash + 1 >= fields.Length) continue;
            string type = fields[dash + 1];
            // davfs2 mounts a web address as plain "fuse", as a local disk's driver can.
            if (type == "fuse" && dash + 2 < fields.Length && fields[dash + 2].Contains("://", StringComparison.Ordinal)) type = "davfs";
            mounts.Add(new Mount(Unescape(fields[4]), type));
        }
        return mounts;
    }

    private static string Unescape(string field)
    {
        var text = new StringBuilder(field.Length);
        for (int i = 0; i < field.Length; i++)
        {
            if (field[i] == '\\' && i + 3 < field.Length
                && field.Substring(i + 1, 3) is var octal && octal.All(c => c is >= '0' and <= '7'))
            {
                text.Append((char)Convert.ToInt32(octal, 8));
                i += 3;
            }
            else text.Append(field[i]);
        }
        return text.ToString();
    }

    /// <summary>The Path key is a URL path: each part escaped, the slashes kept.</summary>
    private static string Escape(string path) => string.Join('/', path.Split('/').Select(Uri.EscapeDataString));

    private const int WriteOk = 2, ExecuteOk = 1;

    [LibraryImport("libc", EntryPoint = "opendir", StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr OpenDir(string path);

    [LibraryImport("libc", EntryPoint = "readdir")]
    private static partial IntPtr ReadDir(IntPtr folder);

    [LibraryImport("libc", EntryPoint = "closedir")]
    private static partial int CloseDir(IntPtr folder);

    [LibraryImport("libc", EntryPoint = "getuid")]
    private static partial uint GetUid();

    [LibraryImport("libc", EntryPoint = "access", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Access(string path, int mode);

    [LibraryImport("libc", EntryPoint = "realpath", StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr RealPath(string path, IntPtr resolved);

    [LibraryImport("libc", EntryPoint = "free")]
    private static partial void Free(IntPtr memory);
}
