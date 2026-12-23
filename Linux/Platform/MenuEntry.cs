using System.Security.Cryptography;
using System.Text;

namespace KillerShot.Capture;

/// <summary>
/// The menu entry a copy run from a folder or an AppImage keeps in the person's applications folder. The desktop knows a program
/// by such an entry: its portals ask for one, and the right-click list on the dock or taskbar icon is in it. The entry is hidden
/// from the menu and points at this copy. The list is the one in the packages' own entry, Linux/Package/KillerShot.desktop.
/// </summary>
internal static class MenuEntry
{
    private const string Name = "net.thekiller.KillerShot.desktop", Packaged = "/opt/KillerShot/KillerShot", Check = "X-KillerShot-Check=", Icon = "X-KillerShot-Icon=";
    private static readonly Lock Writing = new();

    // 2.0.0 wrote this much, with no list and no check.
    private const string Start = "[Desktop Entry]\nType=Application\nName=KillerShot\nComment=Screenshots, screen recording and an image editor\n";
    private const string End = "Icon=killershot\nCategories=Graphics;Utility;\nStartupWMClass=KillerShot\nNoDisplay=true\n";

    /// <summary>This copy's entry.</summary>
    /// <param name="packaged">The packages' entry.</param>
    /// <param name="command">What starts this copy, as a shell reads it.</param>
    /// <param name="icon">The picture that goes with it. The entry says which one it was, so another version knows it from the person's own.</param>
    internal static string Text(string packaged, string command, byte[] icon)
    {
        // The file format reads each backslash twice, and % starts a field.
        string exec = command.Replace("\\", "\\\\").Replace("%", "%%");
        packaged = packaged.Replace("\r\n", "\n");
        string actions = packaged.Split('\n').First(line => line.StartsWith("Actions=", StringComparison.Ordinal));
        string list = packaged[packaged.IndexOf("\n[Desktop Action ", StringComparison.Ordinal)..].Replace("Exec=" + Packaged, "Exec=" + exec);
        // Plasma's starting icon beside the pointer would be in a capture made from the list.
        string text = $"{Start}Exec={exec} %F\n{End}StartupNotify=false\n{actions}\n{Icon}{Sum(icon)}\n";
        return $"{text}{Check}{Sum(text + list)}\n{list}";
    }

    /// <summary>Writes this copy's entry and its icon, or brings the entry up to date after the copy moved or its list changed. It goes once a package has
    /// its own, whose place in the menu it would take. An entry the person changed is left alone.</summary>
    /// <param name="home">The person's data folder.</param>
    /// <param name="shared">The system's data folders.</param>
    /// <param name="icon">The picture the entry names. Only a package puts it among the system's icons.</param>
    internal static void Keep(string home, IEnumerable<string> shared, string packaged, string command, byte[] icon)
    {
        string folder = Path.Combine(home, "applications"), own = Path.Combine(folder, Name);
        string pictures = Path.Combine(home, "icons", "hicolor", "256x256", "apps"), picture = Path.Combine(pictures, "killershot.png");
        lock (Writing)
            try
            {
                string? written = File.Exists(own) ? File.ReadAllText(own) : null;
                if (written != null && !Ours(written)) return;
                if (shared.Any(dir => File.Exists(Path.Combine(dir, "applications", Name))))
                {
                    if (written == null) return;
                    File.Delete(own);
                    if (Wrote(picture, written, icon)) File.Delete(picture);
                    return;
                }
                // The icon goes first, so it's there when the desktop reads the entry.
                byte[] there = icon;   // the entry names an older icon that can't be replaced, so a later start still knows it
                try
                {
                    if (!File.Exists(picture))
                    {
                        Directory.CreateDirectory(pictures);
                        Put(picture, icon);
                    }
                    else if (Wrote(picture, written, icon) && !(there = File.ReadAllBytes(picture)).AsSpan().SequenceEqual(icon))
                    {
                        Put(picture, icon);
                        there = icon;
                    }
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* The list and the portals work without it. */ }
                string entry = Text(packaged, command, there);
                if (written == entry) return;
                Directory.CreateDirectory(folder);
                Put(own, Encoding.UTF8.GetBytes(entry));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    // A disk that fills up leaves no half-written icon or entry, which a later start would take for the person's own.
    private static void Put(string file, byte[] bytes)
    {
        string part = file + ".part";
        try
        {
            File.WriteAllBytes(part, bytes);
            File.Move(part, file, overwrite: true);
        }
        catch { File.Delete(part); throw; }
    }

    // Whether the icon is one KillerShot put there: this version's, or the one the entry was written with.
    private static bool Wrote(string picture, string? written, byte[] icon) => File.Exists(picture) && Sum(File.ReadAllBytes(picture)) is var sum
        && (sum == Sum(icon) || written?.Contains($"\n{Icon}{sum}\n") == true);

    // An entry of any version carries the sum of its own text, so one the person changed no longer matches. 2.0.0's has none,
    // and its command names where that copy was, so only the rest can be compared.
    private static bool Ours(string written) =>
        written.Split('\n').FirstOrDefault(line => line.StartsWith(Check, StringComparison.Ordinal)) is { } check
            ? check == Check + Sum(written.Replace(check + "\n", ""))
            : string.Join('\n', written.Split('\n').Where(line => !line.StartsWith("Exec=", StringComparison.Ordinal))) == Start + End;

    private static string Sum(string text) => Sum(Encoding.UTF8.GetBytes(text));
    private static string Sum(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes))[..16];
}
