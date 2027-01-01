using System.Diagnostics;
using System.Runtime.Loader;
using Tmds.DBus.Protocol;

// Properties and "Show in file manager" ask the desktop's file manager. It can take seconds to start, and KillerShot's window must
// not stand still for it. With no file manager at all, KillerShot has to find out, so that it can say so. The file manager here is
// a stand-in on a bus of its own. Run it on Linux with dbus-daemon:
//   dotnet LinuxFileManager.dll <folder with KillerShot.dll>
internal static class Program
{
    private static int _failed;

    private static async Task<int> Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]), work = Directory.CreateTempSubdirectory("kst-manager").FullName, file = Path.Combine(work, "a picture.png");
        File.WriteAllText(file, "");
        // A bus that starts nothing by itself: the usual one starts this computer's own file manager when it is asked for one.
        string plain = Path.Combine(work, "bus.conf");
        File.WriteAllText(plain, "<busconfig><type>session</type><listen>unix:tmpdir=/tmp</listen><policy context=\"default\"><allow send_destination=\"*\" eavesdrop=\"true\"/><allow eavesdrop=\"true\"/><allow own=\"*\"/></policy></busconfig>");
        using var daemon = Parts.Need(Process.Start(new ProcessStartInfo("dbus-daemon", $"--config-file={plain} --nofork --print-address=1") { RedirectStandardOutput = true }));
        try
        {
            string address = Parts.Need(daemon.StandardOutput.ReadLine());
            Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", address);
            Environment.SetEnvironmentVariable("PATH", work);   // no program of this computer opens anything
            AssemblyLoadContext.Default.Resolving += (context, name) =>
                File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
            var menu = Parts.Need(AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll")).GetType("KillerShot.Files.ShellContextMenu"));

            Say("Properties with no file manager says that it failed", await Asked("ShowProperties") == false);
            Say("and so does showing a file in its folder", await Asked("ShowInFolder") == false);

            using var bus = new DBusConnection(address);
            var manager = new Manager();
            await bus.ConnectAsync();
            bus.AddMethodHandler(manager);
            await bus.RequestNameAsync("org.freedesktop.FileManager1", RequestNameOptions.None);
            string uri = new Uri(file).AbsoluteUri;
            Say("a file manager is asked for the file's properties", await Asked("ShowProperties") == true && manager.Got == "ShowItemProperties " + uri);
            Say("and to select it in its folder", await Asked("ShowInFolder") == true && manager.Got == "ShowItems " + uri);

            manager.Answers = false;
            var clock = Stopwatch.StartNew();
            var slow = Asked("ShowProperties");
            var held = clock.Elapsed;
            Say($"one that is still starting holds nobody up ({held.TotalMilliseconds:0} ms)", held < TimeSpan.FromSeconds(1));
            Say("and has the request", await slow == true && manager.Got == "ShowItemProperties " + uri);

            // What the app gives back: an answer at once, one to wait for, or nothing at all.
            async Task<bool?> Asked(string what) => Parts.RunStatic(menu, what, file) switch { bool now => now, Task<bool> later => await later, _ => null };
        }
        finally
        {
            daemon.Kill();
            Directory.Delete(work, true);
        }
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed == 0 ? 0 : 1;
    }

    private static void Say(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) _failed++;
    }

    private sealed class Manager : IPathMethodHandler
    {
        internal volatile bool Answers = true;
        internal volatile string Got = "";

        public string Path => "/org/freedesktop/FileManager1";
        public bool HandlesChildPaths => false;

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            var from = context.Request.GetBodyReader();
            Got = context.Request.MemberAsString + " " + string.Join(' ', from.ReadArrayOfString());
            if (!Answers) { context.DisposesAsynchronously = true; return default; }
            using var writer = context.CreateReplyWriter(null);
            context.Reply(writer.CreateMessage());
            return default;
        }
    }
}
