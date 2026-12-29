using System.Runtime.InteropServices;
using KillerShot.Capture;
using KillerShot.Native;

namespace KillerShot.Scenes;

/// <summary>One window, live, read from its own surface so whatever covers it stays out. It follows
/// the window's size. A minimized window keeps its last picture.</summary>
/// <param name="only">For a recording: this very window and never another one like it, with the shadow it
/// draws for itself.</param>
internal sealed unsafe class WindowFeed(string target, IntPtr only = default, bool cursor = true) : SceneFeed
{
    [StructLayout(LayoutKind.Sequential)]
    private struct TextureDescription
    {
        public uint Width, Height, MipLevels, ArraySize;
        public int Format;
        public uint SampleCount, SampleQuality;
        public int Usage;
        public uint BindFlags, CpuAccess, Misc;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Mapped { public IntPtr Data; public uint RowPitch, DepthPitch; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Box { public uint Left, Top, Front, Right, Bottom, Back; }

    private const int Bgra8 = 87, Staging = 3, CpuRead = 0x20000, MapRead = 1;

    private IntPtr _window, _item, _pool, _session, _staging;
    private GraphicsCapture.Device? _device;
    private GraphicsCapture.SizeInt32 _poolSize;
    private int _stagingWidth, _stagingHeight;
    private long? _refitted;
    private bool _drawsShadow;

    /// <summary>How often a recording looks for menus and dialogs that opened, in milliseconds: often
    /// enough that a menu is there soon, without listing every window for each frame.</summary>
    internal const int LookEvery = 33;

    /// <summary>What a recording can show of the picked window. Windows gives all of it.</summary>
    internal static RecordedWindow Readable(RecordedWindow picked) => picked;

    /// <summary>A recorded window's frame on the desktop now, or null while it is minimized or hidden.</summary>
    internal Win32.RECT? Place
    {
        get
        {
            if (!Win32.IsWindowVisible(only) || Win32.IsIconic(only)) return null;
            // Some programs hide a popup by making it fully clear. Its own picture is still the solid one.
            if (Win32.GetLayeredWindowAttributes(only, out _, out byte opacity, out uint set) && (set & Win32.LWA_ALPHA) != 0 && opacity == 0) return null;
            return WindowCapture.FrameBounds(only);
        }
    }

    /// <summary>One thread runs both windows, as it does a window and its menus. The taskbar shares only
    /// its process with the File Explorer windows.</summary>
    internal static bool RunTogether(IntPtr a, IntPtr b) => Win32.GetWindowThreadProcessId(a, out _) == Win32.GetWindowThreadProcessId(b, out _);

    /// <summary>The window is on another virtual desktop.</summary>
    internal static bool IsAway(IntPtr window) =>
        Win32.DwmGetWindowAttribute(window, Win32.DWMWA_CLOAKED, out int cloaked, 4) == 0 && cloaked != 0;

    internal static IReadOnlyList<WindowTarget> OpenWindows()
    {
        var list = new List<WindowTarget>();
        Win32.EnumWindows((window, _) =>
        {
            if (WindowCapture.CapturableRoot(window) == window && WindowCapture.FrameBounds(window) is { } frame && WindowBounds.Shows(frame)
                && Win32.WindowTitle(window).Length > 0 && Describe(window) is { } found) list.Add(found);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    private static WindowTarget? Describe(IntPtr window)
    {
        Win32.GetWindowThreadProcessId(window, out uint process);
        return Win32.ProcessName(window) is { } name ? new(name, Win32.ClassName(window), Win32.WindowTitle(window), window, (int)process) : null;
    }

    private static IntPtr Find(WindowTarget wanted)
    {
        var open = OpenWindows().ToList();
        // A minimized window is not in the list, but it is still the one that was picked.
        if (Win32.IsWindow((IntPtr)wanted.Handle) && Describe((IntPtr)wanted.Handle) is { } itself) open.Add(itself);
        return wanted.Find(open) is { } found ? (IntPtr)found.Handle : IntPtr.Zero;
    }

    protected override void Open()
    {
        _window = only != IntPtr.Zero ? only : WindowTarget.Parse(target) is { } wanted ? Find(wanted) : IntPtr.Zero;
        if (_window == IntPtr.Zero || !Win32.IsWindow(_window)) throw new SceneFeedException(FeedProblem.Missing);
        // Such a window is drawn whole by its program, see-through parts included. One that only has its
        // opacity or a clear color set leaves nothing useful in the fourth byte.
        _drawsShadow = only != IntPtr.Zero && (unchecked((uint)Win32.GetWindowLong(_window, Win32.GWL_EXSTYLE)) & Win32.WS_EX_LAYERED) != 0
            && !Win32.GetLayeredWindowAttributes(_window, out _, out _, out _);
        // A device of its own, because a device context belongs to one thread.
        _device = new GraphicsCapture.Device();
        GraphicsCapture.RequestBorderless(1000);
        _item = GraphicsCapture.CreateItemForWindow(_window);
        _poolSize = GraphicsCapture.ItemSize(_item);
        if (_poolSize.Width <= 0 || _poolSize.Height <= 0) _poolSize = new() { Width = 1, Height = 1 };
        StartSession();
    }

    protected override bool Read()
    {
        if (!Win32.IsWindow(_window)) throw new SceneFeedException(FeedProblem.Missing);
        IntPtr latest = IntPtr.Zero;
        try
        {
            for (IntPtr next = GraphicsCapture.TryGetNextFrame(_pool); next != IntPtr.Zero; next = GraphicsCapture.TryGetNextFrame(_pool))
            {
                GraphicsCapture.Close(ref latest);
                latest = next;
            }
            if (Win32.IsIconic(_window)) return false;
            if (latest == IntPtr.Zero)
            {
                if (_refitted is { } since && Environment.TickCount64 - since > 100) StartSession();
                return false;
            }
            var size = GraphicsCapture.FrameContentSize(latest);
            if (size.Width <= 0 || size.Height <= 0) return false;
            if (size.Width != _poolSize.Width || size.Height != _poolSize.Height)
            {
                _poolSize = size;
                Refit(ref latest);
                return false;
            }

            var inside = new Win32.RECT(0, 0, size.Width, size.Height);
            if (Win32.GetWindowRect(_window, out var outer) && WindowCapture.FrameBounds(_window) is { } frame)
                inside = WindowCapture.SurfaceFrame(outer, frame, size.Width, size.Height);
            if (inside.IsEmpty) return false;
            if (!Copy(latest, inside))
            {
                Refit(ref latest);
                return false;
            }
            _refitted = null;
            return true;
        }
        finally { GraphicsCapture.Close(ref latest); }
    }

    /// <summary>Fits the pool to the window's new size. The next picture is the right one, if the
    /// window sends another: one that has gone still does not.</summary>
    private void Refit(ref IntPtr unusable)
    {
        GraphicsCapture.Close(ref unusable);
        GraphicsCapture.RecreatePool(_pool, _device!.WinRT, 2, _poolSize);
        _refitted ??= Environment.TickCount64;
    }

    /// <summary>A new session always begins with the whole window, still or not.</summary>
    private void StartSession()
    {
        GraphicsCapture.Close(ref _session);
        GraphicsCapture.Close(ref _pool);
        _refitted = null;
        _pool = GraphicsCapture.CreateFreeThreadedPool(_device!.WinRT, 2, _poolSize);
        _session = GraphicsCapture.CreateSession(_pool, _item);
        try { GraphicsCapture.ConfigureSession(_session, cursor); } catch (COMException) { }
        GraphicsCapture.StartCapture(_session);
    }

    private bool Copy(IntPtr capture, Win32.RECT part)
    {
        if (_stagingWidth != part.Width || _stagingHeight != part.Height)
        {
            WinRt.Release(ref _staging);
            var description = new TextureDescription
            {
                Width = (uint)part.Width, Height = (uint)part.Height, MipLevels = 1, ArraySize = 1, Format = Bgra8,
                SampleCount = 1, Usage = Staging, CpuAccess = CpuRead,
            };
            IntPtr made;
            // ID3D11Device.CreateTexture2D = 5.
            Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<IntPtr, TextureDescription*, IntPtr, IntPtr*, int>)WinRt.Slot(_device!.D3D, 5))(_device.D3D, &description, IntPtr.Zero, &made));
            _staging = made;
            (_stagingWidth, _stagingHeight) = (part.Width, part.Height);
        }

        // ID3D11DeviceContext: Map = 14, Unmap = 15, CopySubresourceRegion = 46.
        IntPtr context = _device!.Context, texture = GraphicsCapture.FrameTexture(capture);
        try
        {
            // Right after a resize the texture can still be smaller than the size it comes with, and
            // reading past its edge loses the whole device. ID3D11Texture2D.GetDesc = 10.
            TextureDescription real;
            ((delegate* unmanaged[Stdcall]<IntPtr, TextureDescription*, void>)WinRt.Slot(texture, 10))(texture, &real);
            if (part.Right > real.Width || part.Bottom > real.Height) return false;
            var box = new Box { Left = (uint)part.Left, Top = (uint)part.Top, Right = (uint)part.Right, Bottom = (uint)part.Bottom, Back = 1 };
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, uint, uint, uint, IntPtr, uint, Box*, void>)WinRt.Slot(context, 46))(context, _staging, 0, 0, 0, 0, texture, 0, &box);
        }
        finally { Marshal.Release(texture); }

        Mapped map;
        Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, int, uint, Mapped*, int>)WinRt.Slot(context, 14))(context, _staging, 0, MapRead, 0, &map));
        try
        {
            var frame = Begin(part.Width, part.Height);
            int row = part.Width * 4;
            for (int y = 0; y < part.Height; y++)
                new ReadOnlySpan<byte>((byte*)map.Data + (long)y * map.RowPitch, row).CopyTo(frame.Pixels.AsSpan(y * row));
            if (!_drawsShadow) FeedPixels.MakeOpaqueInside(frame.Pixels, part.Width, part.Height);
        }
        finally { ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, void>)WinRt.Slot(context, 15))(context, _staging, 0); }
        Publish();
        return true;
    }

    protected override void Close()
    {
        GraphicsCapture.Close(ref _session);
        GraphicsCapture.Close(ref _pool);
        GraphicsCapture.Close(ref _item);
        WinRt.Release(ref _staging);
        _stagingWidth = _stagingHeight = 0;
        _device?.Dispose();
        _device = null;
    }
}
