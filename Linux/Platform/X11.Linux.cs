using System.Runtime.InteropServices;
using System.Text;
using KillerShot.Native;

namespace KillerShot.Capture;

/// <summary>Which kind of desktop the person is on. A Wayland session captures through the desktop
/// portal even when KillerShot itself runs under XWayland, because the XWayland root holds only the
/// X11 programs and none of the Wayland ones.</summary>
internal static class DesktopSession
{
    public static bool IsWayland { get; } =
        Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 }
        || string.Equals(Environment.GetEnvironmentVariable("XDG_SESSION_TYPE"), "wayland", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Screen capture on an X11 desktop, straight from the X server: the root window's pixels, the
/// monitors from RandR, the pointer from XFixes, and the top-level windows from the server's own
/// stacking order. Every call opens its own connection, never the one Avalonia draws through, and
/// swaps in an error handler that ignores errors for its duration, since a window can close between
/// listing it and reading it and Xlib's default handler would end the process for that.
/// </summary>
internal static unsafe class X11
{
    private const string Lib = "libX11.so.6", Randr = "libXrandr.so.2", Fixes = "libXfixes.so.3";
    private const int ZPixmap = 2, IsViewable = 2;

    [DllImport(Lib)] private static extern IntPtr XOpenDisplay(IntPtr name);
    [DllImport(Lib)] private static extern int XCloseDisplay(IntPtr d);
    [DllImport(Lib)] private static extern nuint XDefaultRootWindow(IntPtr d);
    [DllImport(Lib)] private static extern int XDefaultScreen(IntPtr d);
    [DllImport(Lib)] private static extern IntPtr XGetImage(IntPtr d, nuint drawable, int x, int y, uint w, uint h, nuint planes, int format);
    [DllImport(Lib)] private static extern int XGetWindowAttributes(IntPtr d, nuint w, out WindowAttributes a);
    [DllImport(Lib)] private static extern int XQueryTree(IntPtr d, nuint w, out nuint root, out nuint parent, out IntPtr children, out uint count);
    [DllImport(Lib)] private static extern int XFree(IntPtr p);
    [DllImport(Lib)] private static extern nuint XInternAtom(IntPtr d, string name, int onlyIfExists);
    [DllImport(Lib)] private static extern nuint XGetSelectionOwner(IntPtr d, nuint selection);
    [DllImport(Lib)] private static extern int XGetWindowProperty(IntPtr d, nuint w, nuint property, nint offset, nint length, int delete, nuint type,
        out nuint actualType, out int actualFormat, out nuint items, out nuint bytesAfter, out IntPtr data);
    [DllImport(Lib)] private static extern int XTranslateCoordinates(IntPtr d, nuint src, nuint dst, int x, int y, out int dx, out int dy, out nuint child);
    [DllImport(Lib)] private static extern int XQueryPointer(IntPtr d, nuint w, out nuint root, out nuint child, out int rootX, out int rootY, out int x, out int y, out uint mask);
    [DllImport(Lib)] private static extern int XGetTransientForHint(IntPtr d, nuint w, out nuint owner);
    [DllImport(Lib)] private static extern IntPtr XSetErrorHandler(IntPtr handler);
    [DllImport(Randr)] private static extern IntPtr XRRGetMonitors(IntPtr d, nuint w, int active, out int count);
    [DllImport(Randr)] private static extern void XRRFreeMonitors(IntPtr monitors);
    [DllImport(Lib)] private static extern IntPtr XGetAtomName(IntPtr d, nuint atom);
    [DllImport(Fixes)] private static extern IntPtr XFixesGetCursorImage(IntPtr d);

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowAttributes
    {
        public int X, Y, Width, Height, BorderWidth, Depth;
        public IntPtr Visual;
        public nuint Root;
        public int Class, BitGravity, WinGravity, BackingStore;
        public nuint BackingPlanes, BackingPixel;
        public int SaveUnder;
        public nuint Colormap;
        public int MapInstalled, MapState;
        public nint AllEventMasks, YourEventMask, DoNotPropagateMask;
        public int OverrideRedirect;
        public IntPtr Screen;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static int IgnoreErrors(IntPtr display, IntPtr error) => 0;

    /// <summary>Xlib's error handler is one per process; whoever swaps it in holds this until it is put back.</summary>
    internal static readonly object HandlerGate = new();

    /// <summary>The window in front, from the window manager's _NET_ACTIVE_WINDOW, or zero.</summary>
    public static IntPtr ActiveWindow()
    {
        try
        {
            using var c = new Connection();
            return Cardinals(c.Display, c.Root, XInternAtom(c.Display, "_NET_ACTIVE_WINDOW", 1), 1) is [var w, ..] ? (IntPtr)w : IntPtr.Zero;
        }
        catch (InvalidOperationException) { return IntPtr.Zero; }
    }

    /// <summary>The window that answers for the clipboard now, or zero when nothing is copied.</summary>
    public static IntPtr ClipboardOwner()
    {
        try
        {
            using var c = new Connection();
            return (IntPtr)XGetSelectionOwner(c.Display, XInternAtom(c.Display, "CLIPBOARD", 0));
        }
        catch (InvalidOperationException) { return IntPtr.Zero; }
    }

    /// <summary>One connection with errors ignored, closed and the previous handler put back on dispose.</summary>
    private readonly ref struct Connection
    {
        public readonly IntPtr Display;
        public readonly nuint Root;
        private readonly IntPtr _previous;

        public Connection()
        {
            Display = XOpenDisplay(IntPtr.Zero);
            if (Display == IntPtr.Zero) throw new InvalidOperationException("KillerShot could not reach the X display" + (Environment.GetEnvironmentVariable("DISPLAY") is { Length: > 0 } name ? " " + name : "") + ".");
            Monitor.Enter(HandlerGate);
            _previous = XSetErrorHandler((IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int>)&IgnoreErrors);
            Root = XDefaultRootWindow(Display);
        }

        public void Dispose()
        {
            XCloseDisplay(Display);
            XSetErrorHandler(_previous);
            Monitor.Exit(HandlerGate);
        }
    }

    /// <summary>The whole X screen as BGRA rows, opaque, with the pointer drawn in when asked.</summary>
    public static (Win32.RECT Bounds, byte[] Pixels) GrabScreen(bool includeCursor)
    {
        using var c = new Connection();
        if (XGetWindowAttributes(c.Display, c.Root, out var root) == 0) throw new InvalidOperationException("The X server did not describe its screen.");
        var bounds = new Win32.RECT(0, 0, root.Width, root.Height);
        var pixels = Grab(c.Display, c.Root, bounds);
        if (includeCursor) DrawCursor(c.Display, pixels, bounds);
        return (bounds, pixels);
    }

    /// <summary>A rectangle of the X screen as BGRA rows into <paramref name="bgra"/>, for recording.
    /// False when the server refused the read, which happens while the screen is being resized.</summary>
    public static bool GrabInto(Win32.RECT rect, bool includeCursor, byte[] bgra)
    {
        using var c = new Connection();
        byte[] pixels;
        try { pixels = Grab(c.Display, c.Root, rect); }
        catch (InvalidOperationException) { return false; }
        if (includeCursor) DrawCursor(c.Display, pixels, rect);
        Buffer.BlockCopy(pixels, 0, bgra, 0, Math.Min(pixels.Length, bgra.Length));
        return true;
    }

    internal enum WindowRead { Read, NotNow, Gone }

    /// <summary>Whether a compositor runs, which keeps a whole picture of every window, covered or not.</summary>
    public static bool KeepsPictures
    {
        get
        {
            using var c = new Connection();
            return Composited(c);
        }
    }

    private static bool Composited(Connection c) =>
        XGetSelectionOwner(c.Display, XInternAtom(c.Display, "_NET_WM_CM_S" + XDefaultScreen(c.Display), 0)) != 0;

    /// <summary>
    /// A program's window with its frame. With a compositor, which every current desktop runs, the
    /// server keeps the picture of each window whole, so it is read from the window itself: whatever
    /// covers it stays out, and so does the edge of the screen. Without one only what shows on the
    /// screen exists, so the window's place is cut from there.
    /// </summary>
    /// <param name="place">Where the window is on the screen, or null while it is minimized or hidden.</param>
    /// <param name="picture">Makes room for a picture of this width and height.</param>
    public static WindowRead GrabWindow(IntPtr window, bool includeCursor, out Win32.RECT? place, Func<int, int, byte[]> picture)
    {
        using var c = new Connection();
        place = null;
        nuint client = (nuint)window;
        if (XGetWindowAttributes(c.Display, client, out var a) == 0) return WindowRead.Gone;
        // Some window managers keep a minimized window mapped, and it says so itself. 3 is IconicState.
        if (a.MapState != IsViewable || Cardinals(c.Display, client, XInternAtom(c.Display, "WM_STATE", 1), 1) is [3]) return WindowRead.NotNow;
        bool composited = Composited(c);
        if (Shown(c, client, a, composited, out nuint frame, out var f) is not { } bounds) return WindowRead.NotNow;
        place = bounds;

        byte[] pixels;
        try
        {
            if (composited)
            {
                // A window that draws its own frame can have clear corners, and so can a menu.
                bool clear = a.Width == f.Width && a.Height == f.Height;
                // From the window's own corner, which is inside its border.
                int x = bounds.Left - f.X - f.BorderWidth, y = bounds.Top - f.Y - f.BorderWidth;
                pixels = Grab(c.Display, frame, new Win32.RECT(x, y, x + bounds.Width, y + bounds.Height), keepAlpha: clear);
            }
            else
            {
                if (XGetWindowAttributes(c.Display, c.Root, out var screen) == 0) return WindowRead.NotNow;
                var seen = Win32.RECT.Intersect(bounds, new Win32.RECT(0, 0, screen.Width, screen.Height));
                pixels = new byte[bounds.Width * bounds.Height * 4];
                if (!seen.IsEmpty)
                {
                    var part = Grab(c.Display, c.Root, seen);
                    for (int row = 0; row < seen.Height; row++)
                        Buffer.BlockCopy(part, row * seen.Width * 4, pixels, ((seen.Top - bounds.Top + row) * bounds.Width + seen.Left - bounds.Left) * 4, seen.Width * 4);
                }
            }
        }
        // The window changed its size or went away between the two questions.
        catch (InvalidOperationException) { return WindowRead.NotNow; }
        if (includeCursor) DrawCursor(c.Display, pixels, bounds);
        Buffer.BlockCopy(pixels, 0, picture(bounds.Width, bounds.Height), 0, pixels.Length);
        return WindowRead.Read;
    }

    /// <summary>What <see cref="GrabWindow"/> reads of a window, or null while it is minimized or hidden.</summary>
    public static Win32.RECT? ShownFrame(IntPtr window)
    {
        using var c = new Connection();
        return XGetWindowAttributes(c.Display, (nuint)window, out var a) != 0 && a.MapState == IsViewable ? Shown(c, (nuint)window, a, Composited(c), out _, out _) : null;
    }

    /// <summary>
    /// The window with the frame a window manager put around it, as far as there is something to see.
    /// Some keep an empty border around the frame to grab it by, which _NET_FRAME_EXTENTS leaves out.
    /// KWin with its compositor paints the title bar straight onto the screen and leaves it black in the
    /// frame's own picture, so there the window goes without.
    /// </summary>
    private static Win32.RECT? Shown(Connection c, nuint client, in WindowAttributes a, bool composited, out nuint frame, out WindowAttributes f)
    {
        (frame, f) = (client, a);
        for (int i = 0; i < 16; i++)
        {
            if (XQueryTree(c.Display, frame, out nuint root, out nuint parent, out IntPtr children, out _) == 0) return null;
            if (children != IntPtr.Zero) XFree(children);
            if (parent == root || parent == 0) break;
            frame = parent;
        }
        if (XGetWindowAttributes(c.Display, frame, out f) == 0 || f.MapState != IsViewable) return null;
        var bounds = new Win32.RECT(f.X, f.Y, f.X + f.Width + 2 * f.BorderWidth, f.Y + f.Height + 2 * f.BorderWidth);
        if (a.Width == f.Width && a.Height == f.Height)
            bounds = WithoutShadow(c.Display, client, XInternAtom(c.Display, "_GTK_FRAME_EXTENTS", 1), bounds);
        else
            bounds = WithoutBorder(c, client, a, composited && ManagedByKWin(c) ? [0, 0, 0, 0] : Cardinals(c.Display, client, XInternAtom(c.Display, "_NET_FRAME_EXTENTS", 1), 4), bounds);
        return bounds.IsEmpty ? null : bounds;
    }

    /// <summary>The window with these sides around it, as far as its frame reaches.</summary>
    private static Win32.RECT WithoutBorder(Connection c, nuint client, in WindowAttributes a, nuint[]? sides, Win32.RECT frame) =>
        sides is [var l, var r, var t, var b] && XTranslateCoordinates(c.Display, client, c.Root, 0, 0, out int x, out int y, out _) != 0
            ? Win32.RECT.Intersect(frame, new Win32.RECT(x - (int)l, y - (int)t, x + a.Width + (int)r, y + a.Height + (int)b)) : frame;

    /// <summary>The window manager says its name on a window that the root window names.</summary>
    private static bool ManagedByKWin(Connection c) =>
        Cardinals(c.Display, c.Root, XInternAtom(c.Display, "_NET_SUPPORTING_WM_CHECK", 1), 1) is [var manager]
            && Text(c.Display, manager, XInternAtom(c.Display, "_NET_WM_NAME", 1)) == "KWin";

    /// <summary>A window that draws its own frame draws its shadow inside its own window too, and says how
    /// wide with _GTK_FRAME_EXTENTS; the window is the rest. Some window managers put it into a container,
    /// which is as large as the window. A larger one is a frame around it.</summary>
    private static Win32.RECT WithoutShadow(IntPtr d, nuint window, nuint extents, Win32.RECT bounds) =>
        Cardinals(d, window, extents, 4) is [var l, var r, var t, var b]
            && XGetWindowAttributes(d, window, out var a) != 0 && a.Width + 2 * a.BorderWidth == bounds.Width && a.Height + 2 * a.BorderWidth == bounds.Height
            ? new Win32.RECT(bounds.Left + (int)l, bounds.Top + (int)t, bounds.Right - (int)r, bounds.Bottom - (int)b) : bounds;

    private static byte[] Grab(IntPtr display, nuint root, Win32.RECT r, bool keepAlpha = false)
    {
        IntPtr image = XGetImage(display, root, r.Left, r.Top, (uint)r.Width, (uint)r.Height, nuint.MaxValue, ZPixmap);
        if (image == IntPtr.Zero) throw new InvalidOperationException("The X server did not return the screen's pixels.");
        try
        {
            byte* p = (byte*)image;
            int width = *(int*)p, height = *(int*)(p + 4);
            byte* data = *(byte**)(p + 16);
            int byteOrder = *(int*)(p + 24), depth = *(int*)(p + 40), stride = *(int*)(p + 44), bpp = *(int*)(p + 48);
            nuint red = *(nuint*)(p + 56), green = *(nuint*)(p + 64), blue = *(nuint*)(p + 72);
            var dst = new byte[width * height * 4];
            if (bpp == 32 && byteOrder == 0 && red == 0xFF0000 && green == 0xFF00 && blue == 0xFF)
            {
                // The usual 24-bit TrueColor screen: already BGRX in memory, the X byte left undefined.
                for (int y = 0; y < height; y++)
                {
                    Marshal.Copy((IntPtr)(data + (long)y * stride), dst, y * width * 4, width * 4);
                    if (keepAlpha && depth == 32) continue;
                    for (int i = y * width * 4 + 3; i < (y + 1) * width * 4; i += 4) dst[i] = 0xFF;
                }
            }
            else if (bpp is 32 or 24 or 16)
                Convert(data, stride, bpp, byteOrder, red, green, blue, width, height, dst);
            else throw new InvalidOperationException($"KillerShot cannot read a {bpp}-bit X screen.");
            return dst;
        }
        finally
        {
            // XDestroyImage is a macro over the image's own destroy function, at the head of its function table.
            ((delegate* unmanaged[Cdecl]<IntPtr, int>)*(IntPtr*)((byte*)image + 96))(image);
        }
    }

    /// <summary>Any other TrueColor layout, one pixel at a time through its channel masks.</summary>
    private static void Convert(byte* data, int stride, int bpp, int byteOrder, nuint red, nuint green, nuint blue, int width, int height, byte[] dst)
    {
        int bytes = bpp / 8;
        static (int Shift, int Bits) Mask(nuint m)
        {
            if (m == 0) return (0, 0);
            int shift = System.Numerics.BitOperations.TrailingZeroCount(m);
            return (shift, System.Numerics.BitOperations.PopCount(m));
        }
        var (rs, rb) = Mask(red); var (gs, gb) = Mask(green); var (bs, bb) = Mask(blue);
        static byte Scale(ulong v, int bits) => bits == 0 ? (byte)0 : (byte)(v * 255 / ((1UL << bits) - 1));
        for (int y = 0; y < height; y++)
        {
            byte* row = data + (long)y * stride;
            for (int x = 0; x < width; x++)
            {
                ulong v = 0;
                for (int b = 0; b < bytes; b++)
                    v |= (ulong)row[x * bytes + b] << (byteOrder == 0 ? b * 8 : (bytes - 1 - b) * 8);
                int o = (y * width + x) * 4;
                dst[o] = Scale((v & blue) >> bs, bb);
                dst[o + 1] = Scale((v & green) >> gs, gb);
                dst[o + 2] = Scale((v & red) >> rs, rb);
                dst[o + 3] = 0xFF;
            }
        }
    }

    /// <summary>Blends the pointer's premultiplied ARGB image into the picture at its hotspot.</summary>
    private static void DrawCursor(IntPtr display, byte[] bgra, Win32.RECT area)
    {
        IntPtr cursor;
        try { cursor = XFixesGetCursorImage(display); }
        catch (DllNotFoundException) { return; }
        if (cursor == IntPtr.Zero) return;
        try
        {
            byte* c = (byte*)cursor;
            int x = *(short*)c, y = *(short*)(c + 2);
            int w = *(ushort*)(c + 4), h = *(ushort*)(c + 6), hotX = *(ushort*)(c + 8), hotY = *(ushort*)(c + 10);
            nuint* argb = *(nuint**)(c + 24);
            int left = x - hotX - area.Left, top = y - hotY - area.Top;
            for (int cy = 0; cy < h; cy++)
            {
                int py = top + cy;
                if (py < 0 || py >= area.Height) continue;
                for (int cx = 0; cx < w; cx++)
                {
                    int px = left + cx;
                    if (px < 0 || px >= area.Width) continue;
                    uint s = (uint)argb[cy * w + cx];
                    uint a = s >> 24;
                    if (a == 0) continue;
                    int o = (py * area.Width + px) * 4;
                    bgra[o] = (byte)((s & 0xFF) + bgra[o] * (255 - a) / 255);
                    bgra[o + 1] = (byte)(((s >> 8) & 0xFF) + bgra[o + 1] * (255 - a) / 255);
                    bgra[o + 2] = (byte)(((s >> 16) & 0xFF) + bgra[o + 2] * (255 - a) / 255);
                }
            }
        }
        finally { XFree(cursor); }
    }

    /// <summary>The monitors RandR reports, in desktop pixels. A server without RandR is one monitor.</summary>
    public static IReadOnlyList<MonitorBounds> Monitors()
    {
        using var c = new Connection();
        var list = new List<MonitorBounds>();
        try
        {
            IntPtr monitors = XRRGetMonitors(c.Display, c.Root, 1, out int count);
            if (monitors != IntPtr.Zero)
            {
                for (int i = 0; i < count; i++)
                {
                    byte* m = (byte*)monitors + i * 56;
                    int primary = *(int*)(m + 8), x = *(int*)(m + 20), y = *(int*)(m + 24), w = *(int*)(m + 28), h = *(int*)(m + 32);
                    list.Add(new MonitorBounds((IntPtr)(i + 1), new Win32.RECT(x, y, x + w, y + h), primary != 0));
                }
                XRRFreeMonitors(monitors);
            }
        }
        catch (DllNotFoundException) { }
        if (list.Count == 0 && XGetWindowAttributes(c.Display, c.Root, out var root) != 0)
            list.Add(new MonitorBounds((IntPtr)1, new Win32.RECT(0, 0, root.Width, root.Height), true));
        if (list.Count > 0 && !list.Any(m => m.Primary)) list[0] = list[0] with { Primary = true };
        return list;
    }

    /// <summary>The RandR name of a monitor from <see cref="Monitors"/>, such as HDMI-1, which stays the
    /// same when others are plugged in or out. Empty when the server has none.</summary>
    public static string MonitorName(IntPtr handle)
    {
        try
        {
            using var c = new Connection();
            IntPtr monitors = XRRGetMonitors(c.Display, c.Root, 1, out int count);
            if (monitors == IntPtr.Zero) return "";
            try
            {
                int i = (int)handle - 1;
                if (i < 0 || i >= count) return "";
                nuint atom = *(nuint*)((byte*)monitors + i * 56);
                IntPtr name = atom == 0 ? IntPtr.Zero : XGetAtomName(c.Display, atom);
                if (name == IntPtr.Zero) return "";
                try { return Marshal.PtrToStringUTF8(name) ?? ""; }
                finally { XFree(name); }
            }
            finally { XRRFreeMonitors(monitors); }
        }
        catch (DllNotFoundException) { return ""; }
        catch (InvalidOperationException) { return ""; }
    }

    /// <summary>The program's class from WM_CLASS, such as firefox, or empty.</summary>
    public static string ClassName(IntPtr window)
    {
        try
        {
            using var c = new Connection();
            // WM_CLASS is the instance and the class, each ending in a zero byte.
            string? both = Text(c.Display, (nuint)window, XInternAtom(c.Display, "WM_CLASS", 1));
            return both?.Split('\0', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "";
        }
        catch (InvalidOperationException) { return ""; }
    }

    public static Win32.POINT? Pointer()
    {
        try
        {
            using var c = new Connection();
            return XQueryPointer(c.Display, c.Root, out _, out _, out int x, out int y, out _, out _, out _) != 0 ? new Win32.POINT { X = x, Y = y } : null;
        }
        catch (InvalidOperationException) { return null; }
    }

    /// <summary>
    /// Every mapped top-level window, topmost first. The root's children are what the server stacks:
    /// with a window manager they are its frames, each holding the program's window (the one with
    /// WM_STATE) somewhere inside; without one they are the programs' windows themselves. Menus and
    /// tooltips are override-redirect children and count as popups.
    /// </summary>
    public static IReadOnlyList<TopWindow> TopWindows()
    {
        using var c = new Connection();
        var atoms = new Atoms(c.Display);
        var list = new List<TopWindow>();
        if (XQueryTree(c.Display, c.Root, out _, out _, out IntPtr children, out uint count) == 0) return list;
        try
        {
            for (int i = (int)count - 1; i >= 0; i--)
            {
                nuint frame = ((nuint*)children)[i];
                if (XGetWindowAttributes(c.Display, frame, out var a) == 0 || a.MapState != IsViewable || a.Class != 1) continue;
                var bounds = new Win32.RECT(a.X, a.Y, a.X + a.Width + 2 * a.BorderWidth, a.Y + a.Height + 2 * a.BorderWidth);
                if (bounds.IsEmpty) continue;
                if (a.OverrideRedirect != 0)
                {
                    list.Add(new TopWindow((IntPtr)frame, Cardinal(c.Display, frame, atoms.Pid), bounds, Popup: true));
                    continue;
                }
                nuint client = ClientOf(c.Display, frame, atoms.WmState, 3);
                // No window manager sets WM_STATE when none runs; a top-level window that names its
                // program's class is that program's window then. A manager's own frames name none.
                if (client == 0 && HasProperty(c.Display, frame, atoms.WmClass)) client = frame;
                if (client == 0) continue;
                bounds = XGetWindowAttributes(c.Display, client, out var inner) == 0 || inner.Width == a.Width && inner.Height == a.Height
                    ? WithoutShadow(c.Display, client, atoms.GtkFrameExtents, bounds)
                    : WithoutBorder(c, client, inner, Cardinals(c.Display, client, atoms.FrameExtents, 4), bounds);
                if (bounds.IsEmpty) continue;
                var types = Cardinals(c.Display, client, atoms.WindowType, 32) ?? [];
                if (types.Contains(atoms.TypeDesktop)) continue;
                // A panel can lie over a window. It is no program's window to capture, so it is listed as a menu is.
                if (types.Contains(atoms.TypeDock)) { list.Add(new TopWindow((IntPtr)client, Cardinal(c.Display, client, atoms.Pid), bounds, Popup: true)); continue; }
                var owners = Owners(c.Display, client);
                bool popup = types.Any(t => atoms.PopupTypes.Contains(t));
                bool dialog = !popup && (owners.Count > 0 || types.Contains(atoms.TypeDialog));
                list.Add(new TopWindow((IntPtr)client, Cardinal(c.Display, client, atoms.Pid), bounds, popup, owners, dialog));
            }
        }
        finally { XFree(children); }
        return list;
    }

    private static bool HasProperty(IntPtr d, nuint w, nuint property)
    {
        if (property == 0 || XGetWindowProperty(d, w, property, 0, 0, 0, 0, out nuint type, out _, out _, out _, out IntPtr data) != 0) return false;
        if (data != IntPtr.Zero) XFree(data);
        return type != 0;
    }

    /// <summary>The program's window inside a frame: the frame itself or the first child down with WM_STATE.</summary>
    private static nuint ClientOf(IntPtr d, nuint w, nuint wmState, int depth)
    {
        if (HasProperty(d, w, wmState)) return w;
        if (depth == 0 || XQueryTree(d, w, out _, out _, out IntPtr children, out uint count) == 0) return 0;
        try
        {
            for (int i = (int)count - 1; i >= 0; i--)
                if (ClientOf(d, ((nuint*)children)[i], wmState, depth - 1) is var found and not 0) return found;
            return 0;
        }
        finally { if (children != IntPtr.Zero) XFree(children); }
    }

    private static IReadOnlyList<IntPtr> Owners(IntPtr d, nuint w)
    {
        var owners = new List<IntPtr>();
        for (int i = 0; i < 16 && XGetTransientForHint(d, w, out nuint owner) != 0 && owner != 0 && owner != w; i++)
            owners.Add((IntPtr)(w = owner));
        return owners;
    }

    private static uint Cardinal(IntPtr d, nuint w, nuint property) => Cardinals(d, w, property, 1) is [var v, ..] ? (uint)v : 0;

    /// <summary>A 32-bit property, which Xlib hands back as one long per item.</summary>
    private static nuint[]? Cardinals(IntPtr d, nuint w, nuint property, int max)
    {
        if (property == 0 || XGetWindowProperty(d, w, property, 0, max, 0, 0, out _, out int format, out nuint items, out _, out IntPtr data) != 0 || data == IntPtr.Zero)
            return null;
        try { return format == 32 ? new ReadOnlySpan<nuint>((void*)data, (int)items).ToArray() : null; }
        finally { XFree(data); }
    }

    public static string Title(IntPtr window)
    {
        try
        {
            using var c = new Connection();
            nuint w = (nuint)window;
            return Text(c.Display, w, XInternAtom(c.Display, "_NET_WM_NAME", 1)) ?? Text(c.Display, w, XInternAtom(c.Display, "WM_NAME", 1)) ?? "";
        }
        catch (InvalidOperationException) { return ""; }
    }

    private static string? Text(IntPtr d, nuint w, nuint property)
    {
        if (property == 0 || XGetWindowProperty(d, w, property, 0, 1024, 0, 0, out _, out int format, out nuint items, out _, out IntPtr data) != 0 || data == IntPtr.Zero)
            return null;
        try { return format == 8 && items > 0 ? Encoding.UTF8.GetString((byte*)data, (int)items) : null; }
        finally { XFree(data); }
    }

    public static uint ProcessId(IntPtr window)
    {
        try
        {
            using var c = new Connection();
            return Cardinal(c.Display, (nuint)window, XInternAtom(c.Display, "_NET_WM_PID", 1));
        }
        catch (InvalidOperationException) { return 0; }
    }

    /// <summary>A program window's frame in desktop pixels, decorations included, from the topmost-first list.</summary>
    public static Win32.RECT? FrameOf(IntPtr window)
    {
        try { return TopWindows().FirstOrDefault(t => t.Handle == window)?.Bounds; }
        catch (InvalidOperationException) { return null; }
    }

    private sealed class Atoms
    {
        public readonly nuint WmState, WmClass, Pid, WindowType, GtkFrameExtents, FrameExtents, TypeDesktop, TypeDock, TypeDialog;
        public readonly HashSet<nuint> PopupTypes;

        public Atoms(IntPtr d)
        {
            WmState = XInternAtom(d, "WM_STATE", 0);
            WmClass = XInternAtom(d, "WM_CLASS", 1);
            Pid = XInternAtom(d, "_NET_WM_PID", 1);
            WindowType = XInternAtom(d, "_NET_WM_WINDOW_TYPE", 1);
            GtkFrameExtents = XInternAtom(d, "_GTK_FRAME_EXTENTS", 1);
            FrameExtents = XInternAtom(d, "_NET_FRAME_EXTENTS", 1);
            TypeDesktop = XInternAtom(d, "_NET_WM_WINDOW_TYPE_DESKTOP", 1);
            TypeDock = XInternAtom(d, "_NET_WM_WINDOW_TYPE_DOCK", 1);
            TypeDialog = XInternAtom(d, "_NET_WM_WINDOW_TYPE_DIALOG", 1);
            PopupTypes = new[] { "MENU", "POPUP_MENU", "DROPDOWN_MENU", "TOOLTIP", "NOTIFICATION", "COMBO" }
                .Select(t => XInternAtom(d, "_NET_WM_WINDOW_TYPE_" + t, 1)).Where(a => a != 0).ToHashSet();
        }
    }
}
