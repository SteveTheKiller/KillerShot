using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Tmds.DBus.Protocol;

// What KillerShot tells a screen reader on Linux by itself. It starts the whole built app under Wayland's settings, without
// a display, and listens on an accessibility bus of its own, as Orca does. It opens no window. Run it on Linux with
// dbus-daemon installed:
//   dotnet LinuxSpokenMessages.dll <folder with KillerShot.dll>
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static readonly ConcurrentQueue<string> Messages = new();
    private static Assembly? _app;
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]), home = Directory.CreateTempSubdirectory("kst-spoken").FullName;
        using var bus = Parts.Need(Process.Start(new ProcessStartInfo("dbus-daemon", "--session --nofork --print-address=1 --address=unix:tmpdir=/tmp") { RedirectStandardOutput = true }), "dbus-daemon");
        try
        {
            string address = Parts.Need(bus.StandardOutput.ReadLine(), "the address of dbus-daemon");
            Start(folder, home, address);
            using var listener = new DBusConnection(address);
            Finish(Listen(listener));
            // The app gets onto the bus in its own time, which is seconds on a busy computer. What it says before that is lost.
            var bridge = Parts.Need(_app!.GetTypes().FirstOrDefault(t => t.FullName == "KillerFamily.Accessibility.ScreenReader")?.GetField("_wayland", All));
            for (int i = 0; i < 300 && bridge.GetValue(null) == null; i++) Wait(100);
            Wait(500);
            Check(home);
        }
        finally { bus.Kill(); }
        Directory.Delete(home, true);
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed;
    }

    private static void Start(string folder, string home, string address)
    {
        // Before the app reads them: this run's own folders, Wayland, and no desktop beyond the accessibility bus.
        foreach (string name in new[] { "HOME", "XDG_CONFIG_HOME", "XDG_DATA_HOME", "XDG_CACHE_HOME", "XDG_RUNTIME_DIR" })
            Environment.SetEnvironmentVariable(name, Directory.CreateDirectory(Path.Combine(home, name)).FullName);
        Environment.SetEnvironmentVariable("WAYLAND_DISPLAY", "none");
        Environment.SetEnvironmentVariable("XDG_SESSION_TYPE", "wayland");
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", "unix:path=/nonexistent");
        Environment.SetEnvironmentVariable("AT_SPI_BUS_ADDRESS", address);
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
        _app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);

        Parts.RunStatic(_app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", All) != null), "UseFolder", Directory.CreateDirectory(Path.Combine(home, "settings")).FullName);
        Parts.RunStatic(T("Services.CaptureLibrary"), "UseFolder", Path.Combine(home, "library"));
        foreach (var action in Enum.GetValues(T("Capture.ShortcutAction")))
            Parts.RunStatic(T("Services.CaptureSettings"), "SetShortcutText", action, "");   // nothing to grab
        var type = T("App");
        Parts.SetStatic(type, "OnWayland", true);   // the app's own Main reads it from the session
        Parts.SetStatic(type, "Args", new[] { "--theme", "Dark" });
        var configure = typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0);
        var builder = ((AppBuilder)Parts.Need(configure.MakeGenericMethod(type).Invoke(null, null))).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)Parts.GetStatic(_app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", All) != null), "Fonts"))
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        builder.SetupWithLifetime(new ClassicDesktopStyleApplicationLifetime());
    }

    private static void Check(string home)
    {
        var app = Parts.Need(Application.Current);
        var window = (Window)Parts.Get(app, "EditorWindow");
        string picture = Path.Combine(home, "picture.png");
        using (var image = new RenderTargetBitmap(new PixelSize(400, 300))) image.Save(picture, new PngBitmapEncoderOptions());
        Call(app, "OpenImage", picture);
        Wait(300);

        // A capture held for review, and the next one.
        object document = Parts.Get(window, "_doc");
        void Review() => Call(window, "BeginReview", document, DateTime.Now, Enum.Parse(T("Capture.CaptureMode"), "Region"));
        Expect("the review bar says a capture waits", Hear(Review), Loc("Str_Review_Hint"));
        Call(window, "TestDiscardReview");
        Call(app, "OpenImage", picture);
        document = Parts.Get(window, "_doc");
        Expect("and says it again for the next one", Hear(Review), Loc("Str_Review_Hint"));
        Parts.Set(window, "_review", null);
        Call(window, "SyncReview");

        // Text in picture.
        const string text = "Hello from the picture";
        var recognize = Parts.Need(window.GetType().GetProperty("RecognizeTextAsync", All));
        recognize.SetValue(window, Expression.Lambda(recognize.PropertyType, Expression.Constant(Task.FromResult<string?>(text)), Expression.Parameter(recognize.PropertyType.GetGenericArguments()[0])).Compile());
        Parts.Set(window, "CopyTextToClipboard", (Action<string>)(_ => { }));
        Expect("reading the picture's text says what was copied", Hear(() => Call(window, "ReadPictureTextAsync", null, true)), string.Format(Loc("Str_Ocr_Copied"), text.Length));
        ((Avalonia.Controls.Primitives.Popup)Parts.Get(window, "_textPopup")).IsOpen = false;

        // A crop placed and moved with the keyboard.
        object canvas = Parts.Get(window, "Editor");
        Call(canvas, "SetTool", Enum.Parse(T("Editor.ToolKind"), "Crop"));
        string? Region() => Parts.Need(canvas.GetType().GetProperty("KeyboardRegionName", All)).GetValue(canvas) as string;
        void Press(string key)
        {
            var handle = Parts.Need(canvas.GetType().GetMethod("HandleRegionKey", All));
            handle.Invoke(canvas, [Enum.Parse(handle.GetParameters()[0].ParameterType, key), Enum.ToObject(handle.GetParameters()[1].ParameterType, 0)]);
        }
        var heard = Hear(() => Press("Enter"));
        Expect("a crop started with the keyboard is said", heard, Region() ?? "(no crop)");
        heard = Hear(() => Press("Right"));
        Expect("and where it moves", heard, Region() ?? "(no crop)");
        Press("Escape");

        // The recording bar.
        object area = Parts.Need(Activator.CreateInstance(T("Native.Win32+RECT"), 0, 0, 400, 300));
        var recording = T("Video.RecordingChrome").GetConstructors(All).Single(c => !c.IsStatic).Invoke([area, true]);
        Call(recording, "Show");
        Wait(200);
        heard = Hear(() => Call(recording, "SetRecording", TimeSpan.FromSeconds(5), true));
        Expect("pausing a recording is said", heard, Loc("Str_Rec_Paused") + "  0:05");
        Call(recording, "Close");

        // The count before a picture of a scene: it is said as it starts, and once a second.
        Call(window, "ShowScenes");
        object studio = Parts.Get(window, "Studio");
        Call(Parts.Get(studio, "Set"), "AddPicture", picture, true);
        Call(studio, "Edited");
        Wait(1000);
        Parts.SetStatic(T("Services.CaptureSettings"), "SceneDelaySeconds", 5);
        heard = Hear(() => Call(window, "TakePicture"));
        Expect("the count before a picture is said", [.. heard.Take(1)], "5");
        heard = Hear(() => { });
        Expect("and each second of it", [.. heard.Take(1)], "4");
        Call(window, "CancelPicture");
        Call(window, "LeaveScenes");
        Wait(300);

        // The scrolling capture's card. Its grabber is never asked for a picture here.
        var grabber = typeof(DispatchProxy).GetMethods().Single(m => m.Name == "Create" && !m.IsGenericMethod).Invoke(null, [T("Capture.IFrameGrabber"), typeof(NoFrames)]);
        var session = T("Shell.ScrollCaptureSession").GetConstructors(All).Single(c => !c.IsStatic);
        object scroll = session.Invoke([area, Expression.Lambda(session.GetParameters()[1].ParameterType, Expression.Constant(grabber, T("Capture.IFrameGrabber"))).Compile(), null]);
        Expect("the scrolling capture says how to finish", Hear(() => Call(scroll, "RunAsync")), Loc("Str_Scroll_Away"));
        Call(scroll, "Finish", false, null);
    }

    /// <summary>What is said after an action, and in the time a text takes to settle after the first message.</summary>
    private static List<string> Hear(Action action)
    {
        Messages.Clear();
        action();
        for (int i = 0; i < 40 && Messages.IsEmpty; i++) Wait(100);
        Wait(800);
        return [.. Messages];
    }

    private static void Expect(string what, List<string> heard, string wanted)
    {
        bool ok = heard.SequenceEqual([wanted]);
        if (!ok) _failed++;
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what + (ok ? "" : $"\n     wanted: {wanted}\n     heard:  {(heard.Count == 0 ? "(nothing)" : string.Join(" | ", heard))}"));
    }

    private static async Task Listen(DBusConnection listener)
    {
        await listener.ConnectAsync();
        await listener.AddMatchAsync(
            new MatchRule { Type = MessageType.Signal, Interface = "org.a11y.atspi.Event.Object", Member = "Announcement" },
            static (Message message, object? _) =>
            {
                var body = message.GetBodyReader();
                body.ReadString();
                body.ReadInt32();
                body.ReadInt32();
                return body.ReadVariantValue().GetString();
            },
            static (Notification<string> change) => { if (change.HasValue) Messages.Enqueue(change.Value); },
            emitOnCapturedContext: false);
    }

    private static void Finish(Task task)
    {
        for (int i = 0; i < 100 && !task.IsCompleted; i++) Wait(20);
        if (!task.IsCompleted) throw new TimeoutException("The accessibility bus didn't answer.");
        task.GetAwaiter().GetResult();
    }

    private static void Wait(int milliseconds)
    {
        var frame = new DispatcherFrame();
        DispatcherTimer.RunOnce(() => frame.Continue = false, TimeSpan.FromMilliseconds(milliseconds));
        Dispatcher.UIThread.PushFrame(frame);
    }

    private static object? Call(object on, string name, params object?[] with) =>
        on.GetType().GetMethods(All).Single(m => m.Name == name && m.GetParameters().Length == with.Length).Invoke(on, with);
    private static string Loc(string key) => (string)Parts.Need(Parts.RunStatic(T("Services.LocaleManager"), "Loc", key), key);
    private static Type T(string name) => Parts.Need(_app?.GetType("KillerShot." + name), name);
}

/// <summary>Stands in for the screen grabber.</summary>
public class NoFrames : DispatchProxy
{
    protected override object? Invoke(MethodInfo? method, object?[]? args) =>
        method?.ReturnType is { IsValueType: true } type && type != typeof(void) ? Activator.CreateInstance(type) : null;
}
