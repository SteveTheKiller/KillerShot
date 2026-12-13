using System.Runtime.InteropServices;
using KillerShot.Native;

namespace KillerShot.Capture;

/// <summary>Keeps every window of KillerShot out of screen capture until it is disposed, its menus,
/// tooltips and dialogs included. A scene that shows the screen would otherwise show itself, and
/// each new picture would change the screen and ask for the next one. Windows that were already
/// hidden, such as the recording frame, are left alone and stay hidden afterward. Make it and
/// dispose it on the UI thread.</summary>
internal sealed class HiddenFromCapture : IDisposable
{
    private const uint EVENT_OBJECT_SHOW = 0x8002, WINEVENT_OUTOFCONTEXT = 0;

    private delegate void WinEventProc(IntPtr hook, uint code, IntPtr hwnd, int objectId, int childId, uint thread, uint time);

    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, WinEventProc proc, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] private static extern bool GetWindowDisplayAffinity(IntPtr hwnd, out uint affinity);

    private readonly HashSet<IntPtr> _hidden = [];
    private readonly WinEventProc _shown;   // Windows holds only a pointer to it
    private IntPtr _hook;

    public HiddenFromCapture()
    {
        _shown = (_, _, hwnd, objectId, _, _, _) => { if (objectId == 0 && _hook != IntPtr.Zero) Hide(hwnd); };
        _hook = SetWinEventHook(EVENT_OBJECT_SHOW, EVENT_OBJECT_SHOW, IntPtr.Zero, _shown, (uint)Environment.ProcessId, 0, WINEVENT_OUTOFCONTEXT);
        Win32.EnumWindows((hwnd, _) =>
        {
            Win32.GetWindowThreadProcessId(hwnd, out uint process);
            if (process == (uint)Environment.ProcessId && Win32.IsWindowVisible(hwnd)) Hide(hwnd);
            return true;
        }, IntPtr.Zero);
    }

    private void Hide(IntPtr hwnd)
    {
        if (hwnd != Win32.GetAncestor(hwnd, Win32.GA_ROOT)) return;
        if (GetWindowDisplayAffinity(hwnd, out uint now) && now == 0 && Win32.SetWindowDisplayAffinity(hwnd, Win32.WDA_EXCLUDEFROMCAPTURE)) _hidden.Add(hwnd);
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero) UnhookWinEvent(_hook);
        _hook = IntPtr.Zero;
        foreach (var hwnd in _hidden) Win32.SetWindowDisplayAffinity(hwnd, 0);
        _hidden.Clear();
    }
}
