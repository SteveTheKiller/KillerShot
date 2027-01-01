using System.Xml.Linq;
using KillerShot.Capture;

// The right-click list on KillerShot's dock or taskbar icon on Linux: the packages' menu entry (Linux/Package/KillerShot.desktop)
// and the one a copy run from a folder or an AppImage writes for itself (Linux/Platform/MenuEntry.cs). It opens no window.
//   dotnet run --project tests/LinuxDockList/LinuxDockList.csproj --artifacts-path <scratch> -- <repository>
internal static class Program
{
    private static int _failed;

    // The entry a folder copy of 2.0.0 wrote.
    private const string Old = "[Desktop Entry]\nType=Application\nName=KillerShot\nComment=Screenshots, screen recording and an image editor\n" +
        "Exec=/home/me/old/KillerShot %F\nIcon=killershot\nCategories=Graphics;Utility;\nStartupWMClass=KillerShot\nNoDisplay=true\n";

    // Each action, the words the tray menu has for it, and what it runs. Window isn't one: Wayland shows no program's
    // windows to another, so there it would save the whole screen, and the file can't list it for X11 alone.
    private static readonly (string Id, string Text, string Arguments)[] Actions =
    [
        ("capture", "Str_Btn_Capture", "--from-menu --capture"),
        ("monitor", "Str_Mode_Monitor", "--from-menu --capture monitor"),
        ("all-monitors", "Str_Mode_AllMonitors", "--from-menu --capture all"),
        ("record", "Str_Tray_Record", "--from-menu --record"),
    ];

    private static int Main(string[] args)
    {
        string repository = args[0], packaged = File.ReadAllText(Path.Combine(repository, "Linux", "Package", "KillerShot.desktop")).Replace("\r\n", "\n");
        var groups = Groups(packaged);
        Say("the packages list every action, in order", groups["Desktop Entry"].GetValueOrDefault("Actions") == string.Concat(Actions.Select(a => a.Id + ";")));
        Say("and hold no other group", groups.Count == Actions.Length + 1);
        var files = Directory.GetFiles(Path.Combine(repository, "Strings"), "*.xaml");
        foreach (var (id, text, arguments) in Actions)
        {
            var group = groups.GetValueOrDefault("Desktop Action " + id) ?? [];
            Say($"{id} runs its command", group.GetValueOrDefault("Exec") == "/opt/KillerShot/KillerShot " + arguments);
            Say($"{id} has an icon", group.GetValueOrDefault("Icon") is { Length: > 0 });
            var wrong = files.Where(file => group.GetValueOrDefault(NameKey(file)) != Words(file, text)).Select(Path.GetFileNameWithoutExtension).ToList();
            Say($"{id} is named as in the tray menu in all {files.Length} languages {string.Join(", ", wrong)}", files.Length > 20 && wrong.Count == 0);
        }

        // What a folder copy writes: the same list, starting itself, and still hidden from the menu.
        byte[] icon = [1, 2, 3];
        string Text(string from, string command) => MenuEntry.Text(from, command, icon);
        string own = Text(packaged,"/home/me/KillerShot/KillerShot");
        var mine = Groups(own);
        Say("a folder copy's entry stays out of the menu", mine["Desktop Entry"]["NoDisplay"] == "true" && !own.Contains("MimeType"));
        Say("it opens this copy", mine["Desktop Entry"]["Exec"] == "/home/me/KillerShot/KillerShot %F");
        Say("its list is the packages'", mine["Desktop Entry"]["Actions"] == groups["Desktop Entry"].GetValueOrDefault("Actions") && Actions.All(a =>
            mine["Desktop Action " + a.Id]["Exec"] == "/home/me/KillerShot/KillerShot " + a.Arguments
            && mine["Desktop Action " + a.Id]["Name[de]"] == groups["Desktop Action " + a.Id]["Name[de]"]));
        // Plasma shows a bouncing icon beside the pointer while a program starts, and a capture from the list had it in the picture.
        Say("neither entry asks for the desktop's starting icon", groups["Desktop Entry"].GetValueOrDefault("StartupNotify") == "false"
            && mine["Desktop Entry"].GetValueOrDefault("StartupNotify") == "false");
        Say("and starts nothing in /opt", !own.Contains("/opt/"));
        Say("a path with a percent sign or a backslash is written as the format reads it",
            Groups(Text(packaged,"\"/a\\\\b/100%/k\""))["Desktop Action record"]["Exec"] == "\"/a\\\\\\\\b/100%%/k\" --from-menu --record");

        string work = Path.Combine(Path.GetTempPath(), "KillerShot-dock-" + Guid.NewGuid().ToString("N"));
        string home = Path.Combine(work, "home"), system = Path.Combine(work, "system"), file = Path.Combine(home, "applications", "net.thekiller.KillerShot.desktop");
        string package = Path.Combine(system, "applications", "net.thekiller.KillerShot.desktop");
        string picture = Path.Combine(home, "icons", "hicolor", "256x256", "apps", "killershot.png");
        byte[] other = [4, 5];
        bool Has(byte[] bytes) => File.Exists(picture) && File.ReadAllBytes(picture).SequenceEqual(bytes);
        void Keep(string command) => MenuEntry.Keep(home, [system], packaged, command, icon);
        void Put(string text) { Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, text); }
        try
        {
            Keep("/new/KillerShot");
            Say("a first start writes the entry", File.ReadAllText(file) == Text(packaged,"/new/KillerShot"));
            // The entry names its icon, and only a package puts that in the desktop's icons. Plasma's taskbar was blank without it.
            Say("and the icon it names", groups["Desktop Entry"]["Icon"] == "killershot" && mine["Desktop Entry"]["Icon"] == "killershot" && Has(icon));
            if (File.Exists(picture)) File.Delete(picture);
            Keep("/new/KillerShot");
            Say("an entry with no icon gets it", Has(icon));
            Keep("/moved/KillerShot");
            Say("it follows a copy that was moved", File.ReadAllText(file) == Text(packaged,"/moved/KillerShot"));
            // Written over, a full disk would cut it short, and every later start would take what's left for the person's own.
            using (var open = OperatingSystem.IsWindows() ? null : File.OpenText(file))
            {
                Keep("/again/KillerShot");
                if (open != null) Say("the entry is swapped for a finished one, never written over", open.ReadToEnd() == Text(packaged, "/moved/KillerShot"));
            }
            Say("and leaves nothing else beside it", File.ReadAllText(file) == Text(packaged, "/again/KillerShot")
                && Directory.GetFileSystemEntries(Path.GetDirectoryName(file)!).Length == 1);
            Put(Old);
            Keep("/new/KillerShot");
            Say("2.0.0's entry gets the list", File.ReadAllText(file) == Text(packaged,"/new/KillerShot"));
            Put(Text(packaged.Replace("Name[de]=", "Name[de]=Alt "), "/new/KillerShot"));
            Keep("/new/KillerShot");
            Say("so does one with another version's list", File.ReadAllText(file) == Text(packaged,"/new/KillerShot"));
            foreach (var (what, changed) in new[] { ("2.0.0's entry", Old), ("an entry with the list", Text(packaged,"/new/KillerShot")) })
            {
                Put(changed.Replace("NoDisplay=true", "NoDisplay=false"));
                Keep("/other/KillerShot");
                Say($"{what} the person changed is left alone", File.ReadAllText(file) == changed.Replace("NoDisplay=true", "NoDisplay=false"));
            }
            foreach (var (what, from, to) in new[] { ("the command", "KillerShot %F", "KillerShot --x11 %F"), ("a command in the list", "--capture monitor", "--capture region") })
            {
                File.Delete(file);
                Keep("/new/KillerShot");
                string changed = File.ReadAllText(file).Replace(from, to);
                Put(changed);
                Keep("/new/KillerShot");
                Say($"an entry where the person changed {what} is left alone", changed.Contains(to) && File.ReadAllText(file) == changed);
            }

            // Another version's icon replaces the one KillerShot wrote, and never one the person chose.
            File.Delete(file);
            File.Delete(picture);
            Keep("/new/KillerShot");
            byte[] first = icon;
            icon = [6, 7, 8];
            // Written over, it would be left broken by a full disk, and then taken for the person's own at every later start.
            // Windows doesn't let an open file be swapped, so there this only checks the outcome.
            using (var open = OperatingSystem.IsWindows() ? null : File.OpenRead(picture))
            {
                Keep("/new/KillerShot");
                byte[] before = new byte[8];
                if (open != null) Say("the older icon is swapped for a finished one, never written over", before[..open.ReadAtLeast(before, 8, false)].SequenceEqual(first));
            }
            Say("another version brings its icon", Has(icon));
            Say("and leaves nothing else beside it", Directory.GetFileSystemEntries(Path.GetDirectoryName(picture)!).Length == 1);
            byte[] second = icon;
            icon = [10, 11];
            void Locked(bool locked)
            {
                if (OperatingSystem.IsWindows()) File.SetAttributes(picture, locked ? FileAttributes.ReadOnly : FileAttributes.Normal);
                else File.SetUnixFileMode(Path.GetDirectoryName(picture)!, UnixFileMode.UserRead | UnixFileMode.UserExecute | (locked ? 0 : UnixFileMode.UserWrite));
            }
            Locked(true);
            Keep("/new/KillerShot");
            bool kept = Has(second);
            Locked(false);
            Keep("/new/KillerShot");
            Say("one that couldn't be replaced is replaced at a later start", kept && Has(icon));
            File.WriteAllBytes(picture, other);
            icon = [9];
            Keep("/new/KillerShot");
            Say("but not over one the person chose", Has(other));
            icon = first;
            File.Delete(picture);

            // A folder of icons KillerShot can't write to, here because a file has its name.
            string pictures = Path.Combine(home, "icons");
            Directory.Delete(pictures, true);
            File.WriteAllText(pictures, "");
            File.Delete(file);
            Keep("/new/KillerShot");
            Say("an icon that can't be written doesn't cost the entry", File.Exists(file));
            File.Delete(pictures);

            Directory.CreateDirectory(Path.GetDirectoryName(package)!);
            File.WriteAllText(package, packaged);
            File.Delete(file);
            string elsewhere = package + ".away";
            File.Move(package, elsewhere);
            Keep("/new/KillerShot");
            icon = [6, 7, 8];
            File.Move(elsewhere, package);
            Keep("killershot");
            Say("another version's package takes the older icon away too", !File.Exists(file) && !File.Exists(picture));
            icon = first;
            foreach (var (what, written) in new[] { ("2.0.0's entry", Old), ("an entry with the list", Text(packaged,"/new/KillerShot")) })
            {
                Put(written);
                Keep("killershot");
                Say($"{what} goes once a package has its own, with its icon", !File.Exists(file) && !File.Exists(picture));
            }
            Put(Text(packaged,"/new/KillerShot"));
            Directory.CreateDirectory(Path.GetDirectoryName(picture)!);
            File.WriteAllBytes(picture, other);
            Keep("killershot");
            Say("an icon the person chose stays", !File.Exists(file) && Has(other));
            Keep("killershot");
            Say("and none is written beside a package's", !File.Exists(file));
        }
        finally { if (Directory.Exists(work)) Directory.Delete(work, true); }
        Console.WriteLine(_failed == 0 ? "PASS" : $"FAIL: {_failed}");
        return _failed == 0 ? 0 : 1;
    }

    private static Dictionary<string, Dictionary<string, string>> Groups(string text)
    {
        var groups = new Dictionary<string, Dictionary<string, string>>();
        Dictionary<string, string>? group = null;
        foreach (string line in text.Split('\n').Where(l => l.Length > 0))
            if (line[0] == '[') groups.Add(line[1..^1], group = []);
            else group!.Add(line[..line.IndexOf('=')], line[(line.IndexOf('=') + 1)..]);   // Add throws on a key written twice
        return groups;
    }

    // The language a desktop asks for. KillerShot has one Portuguese and one Norwegian, and two kinds of Chinese.
    private static string NameKey(string file) => Path.GetFileNameWithoutExtension(file) switch
    {
        "en-US" => "Name",
        "zh-CN" => "Name[zh_CN]",
        "zh-TW" => "Name[zh_TW]",
        var tag => $"Name[{tag.Split('-')[0]}]",
    };

    // Without the marks that show where a Thai line may break: nobody sees them, and the desktop's file has none.
    private static string Words(string file, string key) =>
        XDocument.Load(file).Root!.Elements().Single(e => e.Attributes().Any(a => a.Name.LocalName == "Key" && a.Value == key)).Value.Replace("\u200B", "");

    private static void Say(string what, bool ok)
    {
        Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}");
        if (!ok) _failed++;
    }
}
