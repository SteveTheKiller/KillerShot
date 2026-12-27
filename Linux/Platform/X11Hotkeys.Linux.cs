using System.Runtime.InteropServices;
using KillerShot.Services;

namespace KillerShot.Capture;

/// <summary>
/// The capture shortcuts on an X11 desktop, Print Screen included: each key is grabbed on the root
/// window, so the server hands it to KillerShot whichever window has the focus, as RegisterHotKey
/// does on Windows. The grabs and their events live on one thread with its own connection. A key
/// another program already grabbed (a desktop's own screenshot tool, say) is reported back as taken.
/// </summary>
internal sealed unsafe class X11Hotkeys : IDisposable
{
    private const string Lib = "libX11.so.6", LibC = "libc";
    private const int KeyPress = 2, KeyRelease = 3, GrabModeAsync = 1, BadAccess = 10;
    private const uint ShiftMask = 1, LockMask = 2, ControlMask = 4, Mod1Mask = 8, Mod2Mask = 16, Mod4Mask = 64;
    private const uint Relevant = ShiftMask | ControlMask | Mod1Mask | Mod4Mask;

    [DllImport(Lib)] private static extern IntPtr XOpenDisplay(IntPtr name);
    [DllImport(Lib)] private static extern int XCloseDisplay(IntPtr d);
    [DllImport(Lib)] private static extern nuint XDefaultRootWindow(IntPtr d);
    [DllImport(Lib)] private static extern byte XKeysymToKeycode(IntPtr d, nuint keysym);
    [DllImport(Lib)] private static extern int XGrabKey(IntPtr d, int keycode, uint modifiers, nuint window, int ownerEvents, int pointerMode, int keyboardMode);
    [DllImport(Lib)] private static extern int XUngrabKey(IntPtr d, int keycode, uint modifiers, nuint window);
    [DllImport(Lib)] private static extern int XSync(IntPtr d, int discard);
    [DllImport(Lib)] private static extern int XPending(IntPtr d);
    [DllImport(Lib)] private static extern int XNextEvent(IntPtr d, byte* xevent);
    [DllImport(Lib)] private static extern int XConnectionNumber(IntPtr d);
    [DllImport(Lib)] private static extern IntPtr XSetErrorHandler(IntPtr handler);
    [DllImport(LibC, SetLastError = true)] private static extern int poll(PollFd* fds, nuint count, int timeout);

    [StructLayout(LayoutKind.Sequential)]
    private struct PollFd { public int Fd; public short Events, Revents; }

    private static volatile int _lastError;

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static int RecordError(IntPtr display, IntPtr error)
    {
        _lastError = *((byte*)error + 32);   // XErrorEvent.error_code
        return 0;
    }

    private readonly Thread _thread;
    private volatile bool _stop;
    private readonly TaskCompletionSource<IReadOnlyList<int>> _taken = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Grabs every shortcut and returns once the server has answered, with the ones it refused.</summary>
    public X11Hotkeys(IReadOnlyDictionary<ShortcutAction, Shortcut> shortcuts, Action<ShortcutAction> pressed, out IReadOnlyList<ShortcutAction> taken)
        : this(shortcuts.ToDictionary(s => (int)s.Key, s => s.Value), id => pressed((ShortcutAction)id), out var refused)
        => taken = [.. refused.Select(id => (ShortcutAction)id)];

    /// <summary>Keys of the caller's own, by number: a scrolling capture's Enter and Esc.</summary>
    public X11Hotkeys(IReadOnlyDictionary<int, Shortcut> keys, Action<int> pressed, out IReadOnlyList<int> taken)
    {
        _thread = new Thread(() => Run(keys, pressed)) { IsBackground = true, Name = "X11 shortcuts" };
        _thread.Start();
        taken = _taken.Task.Wait(TimeSpan.FromSeconds(5)) ? _taken.Task.Result : [.. keys.Keys];
    }

    private void Run(IReadOnlyDictionary<int, Shortcut> shortcuts, Action<int> pressed)
    {
        IntPtr d = XOpenDisplay(IntPtr.Zero);
        if (d == IntPtr.Zero) { _taken.TrySetResult([.. shortcuts.Keys]); return; }
        nuint root = XDefaultRootWindow(d);
        var grabbed = new Dictionary<(int Code, uint Mods), int>();
        var taken = new List<int>();
        // Num Lock and Caps Lock are modifiers to X, so each shortcut is grabbed with them on and off.
        uint[] locks = [0, LockMask, Mod2Mask, LockMask | Mod2Mask];
        lock (X11.HandlerGate)
        {
            IntPtr previous = XSetErrorHandler((IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int>)&RecordError);
            foreach (var (action, sc) in shortcuts)
            {
                int code = XKeysymToKeycode(d, Keysym(sc.Key));
                uint mods = Modifiers(sc.Modifiers);
                if (code == 0) { taken.Add(action); continue; }
                _lastError = 0;
                foreach (uint extra in locks) XGrabKey(d, code, mods | extra, root, 0, GrabModeAsync, GrabModeAsync);
                XSync(d, 0);
                if (_lastError == BadAccess)
                {
                    foreach (uint extra in locks) XUngrabKey(d, code, mods | extra, root);
                    taken.Add(action);
                }
                else grabbed[(code, mods)] = action;
            }
            XSync(d, 0);
            XSetErrorHandler(previous);
        }
        _taken.TrySetResult(taken);

        var fd = new PollFd { Fd = XConnectionNumber(d), Events = 1 };
        var xevent = stackalloc byte[192];
        var held = new HashSet<int>();
        while (!_stop)
        {
            while (!_stop && XPending(d) > 0)
            {
                XNextEvent(d, xevent);
                int type = *(int*)xevent;
                int code = (int)*(uint*)(xevent + 84);
                uint state = *(uint*)(xevent + 80) & Relevant;
                if (type == KeyRelease) held.Remove(code);
                // A held key repeats as more presses; only the first one counts, as MOD_NOREPEAT does.
                else if (type == KeyPress && held.Add(code) && grabbed.TryGetValue((code, state), out var action)) pressed(action);
            }
            poll(&fd, 1, 200);
        }
        foreach (var (code, mods) in grabbed.Keys)
            foreach (uint extra in locks) XUngrabKey(d, code, mods | extra, root);
        XSync(d, 0);
        XCloseDisplay(d);
    }

    /// <summary>The X keysym for a Windows virtual key Shortcut understands: Print Screen, Pause, Enter, Esc, A to Z, 0 to 9, F1 to F24.</summary>
    private static nuint Keysym(uint vk) => vk switch
    {
        0x2C => 0xFF61,                              // XK_Print
        Shortcut.VkPause => 0xFF13,                  // XK_Pause
        0x0D => 0xFF0D,                              // XK_Return
        0x1B => 0xFF1B,                              // XK_Escape
        >= 'A' and <= 'Z' => vk + ('a' - 'A'),       // XK_a..XK_z
        >= '0' and <= '9' => vk,                     // XK_0..XK_9
        >= 0x70 and <= 0x87 => 0xFFBE + (vk - 0x70), // XK_F1..XK_F24
        _ => 0,
    };

    private static uint Modifiers(uint windows) =>
        ((windows & 0x0001) != 0 ? Mod1Mask : 0) | ((windows & 0x0002) != 0 ? ControlMask : 0)
        | ((windows & 0x0004) != 0 ? ShiftMask : 0) | ((windows & 0x0008) != 0 ? Mod4Mask : 0);

    public void Dispose()
    {
        _stop = true;
        _thread.Join(TimeSpan.FromSeconds(1));
    }
}
