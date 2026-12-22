using System.Diagnostics;
using KillerShot.Capture;
using Microsoft.Win32.SafeHandles;
using Tmds.DBus.Protocol;

namespace KillerShot.Services;

/// <summary>The Linux side: a program is a file that may run or a desktop entry, which is how the
/// desktop lists its programs, and mail starts through the desktop portal.</summary>
internal static partial class Handoff
{
    /// <summary>Where the program picker starts.</summary>
    public static string ProgramsFolder => "/usr/share/applications";

    /// <summary>A program KillerShot may start: a desktop entry or an executable file given by full path.</summary>
    public static bool IsProgram(string path)
    {
        if (!Path.IsPathFullyQualified(path) || !File.Exists(path)) return false;
        if (IsEntry(path)) return true;
        const UnixFileMode run = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
        try { return (File.GetUnixFileMode(path) & run) != 0; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>A desktop entry's own name, in KillerShot's language when it has one.</summary>
    public static string AppName(string path)
    {
        if (!IsEntry(path)) return Path.GetFileName(path);
        try
        {
            var names = File.ReadLines(path).SkipWhile(l => l.Trim() != "[Desktop Entry]").Skip(1).TakeWhile(l => !l.StartsWith('['))
                .Where(l => l.StartsWith("Name", StringComparison.Ordinal) && l.Contains('=')).Select(l => l.Split('=', 2))
                .GroupBy(p => p[0].Trim()).ToDictionary(g => g.Key, g => g.First()[1].Trim());
            string tag = LocaleManager.LanguageTag;
            foreach (var key in new[] { $"Name[{tag.Replace('-', '_')}]", $"Name[{tag.Split('-')[0]}]", "Name" })
                if (names.TryGetValue(key, out var name) && name.Length > 0) return name;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return Path.GetFileNameWithoutExtension(path);
    }

    private static bool IsEntry(string path) => path.EndsWith(".desktop", StringComparison.Ordinal);

    // gio reads the entry the way the desktop does: its arguments, terminal and D-Bus start.
    private static ProcessStartInfo StartFor(string app) => IsEntry(app) ? new("gio") { ArgumentList = { "launch", app } } : new(app);

    /// <summary>Opens the default email program's new-message window with the file attached.</summary>
    public static async Task<string?> EmailAsync(string file)
    {
        try
        {
            using var bus = await Portal.ConnectAsync().ConfigureAwait(false);
            string token = Portal.Token();
            using var picture = File.OpenHandle(file);
            await Portal.RequestAsync(bus, token, Compose(bus, token, file, picture), TimeSpan.FromMinutes(2)).ConfigureAwait(false);
            return await HasMailProgramAsync().ConfigureAwait(false) ? null : LocaleManager.Loc("Str_Handoff_NoMail");
        }
        catch (PortalCancelledException) { return null; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return error.Message; }
        catch (Exception error) when (error is InvalidOperationException or DBusExceptionBase) { return LocaleManager.Loc("Str_Handoff_NoMail"); }
    }

    // The portal answers yes even when no program takes mail. Without xdg-mime its word stands.
    private static async Task<bool> HasMailProgramAsync()
    {
        try
        {
            using var ask = Process.Start(new ProcessStartInfo("xdg-mime") { ArgumentList = { "query", "default", "x-scheme-handler/mailto" }, RedirectStandardOutput = true })!;
            string answer = await ask.StandardOutput.ReadToEndAsync().ConfigureAwait(false);
            await ask.WaitForExitAsync().ConfigureAwait(false);
            return ask.ExitCode != 0 || answer.Trim().Length > 0;
        }
        catch (System.ComponentModel.Win32Exception) { return true; }
    }

    private static MessageBuffer Compose(DBusConnection bus, string token, string file, SafeFileHandle picture)
    {
        var w = bus.GetMessageWriter();
        try
        {
            w.WriteMethodCallHeader(Portal.Bus, Portal.Path, "org.freedesktop.portal.Email", "ComposeEmail", "sa{sv}", MessageFlags.None);
            w.WriteString("");   // no parent window
            var options = w.WriteDictionaryStart();
            w.WriteDictionaryEntryStart(); w.WriteString("handle_token"); w.WriteVariantString(token);
            w.WriteDictionaryEntryStart(); w.WriteString("subject"); w.WriteVariantString(Path.GetFileNameWithoutExtension(file));
            w.WriteDictionaryEntryStart(); w.WriteString("attachment_fds"); w.WriteSignature("ah");
            var files = w.WriteArrayStart(DBusType.UnixFd);
            w.WriteHandle(picture);
            w.WriteArrayEnd(files);
            w.WriteDictionaryEnd(options);
            return w.CreateMessage();
        }
        finally { w.Dispose(); }
    }
}
