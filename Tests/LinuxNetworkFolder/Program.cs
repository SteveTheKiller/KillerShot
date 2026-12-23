using System.Reflection;
using System.Runtime.Loader;

// What KillerShot does with a folder on a network mount on Linux: its menus never list it, and working that out never
// touches it, because a share that is slow or gone holds whoever does. It drives the built Linux app without a display.
//   dotnet LinuxNetworkFolder.dll <folder with KillerShot.dll> <a folder on a network mount> <an idle automount>
// WSL's /mnt/c is a network mount (9p). The idle automount can be a systemd one of a tmpfs: anything that touches it
// mounts the tmpfs, and that shows in the list of mounts.
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static Assembly _app = null!;
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]), network = args[1], idle = args[2];
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
        _app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        string scratch = Directory.CreateTempSubdirectory("kst-network").FullName;
        _app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", All) != null).GetMethod("UseFolder", All)!.Invoke(null, [scratch]);

        if (!Idle(idle)) { Console.WriteLine($"FAIL {idle} is not an idle automount, so this run proves nothing"); return 1; }
        string empty = Directory.CreateDirectory(Path.Combine(scratch, "empty")).FullName;
        string pictures = Directory.CreateDirectory(Path.Combine(scratch, "pictures")).FullName;
        File.WriteAllBytes(Path.Combine(pictures, "a.png"), Png);
        string Link(string name, string target) { string path = Path.Combine(scratch, name); Directory.CreateSymbolicLink(path, target); return path; }

        Say("a local folder with no pictures has no Make PDF", !Offers(empty));
        Say("a local folder with a picture has it", Offers(pictures));
        Say("a link to a local folder is looked into", Offers(Link("to-pictures", "pictures")) && !Offers(Link("to-empty", empty)));
        Say("links that go round in a circle end", !Offers(Link("round", "round")));
        Say("a folder that isn't there has none", !Offers(Path.Combine(scratch, "missing")));
        Say("a folder on a network mount has it unlisted", Offers(Directory.CreateDirectory(Path.Combine(network, "kst-empty")).FullName));

        foreach (string path in new[] { idle, idle + "/", Path.Combine(idle, "shots", "today"), Link("direct", idle), Path.Combine(Link("parent", Path.GetDirectoryName(idle)!), Path.GetFileName(idle), "shots"),
            Link("relative", Path.GetRelativePath(scratch, idle)), Path.Combine(Link("twice", "direct"), "shots") })
            Say($"a share that isn't mounted yet has it, untouched: {path.Replace(scratch, "~")}", Offers(path) & Idle(idle));

        _app.GetType("KillerShot.Files.Browser", true)!.GetMethod("ListDrives", All)!.Invoke(null, null);
        Say("the list of drives leaves it untouched", Idle(idle));

        Captures.GetMethod("UseFolder", All)!.Invoke(null, [pictures, null]);
        Say("a local screenshot is a local one", !Network(First("folder")));
        string shots = Directory.CreateDirectory(Path.Combine(network, "kst-shots")).FullName;
        File.WriteAllBytes(Path.Combine(shots, "b.png"), Png);
        Captures.GetMethod("UseFolder", All)!.Invoke(null, [shots, null]);
        Say("a screenshot on a network mount is a network one", Network(First("folder")));

        Directory.Delete(scratch, true);
        Directory.Delete(shots, true);
        Directory.Delete(Path.Combine(network, "kst-empty"));
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed;
    }

    private static Type Captures => _app.GetType("KillerShot.Services.FolderCaptures", true)!;
    private static bool Offers(string folder) => (bool)_app.GetType("KillerShot.Services.KillerPdfHandoff", true)!.GetMethod("OffersMakePdf", All)!.Invoke(null, [folder])!;
    private static bool Network(long id) => (bool)Captures.GetMethod("IsNetworkItem", All)!.Invoke(null, [id])!;
    private static long First(string _)
    {
        var item = ((System.Collections.IEnumerable)Captures.GetMethod("Items", All)!.Invoke(null, [null])!).Cast<object>().First();
        return (long)item.GetType().GetProperty("Id")!.GetValue(item)!;
    }

    /// <summary>Only the automounter's own entry is at the place, so nothing has touched it.</summary>
    private static bool Idle(string place)
    {
        var types = File.ReadLines("/proc/self/mountinfo").Select(line => line.Split(' ')).Where(f => f[4] == place).Select(f => f[Array.IndexOf(f, "-") + 1]).ToList();
        return types is ["autofs"];
    }

    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    private static void Say(string what, bool ok)
    {
        if (!ok) _failed++;
        Console.WriteLine((ok ? "ok   " : "FAIL ") + what);
    }
}
