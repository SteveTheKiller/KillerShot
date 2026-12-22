using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace KillerShot.Services;

/// <summary>The Windows side: programs are .exe files, and mail starts through Simple MAPI.</summary>
internal static partial class Handoff
{
    /// <summary>Where the program picker starts.</summary>
    public static string ProgramsFolder => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

    /// <summary>A program KillerShot may start: an existing .exe file given by full path.</summary>
    public static bool IsProgram(string path) =>
        Path.IsPathFullyQualified(path) && Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path);

    public static string AppName(string path)
    {
        try { return FileVersionInfo.GetVersionInfo(path).FileDescription is { Length: > 0 } d ? d : Path.GetFileNameWithoutExtension(path); }
        catch (Exception error) when (error is IOException or FileNotFoundException) { return Path.GetFileNameWithoutExtension(path); }
    }

    private static ProcessStartInfo StartFor(string app) => new(app);

    /// <summary>Opens the default email program's new-message window with the file attached, using
    /// Windows' Simple MAPI. Runs off the interface thread, since the window can stay open a while.</summary>
    public static Task<string?> EmailAsync(string file)
    {
        var done = new TaskCompletionSource<string?>();
        var thread = new Thread(() =>
        {
            try { done.SetResult(SendMail(file)); }
            catch (Exception error) { done.SetResult(error.Message); }
        }) { IsBackground = true, Name = "KillerShot email" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    private static string? SendMail(string file)
    {
        try
        {
            // The Unicode entry point keeps paths outside the system code page intact, such as a
            // Polish, Russian or Chinese user name in the temporary folder. Mail programs that only
            // offer the older one get the ANSI call.
            int result;
            try { result = Send<MapiFileDescW, MapiMessageW>(file, MAPISendMailW); }
            catch (EntryPointNotFoundException) { result = Send<MapiFileDesc, MapiMessage>(file, MAPISendMail); }
            return result switch
            {
                0 or MapiUserAbort => null,
                _ => LocaleManager.Loc("Str_Handoff_NoMail"),
            };
        }
        catch (DllNotFoundException) { return LocaleManager.Loc("Str_Handoff_NoMail"); }
        catch (EntryPointNotFoundException) { return LocaleManager.Loc("Str_Handoff_NoMail"); }
    }

    private interface IMapiFile { string? PathName { set; } string? FileName { set; } int Position { set; } }
    private interface IMapiMessage { string? Subject { set; } int FileCount { set; } IntPtr Files { set; } }

    private static int Send<TFile, TMessage>(string file, Func<IntPtr, IntPtr, TMessage, int, int, int> send)
        where TFile : struct, IMapiFile where TMessage : class, IMapiMessage, new()
    {
        TFile attachment = default;
        attachment.Position = -1;
        attachment.PathName = file;
        attachment.FileName = Path.GetFileName(file);
        IntPtr files = Marshal.AllocHGlobal(Marshal.SizeOf<TFile>());
        try
        {
            Marshal.StructureToPtr(attachment, files, false);
            var message = new TMessage { Subject = Path.GetFileNameWithoutExtension(file), FileCount = 1, Files = files };
            return send(IntPtr.Zero, IntPtr.Zero, message, MapiLogonUi | MapiDialog, 0);
        }
        finally
        {
            Marshal.DestroyStructure<TFile>(files);
            Marshal.FreeHGlobal(files);
        }
    }

    private const int MapiLogonUi = 0x1, MapiDialog = 0x8, MapiUserAbort = 1;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    private sealed class MapiMessage : IMapiMessage
    {
        public int Reserved;
        public string? subject;
        public string? NoteText;
        public string? MessageType;
        public string? DateReceived;
        public string? ConversationId;
        public int Flags;
        public IntPtr Originator;
        public int RecipientCount;
        public IntPtr Recipients;
        public int fileCount;
        public IntPtr files;
        public string? Subject { set => subject = value; }
        public int FileCount { set => fileCount = value; }
        public IntPtr Files { set => files = value; }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    private struct MapiFileDesc : IMapiFile
    {
        public int Reserved;
        public int Flags;
        public int position;
        public string? pathName;
        public string? fileName;
        public IntPtr FileType;
        public string? PathName { set => pathName = value; }
        public string? FileName { set => fileName = value; }
        public int Position { set => position = value; }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private sealed class MapiMessageW : IMapiMessage
    {
        public int Reserved;
        public string? subject;
        public string? NoteText;
        public string? MessageType;
        public string? DateReceived;
        public string? ConversationId;
        public int Flags;
        public IntPtr Originator;
        public int RecipientCount;
        public IntPtr Recipients;
        public int fileCount;
        public IntPtr files;
        public string? Subject { set => subject = value; }
        public int FileCount { set => fileCount = value; }
        public IntPtr Files { set => files = value; }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MapiFileDescW : IMapiFile
    {
        public int Reserved;
        public int Flags;
        public int position;
        public string? pathName;
        public string? fileName;
        public IntPtr FileType;
        public string? PathName { set => pathName = value; }
        public string? FileName { set => fileName = value; }
        public int Position { set => position = value; }
    }

    [DllImport("mapi32.dll", CharSet = CharSet.Ansi)]
    private static extern int MAPISendMail(IntPtr session, IntPtr uiParam, MapiMessage message, int flags, int reserved);

    [DllImport("mapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MAPISendMailW(IntPtr session, IntPtr uiParam, MapiMessageW message, int flags, int reserved);
}
