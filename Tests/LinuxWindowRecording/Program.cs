using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

// Recording a window on X11, taking a picture of one and showing one in a scene, read by the built Linux app from windows this test makes: a red one,
// a green one of another program over it, a menu and a dialog of its own. Run it against an X server of its own, never the desktop's, because
// the windows show there:
//   Xvfb :77 & DISPLAY=:77 dotnet LinuxWindowRecording.dll <folder with KillerShot.dll> <compositor or bare>
// "compositor" keeps every window's picture whole, as the current desktops do. "bare" has only the screen to read.
internal static class Program
{
    private const string Lib = "libX11.so.6", Composite = "libXcomposite.so.1";
    [DllImport(Lib)] private static extern IntPtr XOpenDisplay(string name);
    [DllImport(Lib)] private static extern nuint XDefaultRootWindow(IntPtr d);
    [DllImport(Lib)] private static extern nuint XCreateSimpleWindow(IntPtr d, nuint parent, int x, int y, uint w, uint h, uint border, nuint borderColor, nuint color);
    [DllImport(Lib)] private static extern int XChangeWindowAttributes(IntPtr d, nuint w, nuint mask, ref Attributes a);
    [DllImport(Lib)] private static extern int XMapRaised(IntPtr d, nuint w);
    [DllImport(Lib)] private static extern int XUnmapWindow(IntPtr d, nuint w);
    [DllImport(Lib)] private static extern int XDestroyWindow(IntPtr d, nuint w);
    [DllImport(Lib)] private static extern int XMoveResizeWindow(IntPtr d, nuint w, int x, int y, uint width, uint height);
    [DllImport(Lib)] private static extern int XSetWindowBackground(IntPtr d, nuint w, nuint color);
    [DllImport(Lib)] private static extern int XClearWindow(IntPtr d, nuint w);
    [DllImport(Lib)] private static extern int XSetTransientForHint(IntPtr d, nuint w, nuint owner);
    [DllImport(Lib)] private static extern int XWarpPointer(IntPtr d, nuint from, nuint to, int x, int y, uint w, uint h, int toX, int toY);
    [DllImport(Lib)] private static extern nuint XInternAtom(IntPtr d, string name, int onlyIfExists);
    [DllImport(Lib)] private static extern int XSetSelectionOwner(IntPtr d, nuint selection, nuint owner, nuint time);
    [DllImport(Lib)] private static extern int XChangeProperty(IntPtr d, nuint w, nuint property, nuint type, int format, int mode, byte[] data, int items);
    [DllImport(Lib)] private static extern int XDeleteProperty(IntPtr d, nuint w, nuint property);
    [DllImport(Lib)] private static extern int XSync(IntPtr d, int discard);
    [DllImport(Composite)] private static extern void XCompositeRedirectSubwindows(IntPtr d, nuint w, int update);

    [StructLayout(LayoutKind.Sequential)]
    private struct Attributes
    {
        public nuint BackgroundPixmap, BackgroundPixel, BorderPixmap, BorderPixel;
        public int BitGravity, WinGravity, BackingStore;
        public nuint BackingPlanes, BackingPixel;
        public int SaveUnder;
        public nint EventMask, DoNotPropagate;
        public int OverrideRedirect;
        public nuint Colormap, Cursor;
    }

    private const uint Red = 0xE61414, Green = 0x14E614, Blue = 0x1414E6, Yellow = 0xE6E614;
    private static IntPtr D;
    private static nuint _root;
    private static Assembly _app = null!;
    private static int _failed;

    private static void Say(string what, bool ok, object? detail = null)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what + (ok ? "" : ": " + detail));
        if (!ok) _failed++;
    }

    private static nuint Window(uint color, int x, int y, int width, int height, int program, bool popup = false, nuint owner = 0)
    {
        nuint window = XCreateSimpleWindow(D, _root, x, y, (uint)width, (uint)height, 0, 0, color);
        if (popup)
        {
            var a = new Attributes { OverrideRedirect = 1 };
            XChangeWindowAttributes(D, window, 1 << 9, ref a);
        }
        else
        {
            byte[] name = "recorded\0Recorded\0"u8.ToArray();
            XChangeProperty(D, window, XInternAtom(D, "WM_CLASS", 0), 31, 8, 0, name, name.Length);
        }
        // A 32-bit property is one long per item for Xlib. 6 is CARDINAL.
        XChangeProperty(D, window, XInternAtom(D, "_NET_WM_PID", 0), 6, 32, 0, BitConverter.GetBytes((long)program), 1);
        if (owner != 0) XSetTransientForHint(D, window, owner);
        XMapRaised(D, window);
        XSync(D, 0);
        return window;
    }

    private static object Rect(int l, int t, int r, int b) => Activator.CreateInstance(T("Native.Win32+RECT"), l, t, r, b)!;
    private static Type T(string name) => Parts.Need(_app.GetType("KillerShot." + name), name);
    private static object New(string type, params object?[] with) =>
        Activator.CreateInstance(T(type), BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, with, null)!;

    /// <summary>The app's own window source, fitted into a video of the window's first size.</summary>
    private sealed class Recording(nuint window, int width, int height, bool cursor = false, bool dialogs = true)
    {
        private readonly object _source = Source(window, width, height, cursor, dialogs);
        private byte[] _video = [];

        private static object Source(nuint window, int width, int height, bool cursor, bool dialogs) =>
            New("Capture.WindowSource", Picked(window, width, height), cursor, dialogs);
        private static object Picked(nuint window, int width, int height) => New("Capture.RecordedWindow", (IntPtr)window, Rect(0, 0, width, height), Rect(0, 0, width, height));

        private object? _grabber;

        public bool Grab()
        {
            _grabber ??= New("Capture.WindowGrabber", _source, Picked(window, width, height), width, height);
            _video = new byte[width * height * 4];
            try { return (bool)Parts.Run(_grabber, "Grab", _video)!; }
            catch (TargetInvocationException e) when (e.InnerException is { } inner) { throw inner; }
        }

        public int Of(uint color)
        {
            int found = 0;
            for (int i = 0; i < _video.Length; i += 4) if ((BitConverter.ToUInt32(_video, i) & 0xFFFFFF) == color) found++;
            return found;
        }

        public string? Place => _source.GetType().GetProperty("Place")!.GetValue(_source)?.ToString();
        public string Seen => $"red={Of(Red)} green={Of(Green)} blue={Of(Blue)} yellow={Of(Yellow)} black={Of(0)} of {width * height}, at {Place ?? "nowhere"}{Problem}";
        private string Problem
        {
            get
            {
                object feed = _source.GetType().GetField("_feed", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(_source)!;
                return feed.GetType().GetProperty("LastError", BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy)?.GetValue(feed) is Exception e ? ", " + e : "";
            }
        }

        /// <summary>Takes frames until it is so, as a recording would, for up to three seconds.</summary>
        public bool Until(Func<bool> so)
        {
            for (int i = 0; i < 150; i++, Thread.Sleep(20)) if (Grab() && so()) return true;
            return false;
        }

        public void Stop() => ((IDisposable)_source).Dispose();
    }

    /// <summary>The part of a picked window the recording starts with.</summary>
    private static string? Start(nuint window, int left = 700)
    {
        object picked = New("Capture.RecordedWindow", (IntPtr)window, Rect(700, 500, 940, 640), Rect(left, 500, 940, 640));
        object? readable = T("Scenes.WindowFeed").GetMethod("Readable", BindingFlags.NonPublic | BindingFlags.Static)?.Invoke(null, [picked]);
        return readable?.GetType().GetProperty("Area", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(readable)?.ToString();
    }

    /// <summary>A picture of the window, as a Window capture takes it: what the desktop showed as it froze, or the window's own.</summary>
    private sealed class Picture
    {
        private readonly byte[] _pixels = [];
        public string? Place { get; }

        public Picture(nuint window, bool dialogs = true)
        {
            Parts.RunStatic(Settings, "SetBool", "WindowDialogs", dialogs);
            object frozen = Parts.Need(Parts.RunStatic(T("Capture.FrozenDesktop"), "Capture", false));
            if (Parts.RunStatic(T("Capture.WindowCapture"), "Take", (IntPtr)window, frozen, false) is not { } taken) return;
            (_pixels, Place) = ((byte[])Parts.Get(taken, "Item1"), Parts.Get(taken, "Item2").ToString());
        }

        public int Of(uint color)
        {
            int found = 0;
            for (int i = 0; i < _pixels.Length; i += 4) if (BitConverter.ToUInt32(_pixels, i) == (color | 0xFF000000)) found++;
            return found;
        }
        public string Seen => $"red={Of(Red)} green={Of(Green)} blue={Of(Blue)} yellow={Of(Yellow)} black={Of(0)}, at {Place ?? "nowhere"}";
    }
    /// <summary>The window as a source in a scene, live, found by its program as a saved scene finds it.</summary>
    private sealed class InScene
    {
        private readonly object _feed;
        private object? _frame;

        public InScene(nuint window)
        {
            var open = (System.Collections.IEnumerable)Parts.Need(Parts.RunStatic(T("Scenes.WindowFeed"), "OpenWindows"));
            object target = open.Cast<object>().Single(w => (long)Parts.Get(w, "Handle") == (long)window);
            _feed = New("Scenes.WindowFeed", target.ToString(), IntPtr.Zero, true);
            Parts.Run(_feed, "Start", (object)null!);   // no feed before it to wait for
        }

        public string State => $"{Parts.Get(_feed, "State")}, {Parts.Get(_feed, "Problem")}";
        public string Size => _frame == null ? "none" : $"{Parts.Get(_frame, "Width")}x{Parts.Get(_frame, "Height")}";
        public string Seen => $"red={Of(Red)} green={Of(Green)} black={Of(0)}, {Size}, {State}";

        public int Of(uint color)
        {
            if (_frame == null) return 0;
            var pixels = (byte[])Parts.Get(_frame, "Pixels");
            int found = 0;
            for (int i = 0; i < pixels.Length; i += 4) if (BitConverter.ToUInt32(pixels, i) == (color | 0xFF000000)) found++;
            return found;
        }

        public bool Until(Func<bool> so)
        {
            for (int i = 0; i < 200; i++, Thread.Sleep(20))
            {
                _frame = Parts.Run(_feed, "Latest");
                if (so()) return true;
            }
            return false;
        }

        public void Stop() => ((IDisposable)_feed).Dispose();
    }

    private static Type Settings => _app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", (BindingFlags)60) != null);

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        bool compositor = args[1] == "compositor";
        Environment.SetEnvironmentVariable("WAYLAND_DISPLAY", null);
        Environment.SetEnvironmentVariable("XDG_SESSION_TYPE", "x11");
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
        _app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        // Xlib reads the variable itself, so setting it here would not reach the app.
        string display = Environment.GetEnvironmentVariable("DISPLAY") ?? "";
        D = XOpenDisplay(display);
        if (D == IntPtr.Zero) throw new InvalidOperationException("No X server at DISPLAY=" + display + ".");
        _root = XDefaultRootWindow(D);
        if (compositor)
        {
            XCompositeRedirectSubwindows(D, _root, 0);   // 0 keeps each picture and still paints the screen, as a desktop's compositor does
            XSetSelectionOwner(D, XInternAtom(D, "_NET_WM_CM_S0", 0), XCreateSimpleWindow(D, _root, -10, -10, 1, 1, 0, 0, 0), 0);
        }
        XWarpPointer(D, 0, _root, 0, 0, 0, 0, 1, 1);

        const int W = 300, H = 200, All = W * H, Mine = 4001, Other = 4002;
        nuint window = Window(Red, 100, 100, W, H, Mine);
        nuint cover = Window(Green, 150, 120, 400, 300, Other);
        var video = new Recording(window, W, H);

        if (compositor) Say("the window over it stays out", video.Until(() => video.Of(Red) == All), video.Seen);
        else Say("without a compositor the window over it is in the picture", video.Until(() => video.Of(Red) == All - 250 * 180 && video.Of(Green) == 250 * 180), video.Seen);

        XMoveResizeWindow(D, window, 400, 40, W, H);
        XMoveResizeWindow(D, cover, 420, 60, 400, 300);
        XSync(D, 0);
        Say("it follows the window", video.Until(() => video.Place == $"400,40 {W}x{H}" && video.Of(Red) == (compositor ? All : All - 280 * 180)), video.Seen);

        XUnmapWindow(D, cover);
        XMoveResizeWindow(D, window, -100, 40, W, H);
        XSync(D, 0);
        Say(compositor ? "past the edge of the screen it is still whole" : "past the edge of the screen it is black", video.Until(() => video.Place == $"-100,40 {W}x{H}" && video.Of(Red) == (compositor ? All : All - 100 * H) && (compositor || video.Of(0) == 100 * H)), video.Seen);

        XMoveResizeWindow(D, window, 100, 100, 200, 100);
        XSync(D, 0);
        Say("a smaller window keeps its size on black", video.Until(() => video.Of(Red) == 200 * 100 && video.Of(0) == All - 200 * 100), video.Seen);
        XMoveResizeWindow(D, window, 100, 100, 600, 400);
        XSync(D, 0);
        Say("a larger one is scaled down", video.Until(() => video.Of(Red) == All), video.Seen);
        XMoveResizeWindow(D, window, 100, 100, W, H);
        XMapRaised(D, cover);
        XMoveResizeWindow(D, cover, 150, 120, 400, 300);
        XSync(D, 0);

        nuint menu = Window(Blue, 120, 130, 60, 40, Mine, popup: true), foreign = Window(Yellow, 120, 200, 60, 40, Other, popup: true);
        Say("its own menu is in it", video.Until(() => video.Of(Blue) == 60 * 40), video.Seen);
        if (compositor) Say("another program's is not", video.Of(Yellow) == 0 && video.Of(Green) == 0, video.Seen);
        XDestroyWindow(D, menu);
        XDestroyWindow(D, foreign);
        XSync(D, 0);
        Say("and gone once closed", video.Until(() => video.Of(Blue) == 0), video.Seen);

        if (compositor)
        {
            var alone = new Recording(window, W, H, dialogs: false);
            nuint dialog = Window(Blue, 300, 180, 200, 100, Mine, owner: window);
            Say("its dialog is in it, cut at the window's edge", video.Until(() => video.Of(Blue) == 100 * 100), video.Seen);
            Say("unless windows are captured without their dialogs", alone.Until(() => alone.Of(Red) == All) && alone.Of(Blue) == 0, alone.Seen);
            alone.Stop();
            XDestroyWindow(D, dialog);
            XSync(D, 0);
            Say("and gone once closed too", video.Until(() => video.Of(Red) == All), video.Seen);
        }

        // Pictures of the same window, from here to the next heading.
        string settings = Directory.CreateTempSubdirectory("kst-picture").FullName;
        Parts.RunStatic(Settings, "UseFolder", settings);
        const int Whole = 200 * 100;
        var picture = new Picture(window);
        if (compositor) Say("the window over it stays out of a picture", picture.Of(Red) == All && picture.Place == $"100,100 {W}x{H}", picture.Seen);
        else Say("without a compositor it is in the picture too", picture.Of(Red) == All - 250 * 180 && picture.Of(Green) == 250 * 180, picture.Seen);
        if (compositor)
        {
            nuint dialog = Window(Blue, 300, 180, 200, 100, Mine, owner: window), pop = Window(Yellow, 120, 130, 60, 40, Mine, popup: true);
            XMapRaised(D, cover);
            XSync(D, 0);
            picture = new Picture(window);
            Say("its dialog is whole in the picture", picture.Of(Blue) == Whole && picture.Place == "100,100 400x200", picture.Seen);
            picture = new Picture(window, dialogs: false);
            Say("and not there when windows are captured without their dialogs", picture.Of(Blue) == 0 && picture.Of(Green) == 0 && picture.Place == $"100,100 {W}x{H}", picture.Seen);
            XUnmapWindow(D, cover);
            XSync(D, 0);
            picture = new Picture(window, dialogs: false);
            Say("nor when nothing else is over the window, but its menu is", picture.Of(Blue) == 0 && picture.Of(Yellow) == 60 * 40 && picture.Of(Red) == All - 60 * 40, picture.Seen);
            XDestroyWindow(D, dialog);
            XDestroyWindow(D, pop);
            XMoveResizeWindow(D, window, -100, 100, W, H);
            XSync(D, 0);
            picture = new Picture(window);
            Say("past the edge of the screen a picture is whole too", picture.Of(Red) == All, picture.Seen);
            XMoveResizeWindow(D, window, 100, 100, W, H);
            XMapRaised(D, cover);
            XSync(D, 0);
        }

        // Minimized: off the screen, and its last picture stays.
        XUnmapWindow(D, cover);
        XSync(D, 0);
        Say("uncovered", video.Until(() => video.Of(Red) == All), video.Seen);
        XUnmapWindow(D, window);
        XSync(D, 0);
        Say("minimized, it is nowhere", video.Until(() => video.Place == null), video.Seen);
        Thread.Sleep(1200);
        Say("and keeps its last picture", video.Grab() && video.Of(Red) == All, video.Seen);
        XSetWindowBackground(D, window, Yellow);
        XMapRaised(D, window);
        XClearWindow(D, window);
        XSync(D, 0);
        Say("restored, it is live again", video.Until(() => video.Of(Yellow) == All), video.Seen);

        // A window that draws its own frame and shadow, in the container a window manager puts it into.
        nuint holder = Window(Green, 700, 500, 240, 140, Mine, popup: true);
        nuint own = XCreateSimpleWindow(D, holder, 0, 0, 240, 140, 0, 0, Blue);
        XChangeProperty(D, own, XInternAtom(D, "_GTK_FRAME_EXTENTS", 0), 6, 32, 0, new[] { 20L, 20L, 15L, 25L }.SelectMany(BitConverter.GetBytes).ToArray(), 4);
        XMapRaised(D, own);
        XSync(D, 0);
        var shadowed = new Recording(own, 200, 100);
        Say("a window's own shadow is not part of it", shadowed.Until(() => shadowed.Place == "720,515 200x100" && shadowed.Of(Blue) == 200 * 100), shadowed.Seen);
        XMoveResizeWindow(D, own, 0, 0, 240, 100);
        XSync(D, 0);
        Say("but a frame around it is", shadowed.Until(() => shadowed.Place == "700,500 240x140"), shadowed.Seen);
        shadowed.Stop();

        // The border some window managers leave around the frame to grab it by is empty.
        XMoveResizeWindow(D, own, 20, 30, 200, 100);
        XDeleteProperty(D, own, XInternAtom(D, "_GTK_FRAME_EXTENTS", 0));
        XChangeProperty(D, own, XInternAtom(D, "_NET_FRAME_EXTENTS", 0), 6, 32, 0, new[] { 5L, 5L, 20L, 5L }.SelectMany(BitConverter.GetBytes).ToArray(), 4);
        XSync(D, 0);
        Say("an empty border around the frame is not part of it", Start(own) == "715,510 210x125", Start(own));
        Say("a dialog past the frame keeps its side", Start(own, 650) == "650,510 275x125", Start(own, 650));
        var framed = new Recording(own, 210, 125);
        Say("nor of the video", framed.Until(() => framed.Place == "715,510 210x125" && framed.Of(Blue) == 200 * 100 && framed.Of(Green) == 210 * 125 - 200 * 100), framed.Seen);
        framed.Stop();
        // KWin paints its title bars on the screen itself and leaves the window's own picture of them black.
        nuint kwin = XCreateSimpleWindow(D, _root, -20, -20, 1, 1, 0, 0, 0);
        byte[] title = "KWin"u8.ToArray();
        XChangeProperty(D, kwin, XInternAtom(D, "_NET_WM_NAME", 0), XInternAtom(D, "UTF8_STRING", 0), 8, 0, title, title.Length);
        XChangeProperty(D, _root, XInternAtom(D, "_NET_SUPPORTING_WM_CHECK", 0), 33, 32, 0, BitConverter.GetBytes((long)kwin), 1);
        XSync(D, 0);
        string inside = compositor ? "720,530 200x100" : "715,510 210x125";
        Say(compositor ? "under KWin the title bar stays out" : "without a compositor KWin's title bar is on the screen", Start(own) == inside, Start(own));
        var under = compositor ? new Recording(own, 200, 100) : new Recording(own, 210, 125);
        Say("and the video is the same", under.Until(() => under.Place == inside && under.Of(Blue) == 200 * 100), under.Seen);
        under.Stop();
        if (compositor)
        {
            // As a window manager has it: a frame that isn't a menu, around a window that says it is shown.
            var frame = new Attributes();
            XChangeWindowAttributes(D, holder, 1 << 9, ref frame);
            XChangeProperty(D, own, XInternAtom(D, "WM_STATE", 0), XInternAtom(D, "WM_STATE", 0), 32, 0, new[] { 1L, 0L }.SelectMany(BitConverter.GetBytes).ToArray(), 2);
            nuint low = Window(Yellow, 760, 560, 40, 40, Other), high = Window(Yellow, 730, 505, 40, 40, Other);
            XUnmapWindow(D, high);
            XSync(D, 0);
            picture = new Picture(own);
            Say("a picture has KWin's title bar from the screen", picture.Place == "715,510 210x125" && picture.Of(Yellow) == 0 && picture.Of(Blue) == Whole, picture.Seen);
            XMapRaised(D, high);
            XSync(D, 0);
            picture = new Picture(own);
            Say("and goes without it while something covers that", picture.Place == "720,530 200x100" && picture.Of(Yellow) == 0 && picture.Of(Blue) == Whole, picture.Seen);
            XDestroyWindow(D, low);
            XDestroyWindow(D, high);
        }
        XDeleteProperty(D, _root, XInternAtom(D, "_NET_SUPPORTING_WM_CHECK", 0));
        XDestroyWindow(D, holder);

        XWarpPointer(D, 0, _root, 0, 0, 0, 0, 220, 180);
        XSync(D, 0);
        var pointed = new Recording(window, W, H, cursor: true);
        Say("the pointer is in it when it is asked for", pointed.Until(() => pointed.Of(Yellow) is > 0 and < All), pointed.Seen);
        Thread.Sleep(200);
        Say("and not otherwise", video.Grab() && video.Of(Yellow) == All, video.Seen);
        pointed.Stop();

        XDestroyWindow(D, window);
        XSync(D, 0);
        string ended = "it went on";
        try { video.Until(() => false); }
        catch (Exception e) { ended = e.GetType().Name; }
        Say("closed, the recording ends", ended == "WindowClosedException", ended);
        video.Stop();

        // A window in a scene. A scene knows it by its program, so there has to be one.
        using var program = System.Diagnostics.Process.Start("sleep", "120");
        XWarpPointer(D, 0, _root, 0, 0, 0, 0, 1, 1);
        nuint shown = Window(Red, 100, 100, W, H, program.Id);
        byte[] name = "In a scene"u8.ToArray();
        XChangeProperty(D, shown, XInternAtom(D, "WM_NAME", 0), 31, 8, 0, name, name.Length);
        XMoveResizeWindow(D, cover, 150, 120, 400, 300);
        XMapRaised(D, cover);
        XSync(D, 0);
        var scene = new InScene(shown);
        if (compositor) Say("the window over it stays out of a scene", scene.Until(() => scene.Of(Red) == All), scene.Seen);
        else Say("without a compositor it is in the scene too", scene.Until(() => scene.Of(Red) == All - 250 * 180 && scene.Of(Green) == 250 * 180), scene.Seen);
        XUnmapWindow(D, cover);
        XMoveResizeWindow(D, shown, -100, 40, W, H);
        XSync(D, 0);
        Say("past the edge of the screen a scene keeps its size", scene.Until(() => scene.Size == $"{W}x{H}" && scene.Of(Red) == (compositor ? All : All - 100 * H)), scene.Seen);
        XMoveResizeWindow(D, shown, 100, 100, W, H);
        XWarpPointer(D, 0, _root, 0, 0, 0, 0, 220, 180);
        XSync(D, 0);
        Say("the pointer is in a scene, as on Windows", scene.Until(() => scene.Size == $"{W}x{H}" && scene.Of(Red) is > All - 2000 and < All), scene.Seen);
        XWarpPointer(D, 0, _root, 0, 0, 0, 0, 1, 1);
        XUnmapWindow(D, shown);
        XSync(D, 0);
        Say("minimized, the scene says that it is missing", scene.Until(() => scene.State == "Failed, Missing"), scene.Seen);
        XMapRaised(D, shown);
        XSync(D, 0);
        Say("restored, it is back in the scene", scene.Until(() => scene.Of(Red) == All), scene.Seen);
        XDestroyWindow(D, shown);
        XSync(D, 0);
        Say("closed, it is missing for good", scene.Until(() => scene.State == "Failed, Missing"), scene.Seen);
        scene.Stop();
        program.Kill();
        Directory.Delete(settings, true);
        Console.WriteLine(_failed == 0 ? "PASS all" : $"FAIL {_failed}");
        return _failed == 0 ? 0 : 1;
    }
}
