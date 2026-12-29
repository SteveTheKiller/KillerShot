using System.Collections;
using System.Runtime.Loader;

// What the command line tells a script: which windows it can capture, and whether KillerShot was recording. It calls into the
// built app and starts nothing, so it runs on Windows too:
//   dotnet LinuxCommandLine.dll <folder with the Linux build's KillerShot.dll>
internal static class Program
{
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            Path.Combine(folder, name.Name + ".dll") is var file && File.Exists(file) ? context.LoadFromAssemblyPath(file) : null;
        var app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));

        Windows(name => Parts.Need(app.GetType(name), name));

        Recording(Parts.Need(app.GetType("KillerShot.Services.ImageOpenRequests")));

        Console.WriteLine(_failed == 0 ? "PASS" : $"FAIL {_failed}");
        return _failed == 0 ? 0 : 1;
    }

    /// <summary>Programs keep small windows nobody sees, off the screen or in it. They are no picture anybody asks for.</summary>
    private static void Windows(Func<string, Type> type)
    {
        Type top = type("KillerShot.Capture.TopWindow"), rect = type("KillerShot.Native.Win32+RECT");
        var all = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(top))!;
        void Add(int handle, int left, int up, int width, int height) => all.Add(Activator.CreateInstance(top,
            (IntPtr)handle, 0u, Activator.CreateInstance(rect, left, up, left + width, up + height), false, null, false));
        Add(1, 100, 100, 800, 600);
        Add(2, -32000, -32000, 2, 2);
        Add(3, -9997, -9999, 2, 6);
        Add(4, 0, 0, 1920, 1);
        Add(5, 50, 50, 16, 16);

        var listed = (IEnumerable)Parts.Need(Parts.RunStatic(type("KillerShot.Capture.FrozenDesktop"), "Capturable", all));
        string handles = string.Join(" ", listed.Cast<object>().Select(w => Parts.Get(w, "Handle")));
        Check("a small helper window isn't offered, and a small real one is", handles == "1 5", "listed " + handles);
    }

    /// <summary>A stop sent while nothing records is delivered too, so the answer says whether something was recording.</summary>
    private static void Recording(Type queue)
    {
        string folder = Path.Combine(Path.GetTempPath(), "KillerShot-command-line-" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (string? state in new[] { "recording", "idle", null })
            {
                object running = Activator.CreateInstance(queue, folder)!, asking = Activator.CreateInstance(queue, folder)!;
                var taken = new List<string>();
                // The command ends the recording, so the state has to be the one from before it.
                string? now = state;
                Func<string?>? tell = state == null ? null : () => now;
                var answer = (Task<string?>)Parts.Need(Parts.Run(asking, "SendAsync", "cmd:record-stop", "KillerShot-test-nobody-listens", TimeSpan.FromSeconds(10)));
                for (int i = 0; i < 200 && !answer.IsCompleted; i++)
                {
                    Parts.Run(running, "Drain", (Action<string>)(command => { taken.Add(command); now = "idle"; }), tell);
                    Thread.Sleep(20);
                }
                string? said = answer.GetAwaiter().GetResult();
                Check($"the answer to a command sent while the app is {state ?? "an older one"}", said == state && taken is ["cmd:record-stop"], $"answered {said ?? "nothing"}, took {taken.Count}");
            }
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    private static void Check(string what, bool ok, string found)
    {
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {what}{(ok ? "" : ": " + found)}");
        if (!ok) _failed++;
    }
}
