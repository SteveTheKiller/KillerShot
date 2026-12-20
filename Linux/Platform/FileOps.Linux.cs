using System.Runtime.InteropServices;
using KillerShot.Services;

namespace KillerShot.Files;

/// <summary>
/// The handful of calls FileOps makes to Windows, done the Linux way: a rename that never replaces,
/// a copy that reports its progress, a folder that has to be new, and the desktop's trash. Errors the
/// shared code tells apart keep their Windows numbers.
/// </summary>
public static partial class FileOps
{
    private const int NotSameDevice = 17, AlreadyExists = 183;   // what the shared code looks for
    private const int EPERM = 1, EXDEV = 18, EEXIST = 17, EINVAL = 22, ENOSYS = 38, ENOTEMPTY = 39;
    private const int CurrentFolder = -100;   // AT_FDCWD
    private const uint NoReplace = 1;         // RENAME_NOREPLACE
    private const int CopyBuffer = 1 << 20;

    private static void RenameFile(string source, string destination, uint flags)
    {
        if (RenameAt(CurrentFolder, source, CurrentFolder, destination, NoReplace) == 0) return;
        int error = Marshal.GetLastPInvokeError();
        // Some filesystems (NFS, and FAT through older drivers) can't refuse a taken name in the
        // rename itself, so the name is looked at first there.
        if (error is EINVAL or ENOSYS)
        {
            if (Path.Exists(destination)) error = EEXIST;
            else if (RenamePlain(source, destination) == 0) return;
            else error = Marshal.GetLastPInvokeError();
        }
        string message = Marshal.GetPInvokeErrorMessage(error);
        int code = error switch { EXDEV => NotSameDevice, EEXIST or ENOTEMPTY => AlreadyExists, _ => 0 };
        throw code == 0 ? new IOException(message) : new IOException(message, unchecked((int)0x80070000) | code);
    }

    /// <summary>The same rename for a folder: Directory.Move reports another disk with a number the shared code doesn't know.</summary>
    private static void MoveFolder(string source, string destination) => RenameFile(source, destination, 0);

    /// <summary>
    /// CopyFileEx's part: copies to a new file, telling the callback how far it is, and returns false
    /// when the callback stops it. The copy keeps the permissions and the date.
    /// </summary>
    private static bool CopyFileEx(string source, string destination, CopyProgressRoutine progress,
        IntPtr data, IntPtr cancel, uint flags)
    {
        using (var from = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan))
        // Only this account can read the copy until it is complete and gets the original's permissions.
        using (var to = new FileStream(destination, new FileStreamOptions
        {
            Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, BufferSize = 1,
            UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
        }))
        {
            long total = from.Length, done = 0;
            byte[] buffer = new byte[CopyBuffer];
            while (true)
            {
                int read = from.Read(buffer, 0, buffer.Length);
                if (read == 0) break;
                to.Write(buffer, 0, read);
                done += read;
                if (progress(total, done, total, done, 1, 0, 0, 0, 0) != 0) return false;
            }
        }
        // FAT and some shares have no permissions to set; the copy itself is complete.
        try { File.SetUnixFileMode(destination, File.GetUnixFileMode(source)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        try { File.SetLastWriteTimeUtc(destination, File.GetLastWriteTimeUtc(source)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return true;
    }

    private static bool CreateDirectoryW(string path, IntPtr security)
    {
        if (MakeFolder(path, 0x1FF) == 0) return true;   // 0777, less the umask, as mkdir makes one
        if (Marshal.GetLastPInvokeError() == EEXIST) Marshal.SetLastPInvokeError(AlreadyExists);
        return false;
    }

    private static string Extended(string path) => Path.GetFullPath(path);

    /// <summary>Moves each path to the trash. One with no trash to go to, such as on a network share, is reported and left alone.</summary>
    public static FileOpResult Recycle(IEnumerable<string> paths, bool silent = false, IntPtr owner = default)
    {
        var result = new FileOpResult();
        foreach (string path in paths)
        {
            try { FolderCaptures.MoveToTrash(path); result.Succeeded++; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                if (error is UnauthorizedAccessException) result.AccessDenied = true;
                result.Failed.Add((path, error.Message));
            }
        }
        return result;
    }

    /// <summary>Whether a rename can carry a file from one to the other: they are on the same mount.</summary>
    private static bool SameVolume(string a, string b) => FolderCaptures.SameMount(a, b);

    /// <summary>Whether every path is on the target's disk, which makes a plain drag a move.</summary>
    internal static bool AllOnVolume(IEnumerable<string> paths, string target) => FolderCaptures.SameMount(paths, target);

    [LibraryImport("libc", EntryPoint = "renameat2", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int RenameAt(int fromFolder, string from, int toFolder, string to, uint flags);

    [LibraryImport("libc", EntryPoint = "rename", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int RenamePlain(string from, string to);

    [LibraryImport("libc", EntryPoint = "mkdir", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int MakeFolder(string path, uint mode);
}
