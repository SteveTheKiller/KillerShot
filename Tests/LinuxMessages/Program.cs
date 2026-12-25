using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using Tmds.DBus.Protocol;

// What KillerShot says on Linux when a picture, a recording, a scene or the camera fails: in the app's language, from the
// threads that find it out, and with the name of what to install. Stopping the camera works while its password is asked for.
// It drives the built Linux app without a display and without GStreamer, on a session bus of its own with a stand-in for the
// desktop, and opens no window. Run it on Linux with dbus-daemon installed:
//   dotnet LinuxMessages.dll <folder with KillerShot.dll>
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]), work = Directory.CreateTempSubdirectory("kst-messages").FullName;
        using var daemon = Parts.Need(Process.Start(new ProcessStartInfo("dbus-daemon", "--session --nofork --print-address=1 --address=unix:tmpdir=/tmp") { RedirectStandardOutput = true }), "dbus-daemon");
        try { return Run(folder, work, Parts.Need(daemon.StandardOutput.ReadLine(), "the address of dbus-daemon")); }
        finally { daemon.Kill(); }
    }

    private static int Run(string folder, string work, string address)
    {
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", address);
        Environment.SetEnvironmentVariable("XDG_DATA_HOME", work);   // a program that asks the desktop leaves a menu entry there
        Environment.SetEnvironmentVariable("PATH", work);   // no GStreamer, whatever this computer has
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
        var app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        Type T(string name) => Parts.Need(app.GetTypes().FirstOrDefault(t => t.Name == name), name);
        UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);
        Parts.RunStatic(app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", All) != null), "UseFolder", work);
        var type = Parts.Need(app.GetType("KillerShot.App"));
        var configure = typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0);
        var builder = ((AppBuilder)Parts.Need(configure.MakeGenericMethod(type).Invoke(null, null))).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)Parts.GetStatic(app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", All) != null), "Fonts"))
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        Parts.SetStatic(type, "Args", new[] { "--theme", "Dark" });
        // No desktop lifetime here, so the app's own start stops at its last step; the kit is loaded below.
        try { builder.SetupWithoutStarting(); }
        catch (InvalidOperationException) { }
        Parts.RunStatic(type, "InitializeKit");

        var locales = T("LocaleManager");
        Type gst = T("Gst"), encoder = T("Mp4Encoder"), camera = T("SceneCamera");
        string Text(string key) => (string)Parts.Need(Parts.RunStatic(locales, "Loc", key));
        using var bus = new DBusConnection(address);
        var desktop = new Desktop();
        Task.Run(async () =>
        {
            await bus.ConnectAsync();
            bus.AddMethodHandler(desktop);
            await bus.RequestNameAsync("org.freedesktop.portal.Desktop", RequestNameOptions.None);
        }).GetAwaiter().GetResult();
        string Picture(uint answer) { desktop.Answer = answer; return Refusal(() => Parts.RunStatic(T("ScreenshotPortal"), "Grab")); }
        object writer = RuntimeHelpers.GetUninitializedObject(encoder);
        Parts.Set(writer, "_log", new StringBuilder("No space left on device"));
        // Each message, and what has to be in it in every language.
        var messages = new (string What, string Names, Func<string> Say)[]
        {
            ("no GStreamer", "gstreamer1.0-plugins-good", () => Refusal(() => Parts.RunStatic(gst, "Require", "v4l2src"))),
            ("no PipeWire plugin", "gstreamer1.0-pipewire", () => Refusal(() => Parts.RunStatic(gst, "Require", "pipewiresrc"))),
            ("no H.264 encoder", "gstreamer1.0-plugins-ugly", () => Refusal(() => Parts.RunStatic(gst, "H264", 1000))),
            ("no AAC encoder", "gstreamer1.0-libav", () => Refusal(() => Parts.RunStatic(encoder, "Aac", 128000))),
            ("no sound plugin", "gstreamer1.0-pulseaudio", () => Refusal(() => Parts.Run(Parts.Need(Activator.CreateInstance(T("PulseSource"), [(object)true])), "Start"))),
            ("no v4l2loopback","v4l2loopback-dkms", () => Text((string)Parts.Need(Parts.RunStatic(camera, "Needs", false)))),
            ("v4l2loopback without its tool", "v4l2loopback-utils", () => Text((string)Parts.Need(Parts.RunStatic(camera, "Needs", true)))),
            ("the desktop refused a picture", "KillerShot", () => Picture(2)),
            ("the person closed the desktop's prompt", "", () => Picture(1)),
            ("GStreamer couldn't write the recording", "GStreamer", () => ((Exception)Parts.Need(Parts.Run(writer, "Failed", [null]))).Message.Replace(" No space left on device", "")),
            ("the running copy doesn't answer", "KillerShot", () => Text("Str_Tray_NotAnsweringTitle")),
            ("and what to do about it", "KillerShot", () => Text("Str_Tray_NotAnswering")),
            ("no screenshot portal", "xdg-desktop-portal", () => Text("Str_Cap_PortalMissing")),
            ("more than one screen on Wayland", "Wayland", () => Text("Str_Cast_OneScreen")),
            ("another screen was shared", "", () => Text("Str_Cast_WrongScreen")),
            ("the rendering choice", "", () => Text("Str_About_RenderHint")),
        };

        var english = new Dictionary<string, string>();
        int languages = 0;
        foreach (object locale in Enum.GetValues(Parts.GetStatic(locales, "Current").GetType()).Cast<object>().OrderBy(l => Parts.RunStatic(locales, "FileFor", l) != null))
        {
            string code = Parts.RunStatic(locales, "FileFor", locale) as string ?? "en-US";
            Parts.RunStatic(locales, "Apply", locale);
            for (int i = 0; i < 5; i++) Dispatcher.UIThread.RunJobs();
            languages++;
            foreach (var (what, names, say) in messages)
            {
                string text = "";
                // A recording and a scene start on threads of their own, while the window's thread may be waiting for them.
                var worker = new Thread(() => { try { text = say(); } catch (Exception error) { text = error.InnerException?.ToString() ?? error.ToString(); } });
                worker.Start();
                worker.Join();
                if (code == "en-US") { english[what] = text; Console.WriteLine($"     {what}: {text.Split('\n')[0]}"); }
                bool good = text.Contains(names) && !text.StartsWith("Str_") && !text.Contains("Exception") && !text.Contains("{0}")
                    && !text.Contains("Remote Desktop") && !text.Any(c => c is '\u2013' or '\u2014') && (code == "en-US" || text != english[what]);
                if (!good) Say($"{code}, {what}: {text.Split('\n')[0]}", false);
            }
        }
        Say($"{messages.Length} messages in {languages} languages", languages == 28);

        // The camera's password prompt. Stand-ins take the place of the module, its tool and the desktop's prompt.
        string asked = Path.Combine(work, "asked");
        Program("modinfo", "exit 0");
        Program("v4l2loopback-ctl", "exit 0");
        Program("pkexec", "exit 126");
        object loopback = Parts.Get(Parts.Need(Application.Current), "Camera");
        Parts.Run(loopback, "Start");
        Say("the prompt was closed, so it says why there is no camera", Off(5) && Problem() == Text("Str_Scene_CameraDeclined"));
        Program("pkexec", $"echo yes > '{asked}'; exec /bin/sleep 20");
        Parts.Run(loopback, "Start");
        for (int i = 0; i < 100 && !File.Exists(asked); i++) Thread.Sleep(50);
        Say("the camera waits while the password is asked for", File.Exists(asked) && !Off(1));
        Parts.Run(loopback, "Stop");
        Say("Stop works while the prompt is open", Off(5));
        Say($"and is no problem to report ({Problem()})", Problem() == null);

        string? Problem() => (loopback.GetType().GetProperty("Problem", All)?.GetValue(loopback) as Exception)?.Message;
        bool Off(int seconds)
        {
            for (int i = 0; i < seconds * 20; i++)
            {
                Dispatcher.UIThread.RunJobs();
                if (Parts.Get(loopback, "State").ToString() == "Off") return true;
                Thread.Sleep(50);
            }
            return false;
        }
        void Program(string name, string does)
        {
            string path = Path.Combine(work, name);
            File.WriteAllText(path, "#!/bin/sh\n" + does + "\n");
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        Directory.Delete(work, true);
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed == 0 ? 0 : 1;
    }

    /// <summary>Takes a picture's request as the desktop does, and answers 1 when the person closed the prompt, 2 when it refuses.</summary>
    private sealed class Desktop : IPathMethodHandler
    {
        internal volatile uint Answer;
        public string Path => "/org/freedesktop/portal/desktop";
        public bool HandlesChildPaths => false;

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            if (context.Request.MemberAsString != "Screenshot") { context.ReplyUnknownMethodError(); return default; }
            var asked = context.Request.GetBodyReader();
            asked.ReadString();
            string token = asked.ReadDictionaryOfStringToVariantValue()["handle_token"].GetString();
            string request = $"{Path}/request/{Parts.Need(context.Request.SenderAsString).TrimStart(':').Replace('.', '_')}/{token}";
            using var reply = context.CreateReplyWriter("o");
            reply.WriteObjectPath(request);
            context.Reply(reply.CreateMessage());
            using var signal = context.Connection.GetMessageWriter();
            signal.WriteSignalHeader(null, request, "org.freedesktop.portal.Request", "Response", "ua{sv}");
            signal.WriteUInt32(Answer);
            signal.WriteDictionaryEnd(signal.WriteDictionaryStart());
            context.Connection.TrySendMessage(signal.CreateMessage());
            return default;
        }
    }

    /// <summary>The sentence a refused start gives.</summary>
    private static string Refusal(Action start)
    {
        try { start(); return "(it started)"; }
        catch (TargetInvocationException error) when (error.InnerException is { } inner) { return inner.Message; }
    }

    private static void Say(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) _failed++;
    }
}
