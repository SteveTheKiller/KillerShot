using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using KillerShot.Native;

namespace KillerShot.Capture;

/// <summary>Captures a single window through Windows Graphics Capture, which reads the window's
/// own surface, so a covered window still comes back whole. The picture is cut to the window's
/// outline, and the dialogs it has open are drawn over it, with transparent rounded corners.</summary>
internal static class WindowCapture
{
    [StructLayout(LayoutKind.Sequential)]
    private struct D3D11_TEXTURE2D_DESC
    {
        public uint Width, Height, MipLevels, ArraySize;
        public int Format;
        public uint SampleCount, SampleQuality;
        public int Usage;
        public uint BindFlags, CPUAccessFlags, MiscFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3D11_MAPPED_SUBRESOURCE
    {
        public IntPtr pData;
        public uint RowPitch, DepthPitch;
    }

    // Vtable slots. ID3D11Device: CreateTexture2D = 5. ID3D11Texture2D: GetDesc = 10.
    // ID3D11DeviceContext: Map = 14, Unmap = 15, CopyResource = 47.
    private const int Slot_CreateTexture2D = 5, Slot_GetDesc = 10, Slot_Map = 14, Slot_Unmap = 15, Slot_CopyResource = 47;

    private static GraphicsCapture.Device? _device;

    public static bool IsSupported => GraphicsCapture.IsSupported;

    /// <summary>Extended frame bounds: the visible window without the invisible resize border.</summary>
    public static Win32.RECT? FrameBounds(IntPtr hwnd)
    {
        if (Win32.DwmGetWindowAttribute(hwnd, Win32.DWMWA_EXTENDED_FRAME_BOUNDS, out Win32.RECT r, Marshal.SizeOf<Win32.RECT>()) == 0 && !r.IsEmpty)
            return r;
        return null;
    }

    /// <summary>Where the visible frame sits inside a captured surface. Graphics Capture hands back
    /// the whole window rectangle, invisible resize borders included, so a framed window's picture
    /// starts at its border and is wider than its frame. A surface that is already the frame's size
    /// is used from its corner.</summary>
    internal static Win32.RECT SurfaceFrame(Win32.RECT window, Win32.RECT frame, int surfaceWidth, int surfaceHeight)
    {
        int x = 0, y = 0;
        if (surfaceWidth == window.Width && surfaceHeight == window.Height)
        {
            x = Math.Max(0, frame.Left - window.Left);
            y = Math.Max(0, frame.Top - window.Top);
        }
        return new Win32.RECT(x, y, Math.Min(surfaceWidth, x + frame.Width), Math.Min(surfaceHeight, y + frame.Height));
    }

    // A corner arc is never larger than this, so clearing a shadow stays inside the corners.
    private const int MaxCornerRadius = 32;
    // Antialiased edge pixels of the card are at least this opaque; shadow pixels are fainter.
    private const int EdgeAlpha = 192;

    /// <summary>The window's own outline in its premultiplied picture. A layered window (a WPF
    /// dialog with a transparent background) draws its shadow into its own surface, a halo around
    /// the card. The picture is cut to the card's opaque pixels, and the shadow left in the card's
    /// rounded corners is cleared, so the corners are transparent. A window that is not layered has
    /// no halo: Windows rounds its corners, which come back transparent already.</summary>
    internal static (byte[] Pixels, int Width, int Height, int Left, int Top) Outline(byte[] px, int width, int height, bool layered)
    {
        if (!layered || width <= 0 || height <= 0) return (px, width, height, 0, 0);
        int left = width, top = height, right = -1, bottom = -1;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                if (px[(y * width + x) * 4 + 3] == 255)
                {
                    if (x < left) left = x;
                    if (x > right) right = x;
                    if (y < top) top = y;
                    if (y > bottom) bottom = y;
                }
        if (right < 0) return (px, width, height, 0, 0);   // nothing opaque: keep the picture as it is
        int w = right - left + 1, h = bottom - top + 1;
        var cut = new byte[w * h * 4];
        for (int row = 0; row < h; row++)
            Buffer.BlockCopy(px, ((top + row) * width + left) * 4, cut, row * w * 4, w * 4);
        ClearCornerShadow(cut, w, h);
        return (cut, w, h, left, top);
    }

    /// <summary>Clears the faint shadow pixels reachable from each corner of the card, stopping at
    /// the card's opaque and antialiased edge.</summary>
    private static void ClearCornerShadow(byte[] px, int w, int h)
    {
        int size = Math.Min(MaxCornerRadius, Math.Min(w, h) / 2);
        if (size <= 0) return;
        var stack = new Stack<(int X, int Y)>();
        var seen = new bool[w * h];
        foreach (var (cx, cy) in new[] { (0, 0), (w - size, 0), (0, h - size), (w - size, h - size) })
        {
            stack.Clear();
            stack.Push((cx == 0 ? 0 : w - 1, cy == 0 ? 0 : h - 1));
            while (stack.Count > 0)
            {
                var (x, y) = stack.Pop();
                if (x < cx || x >= cx + size || y < cy || y >= cy + size || seen[y * w + x]) continue;
                seen[y * w + x] = true;
                int i = (y * w + x) * 4;
                if (px[i + 3] >= EdgeAlpha) continue;
                px[i] = px[i + 1] = px[i + 2] = px[i + 3] = 0;
                stack.Push((x + 1, y)); stack.Push((x - 1, y)); stack.Push((x, y + 1)); stack.Push((x, y - 1));
            }
        }
    }

    private static readonly HashSet<IntPtr> OwnCapturable = [];

    /// <summary>Lets one of KillerShot's own windows be picked and captured, as any other app's
    /// is: the editor, so KillerShot can take a picture of itself. Its overlays, the capture bar
    /// and its popups stay out of the picker.</summary>
    public static void AllowOwnWindow(IntPtr hwnd, bool allow)
    {
        lock (OwnCapturable)
            if (allow) OwnCapturable.Add(hwnd); else OwnCapturable.Remove(hwnd);
    }

    /// <summary>The top-level window worth capturing, or zero for the desktop, the taskbar,
    /// a minimized or cloaked window, or one of KillerShot's own windows other than the editor.</summary>
    public static IntPtr CapturableRoot(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return IntPtr.Zero;
        hwnd = Win32.GetAncestor(hwnd, Win32.GA_ROOT);
        if (hwnd == IntPtr.Zero || !Win32.IsWindowVisible(hwnd) || Win32.IsIconic(hwnd)) return IntPtr.Zero;
        if (Win32.DwmGetWindowAttribute(hwnd, Win32.DWMWA_CLOAKED, out int cloaked, 4) == 0 && cloaked != 0) return IntPtr.Zero;
        Win32.GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == (uint)Environment.ProcessId) lock (OwnCapturable) if (!OwnCapturable.Contains(hwnd)) return IntPtr.Zero;
        string cls = Win32.ClassName(hwnd);
        if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return IntPtr.Zero;
        uint style = unchecked((uint)Win32.GetWindowLong(hwnd, Win32.GWL_EXSTYLE));
        if (IsKillerShellDesktopPart(cls, Win32.WindowTitle(hwnd), style, Win32.GetProp(hwnd, "NonRudeHWND") != IntPtr.Zero)) return IntPtr.Zero;
        return hwnd;
    }

    /// <summary>Whether a window is KillerShell's own taskbar or desktop, which stand in for the
    /// Windows ones. Its taskbar is a tool window that never takes the focus, and its desktop is
    /// one marked as no full-screen app (<paramref name="nonRude"/>). Its main window and launcher
    /// have the same class and title and can still be captured.</summary>
    internal static bool IsKillerShellDesktopPart(string cls, string title, uint exStyle, bool nonRude) =>
        title == "KillerShell" && cls.StartsWith("HwndWrapper[", StringComparison.Ordinal)
        && (exStyle & Win32.WS_EX_TOOLWINDOW) != 0
        && (nonRude || (exStyle & Win32.WS_EX_NOACTIVATE) != 0);

    /// <summary>Captures the window with the dialogs it has open over it and returns a 96-DPI
    /// bitmap cut to their outlines, transparent outside them. Falls back to cropping the frozen
    /// desktop when capture is unavailable.</summary>
    public static async Task<(BitmapSource? Bitmap, bool UsedGraphicsCapture)> CaptureAsync(IntPtr hwnd, FrozenDesktop frozen, int timeoutMs = 1500, bool? includeCursor = null)
    {
        var bounds = FrameBounds(hwnd);
        if (bounds is null) return (null, false);
        bool cursor = includeCursor ?? Services.CaptureSettings.IncludeCursor;

        var main = IsSupported ? await GrabOutlineAsync(hwnd, bounds.Value, frozen, timeoutMs, cursor) : null;
        if (main is null)
        {
            var (desk, deskRect) = frozen.CopyPixels(bounds.Value);
            return (deskRect.IsEmpty ? null : FrozenDesktop.ToBitmap(desk, deskRect.Width, deskRect.Height), false);
        }

        // Bottom first: the window, then what sat over it. A dialog it owns is read from its own
        // surface. A menu, flyout or tooltip is a separate popup that has usually closed by now,
        // so the frozen desktop's copy of it is used, as for a dialog that could not be read.
        var layers = new List<(byte[] Pixels, Win32.RECT Rect)> { main.Value };
        var canvas = main.Value.Rect;
        var over = new List<TopWindow>();
        var dialogs = new List<bool>();
        var grabs = new List<Func<int, Task<(byte[] Pixels, Win32.RECT Rect)?>>>();
        foreach (var t in frozen.KeptOver(hwnd).Reverse())
        {
            bool dialog = t.Dialog && t.Owners?.Contains(hwnd) == true;
            if (dialog && !frozen.JoinsDialogs) continue;
            over.Add(t);
            dialogs.Add(dialog);
            grabs.Add(ms => dialog && Win32.IsWindowVisible(t.Handle) && FrameBounds(t.Handle) is { } frame
                ? GrabOutlineAsync(t.Handle, frame, frozen, ms, cursor)
                : Task.FromResult<(byte[] Pixels, Win32.RECT Rect)?>(null));
        }
        // The dialogs share one timeout, so a window with several hung dialogs still captures in
        // about one timeout instead of one per dialog.
        var grabbedOver = await GrabWithinAsync(grabs, timeoutMs, null);
        for (int i = 0; i < over.Count; i++)
        {
            if (grabbedOver[i] is { } grabbed)
            {
                layers.Add(grabbed);
                canvas = Win32.RECT.Union(canvas, grabbed.Rect);
            }
            else
            {
                layers.Add((Array.Empty<byte>(), over[i].Bounds));
                // A dialog that could not be read is still the window's dialog, so the part of it
                // past the window's edge is kept, as when it is read.
                if (dialogs[i]) canvas = Win32.RECT.Union(canvas, over[i].Bounds);
            }
        }

        // Popups are cut to the windows they sit over, as on screen they belong to them.
        for (int i = 0; i < layers.Count; i++)
            if (layers[i].Pixels.Length == 0)
            {
                var (desk, r) = frozen.CopyPixels(Win32.RECT.Intersect(layers[i].Rect, canvas));
                for (int a = 3; a < desk.Length; a += 4) desk[a] = 255;
                layers[i] = (desk, r);
            }
        var px = Compose(canvas, layers);
        return (ToTransparentBitmap(px, canvas.Width, canvas.Height, DesktopBehind(frozen, canvas)), true);
    }

    /// <summary>Runs the grabs in order under one shared budget. Each grab is handed the time left,
    /// and a grab with none left is not started, so its slot gets <paramref name="skipped"/>.</summary>
    internal static async Task<T[]> GrabWithinAsync<T>(IReadOnlyList<Func<int, Task<T>>> grabs, int budgetMs, T skipped)
    {
        var results = new T[grabs.Count];
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < grabs.Count; i++)
        {
            int left = budgetMs - (int)clock.ElapsedMilliseconds;
            results[i] = left > 0 ? await grabs[i](left) : skipped;
        }
        return results;
    }

    /// <summary>Grabs one window and cuts it to its outline: the frame inside the surface, then the
    /// card of a layered window. The rectangle is where the outline sits on screen.</summary>
    private static async Task<(byte[] Pixels, Win32.RECT Rect)?> GrabOutlineAsync(IntPtr hwnd, Win32.RECT frame, FrozenDesktop frozen, int timeoutMs, bool includeCursor)
    {
        (byte[] Px, int W, int H)? shot;
        try { shot = await GrabAsync(hwnd, timeoutMs, includeCursor); }
        catch { shot = null; }
        if (shot is not { } s || s.W <= 0 || s.H <= 0) return null;

        var window = Win32.GetWindowRect(hwnd, out var r) ? r : frame;
        var inside = SurfaceFrame(window, frame, s.W, s.H);
        if (inside.IsEmpty) return null;
        var cut = new byte[inside.Width * inside.Height * 4];
        for (int row = 0; row < inside.Height; row++)
            Buffer.BlockCopy(s.Px, ((inside.Top + row) * s.W + inside.Left) * 4, cut, row * inside.Width * 4, inside.Width * 4);

        bool layered = (unchecked((uint)Win32.GetWindowLong(hwnd, Win32.GWL_EXSTYLE)) & Win32.WS_EX_LAYERED) != 0;
        var (px, w, h, left, top) = Outline(cut, inside.Width, inside.Height, layered);
        var onScreen = new Win32.RECT(frame.Left + left, frame.Top + top, frame.Left + left + w, frame.Top + top + h);
        Settle(px, w, h, DesktopBehind(frozen, onScreen));
        return (px, onScreen);
    }

    /// <summary>Only the rounded corners stay transparent. Any other pixel the window left clear,
    /// such as glass or a GDI-painted area, is laid over <paramref name="desk"/>, the desktop behind
    /// it at the same size, as it looked on screen. A square window, whose corner pixels are opaque,
    /// has no rounded corners to keep.</summary>
    internal static void Settle(byte[] px, int w, int h, byte[] desk)
    {
        var rounded = RoundedCorners(px, w, h);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (rounded[y * w + x]) continue;
                int i = (y * w + x) * 4;
                int a = px[i + 3];
                if (a == 255) continue;
                int inv = 255 - a;
                for (int c = 0; c < 3; c++) px[i + c] = (byte)Math.Min(255, px[i + c] + (desk[i + c] * inv + 127) / 255);
                px[i + 3] = 255;
            }
        }
    }

    /// <summary>The pixels outside the window's rounded corners: the ones that are not fully opaque
    /// and are reached from an outer corner without leaving that corner's square, antialiased rim
    /// included.</summary>
    private static bool[] RoundedCorners(byte[] px, int w, int h)
    {
        var mask = new bool[w * h];
        int size = Math.Min(MaxCornerRadius, Math.Min(w, h) / 2);
        if (size <= 0) return mask;
        var stack = new Stack<(int X, int Y)>();
        foreach (var (cx, cy) in new[] { (0, 0), (w - size, 0), (0, h - size), (w - size, h - size) })
        {
            stack.Clear();
            stack.Push((cx == 0 ? 0 : w - 1, cy == 0 ? 0 : h - 1));
            while (stack.Count > 0)
            {
                var (x, y) = stack.Pop();
                if (x < cx || x >= cx + size || y < cy || y >= cy + size || mask[y * w + x]) continue;
                if (px[(y * w + x) * 4 + 3] == 255) continue;
                mask[y * w + x] = true;
                stack.Push((x + 1, y)); stack.Push((x - 1, y)); stack.Push((x, y + 1)); stack.Push((x, y - 1));
            }
        }
        return mask;
    }

    /// <summary>The frozen desktop under a screen rectangle at its full size, black where the
    /// rectangle runs past the desktop.</summary>
    private static byte[] DesktopBehind(FrozenDesktop frozen, Win32.RECT r)
    {
        var full = new byte[r.Width * r.Height * 4];
        var (desk, c) = frozen.CopyPixels(r);
        for (int row = 0; row < c.Height; row++)
            Buffer.BlockCopy(desk, row * c.Width * 4, full, ((c.Top - r.Top + row) * r.Width + (c.Left - r.Left)) * 4, c.Width * 4);
        return full;
    }

    /// <summary>Premultiplied BGRA layers drawn bottom first into one picture of <paramref name="canvas"/>,
    /// transparent where no layer is. Each layer's pixels fill its rectangle, in screen coordinates.</summary>
    internal static byte[] Compose(Win32.RECT canvas, IReadOnlyList<(byte[] Pixels, Win32.RECT Rect)> layers)
    {
        int cw = canvas.Width, ch = canvas.Height;
        var dst = new byte[cw * ch * 4];
        foreach (var (px, r) in layers)
        {
            var clip = Win32.RECT.Intersect(r, canvas);
            if (clip.IsEmpty || px.Length < r.Width * r.Height * 4) continue;
            for (int y = clip.Top; y < clip.Bottom; y++)
                for (int x = clip.Left; x < clip.Right; x++)
                {
                    int s = ((y - r.Top) * r.Width + (x - r.Left)) * 4;
                    int d = ((y - canvas.Top) * cw + (x - canvas.Left)) * 4;
                    int a = px[s + 3];
                    if (a == 0) continue;
                    if (a == 255) { Buffer.BlockCopy(px, s, dst, d, 4); continue; }
                    int inv = 255 - a;
                    for (int c = 0; c < 4; c++)
                        dst[d + c] = (byte)Math.Min(255, px[s + c] + (dst[d + c] * inv + 127) / 255);
                }
        }
        return dst;
    }

    /// <summary>A frozen 96-DPI bitmap with straight alpha from premultiplied BGRA, so the
    /// transparent corners survive into PNG files and the clipboard's PNG. A fully transparent
    /// pixel carries the desktop's color from <paramref name="desk"/>, so a JPEG or a plain
    /// clipboard bitmap, which drop transparency, show the desktop there instead of black.</summary>
    internal static BitmapSource ToTransparentBitmap(byte[] px, int w, int h, byte[] desk)
    {
        for (int i = 0; i < px.Length; i += 4)
        {
            int a = px[i + 3];
            if (a == 0) { px[i] = desk[i]; px[i + 1] = desk[i + 1]; px[i + 2] = desk[i + 2]; continue; }
            if (a == 255) continue;
            for (int c = 0; c < 3; c++) px[i + c] = (byte)Math.Min(255, (px[i + c] * 255 + a / 2) / a);
        }
        var bmp = BitmapSource.Create(w, h, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, px, w * 4);
        bmp.Freeze();
        return bmp;
    }

    private static void EnsureDevice() => _device ??= new GraphicsCapture.Device();

    private static async Task<(byte[], int, int)?> GrabAsync(IntPtr hwnd, int timeoutMs, bool includeCursor)
    {
        EnsureDevice();
        // Borderless access is granted to the process, so it is asked for once, not on every
        // grab: the request waits on its operation, and the grab runs on the interface thread
        // (audit BF-011, 2026-10-27).
        GraphicsCapture.RequestBorderless(1000);
        IntPtr item = IntPtr.Zero, pool = IntPtr.Zero, session = IntPtr.Zero, frame = IntPtr.Zero;
        try
        {
            item = GraphicsCapture.CreateItemForWindow(hwnd);
            pool = GraphicsCapture.CreateFreeThreadedPool(_device!.WinRT, 1, GraphicsCapture.ItemSize(item));
            session = GraphicsCapture.CreateSession(pool, item);
            try { GraphicsCapture.ConfigureSession(session, includeCursor); } catch { }
            GraphicsCapture.StartCapture(session);

            // The pool is free-threaded, so the first frame is polled rather than awaited on an event.
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while ((frame = GraphicsCapture.TryGetNextFrame(pool)) == IntPtr.Zero)
            {
                if (clock.ElapsedMilliseconds >= timeoutMs) return null;
                await Task.Delay(5);
            }
            var size = GraphicsCapture.FrameContentSize(frame);
            return ReadSurface(frame, size.Width, size.Height);
        }
        finally
        {
            GraphicsCapture.Close(ref frame);
            GraphicsCapture.Close(ref session);
            GraphicsCapture.Close(ref pool);
            GraphicsCapture.Close(ref item);
        }
    }

    private static unsafe void* Slot(IntPtr com, int index) => (*(void***)com)[index];

    private static unsafe (byte[], int, int) ReadSurface(IntPtr frame, int contentW, int contentH)
    {
        IntPtr tex = GraphicsCapture.FrameTexture(frame);
        IntPtr device = _device!.D3D, context = _device.Context;
        try
        {
            D3D11_TEXTURE2D_DESC desc;
            ((delegate* unmanaged[Stdcall]<IntPtr, D3D11_TEXTURE2D_DESC*, void>)Slot(tex, Slot_GetDesc))(tex, &desc);
            desc.MipLevels = 1;
            desc.ArraySize = 1;
            desc.SampleCount = 1;
            desc.SampleQuality = 0;
            desc.Usage = 3;               // D3D11_USAGE_STAGING
            desc.BindFlags = 0;
            desc.CPUAccessFlags = 0x20000; // D3D11_CPU_ACCESS_READ
            desc.MiscFlags = 0;

            IntPtr staging;
            int hr = ((delegate* unmanaged[Stdcall]<IntPtr, D3D11_TEXTURE2D_DESC*, IntPtr, IntPtr*, int>)Slot(device, Slot_CreateTexture2D))(device, &desc, IntPtr.Zero, &staging);
            Marshal.ThrowExceptionForHR(hr);
            try
            {
                ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, void>)Slot(context, Slot_CopyResource))(context, staging, tex);
                D3D11_MAPPED_SUBRESOURCE map;
                hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, int, uint, D3D11_MAPPED_SUBRESOURCE*, int>)Slot(context, Slot_Map))(context, staging, 0, 1, 0, &map);
                Marshal.ThrowExceptionForHR(hr);
                try
                {
                    int w = Math.Min(contentW, (int)desc.Width), h = Math.Min(contentH, (int)desc.Height);
                    var px = new byte[w * h * 4];
                    fixed (byte* dst = px)
                        for (int y = 0; y < h; y++)
                            Buffer.MemoryCopy((byte*)map.pData + (long)y * map.RowPitch, dst + (long)y * w * 4, w * 4, w * 4);
                    return (px, w, h);
                }
                finally
                {
                    ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, void>)Slot(context, Slot_Unmap))(context, staging, 0);
                }
            }
            finally { Marshal.Release(staging); }
        }
        finally { Marshal.Release(tex); }
    }
}
