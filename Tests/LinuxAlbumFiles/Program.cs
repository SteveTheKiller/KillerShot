using System.Collections;
using System.Reflection;
using System.Runtime.Loader;

// What the album does with files on Linux: a second KillerShot waits while the first one has the album's lock, a new album can
// be made without a desktop keyring, and two pictures whose names differ only in case stay two pictures. It calls into the
// built app, which it doesn't start. Run it on Linux:
//   dotnet LinuxAlbumFiles.dll <folder with KillerShot.dll>
internal static class Program
{
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        string home = Directory.CreateTempSubdirectory("kst-album-files").FullName;
        // Before the app reads them: this run's own folders, and no keyring to ask.
        foreach (string name in new[] { "HOME", "XDG_CONFIG_HOME", "XDG_DATA_HOME", "XDG_CACHE_HOME", "XDG_RUNTIME_DIR" })
            Environment.SetEnvironmentVariable(name, Directory.CreateDirectory(Path.Combine(home, name)).FullName);
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", "unix:path=/nonexistent");
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
        var app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        Type T(string name) => Parts.Need(app.GetType("KillerShot." + name), name);
        Parts.RunStatic(app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", (BindingFlags)60) != null),
            "UseFolder", Directory.CreateDirectory(Path.Combine(home, "settings")).FullName);
        string albums = Directory.CreateDirectory(Path.Combine(home, "library")).FullName;
        Parts.RunStatic(T("Services.CaptureLibrary"), "UseFolder", albums);

        Locks(T("Services.CaptureLibrary"), albums);
        NewAlbum(T("Services.CaptureLibrary"));
        Names(T("Services.FolderCaptures"), Directory.CreateDirectory(Path.Combine(home, "pictures")).FullName);

        Directory.Delete(home, true);
        Console.WriteLine(_failed == 0 ? "PASS" : $"FAIL {_failed}");
        return _failed == 0 ? 0 : 1;
    }

    private static void Locks(Type library, string albums)
    {
        foreach (var (what, method, file, with) in new[]
        {
            ("the list of albums", "AcquireCatalogLock", "albums.lock", Array.Empty<object?>()),
            ("an album", "AcquireTransitionLock", "Library.open.lock", [Path.Combine(albums, "Library.kshot")]),
        })
        {
            var held = new FileStream(Path.Combine(albums, file), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            var letGo = Task.Run(async () => { await Task.Delay(700); held.Dispose(); });
            var waited = System.Diagnostics.Stopwatch.StartNew();
            string got = Outcome(() => ((IDisposable)Parts.Need(Parts.RunStatic(library, method, with))).Dispose());
            Say($"{what} that another KillerShot has open is waited for", got == "" && waited.ElapsedMilliseconds > 500, $"after {waited.ElapsedMilliseconds} ms: {got}");
            letGo.Wait();
        }

        // Waiting is only for a lock. A folder that can't be used says so at once.
        var asked = System.Diagnostics.Stopwatch.StartNew();
        string said = Outcome(() => Parts.RunStatic(library, "AcquireTransitionLock", Path.Combine(albums, "missing", "Library.kshot")));
        Say("a folder that isn't there is reported at once", said != "" && asked.ElapsedMilliseconds < 2000, $"after {asked.ElapsedMilliseconds} ms: {said}");
    }

    private static void NewAlbum(Type library)
    {
        string path = "";
        string said = Outcome(() => path = (string)Parts.Need(Parts.RunStatic(library, "CreateAlbum", "Second")));
        string key = Path.ChangeExtension(path, ".key");
        Say("without a keyring a new album is made", said == "" && File.Exists(path), said);
        Say("and its key file says that it has no key", File.Exists(key) && File.ReadAllBytes(key).AsSpan().SequenceEqual("KSL0"u8), File.Exists(key) ? "another key file" : "no key file");
    }

    private static void Names(Type folders, string pictures)
    {
        byte[] png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");
        string upper = Path.Combine(pictures, "Shot.png"), lower = Path.Combine(pictures, "shot.png");
        File.WriteAllBytes(upper, png);
        File.WriteAllBytes(lower, png);
        Parts.RunStatic(folders, "UseFolder", pictures, null);
        Parts.SetStatic(folders, "Enabled", true);
        string[] Shown() => [.. ((IEnumerable)Parts.Need(Parts.RunStatic(folders, "Items", new object?[] { null }))).Cast<object>()
            .Select(item => (string?)Parts.RunStatic(folders, "PathOf", Parts.Get(item, "Id")) ?? "nothing").Order(StringComparer.Ordinal)];
        string[] both = Shown();
        Say("Shot.png and shot.png are two pictures", both.SequenceEqual([upper, lower]), string.Join(", ", both));
        File.Delete(upper);
        string[] one = Shown();
        Say("and with one deleted the other is still itself", one.SequenceEqual([lower]), string.Join(", ", one));
    }

    private static string Outcome(Action what)
    {
        try { what(); return ""; }
        catch (TargetInvocationException error) { return $"{error.InnerException?.GetType().Name} {error.InnerException?.HResult:x}: {error.InnerException?.Message}"; }
    }

    private static void Say(string what, bool ok, string found)
    {
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {what}{(ok ? "" : ": " + found)}");
        if (!ok) _failed++;
    }
}
