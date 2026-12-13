using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Windows.Threading;
using KillerShot.Native;
using KillerShot.Services;

namespace KillerShot.Scenes;

internal enum CameraState { Off, Starting, On, Stopping }

/// <summary>
/// The showing scene as a camera that Teams, Zoom and other apps can pick. Windows 11 makes the
/// camera, and it lasts as long as this does: it is gone when KillerShot stops it, exits or crashes.
/// Windows runs the camera's own code (Camera/, installed by Services/CameraSetup.cs) in a service,
/// which takes the pictures from memory that only this user and the service can open.
/// Everything here is for the interface thread. The camera has a thread of its own.
///
/// Vtable slots come from mfvirtualcamera.h (Windows SDK 10.0.26100.0). IMFVirtualCamera carries on
/// from IMFAttributes: SetString = 25, Start = 36, Remove = 38, Shutdown = 43.
/// </summary>
internal sealed unsafe class SceneCamera(SceneStudio studio) : IDisposable
{
    private const int FileMapReadWrite = 0x0006, Magic = 0x3143534B;   // "KSC1", as in Camera/shared.h
    private const uint HighResolutionTimer = 2, AllAccess = 0x1F0003;

    /// <summary>The setting that tells the camera where the pictures are, KS_CHANNEL in Camera/shared.h.</summary>
    private static readonly Guid Channel = new("8DE04051-939F-4D73-876C-4F01B7A2DCA5");

    [DllImport("mfplat.dll", ExactSpelling = true)] private static extern int MFStartup(int version, int flags);
    [DllImport("mfplat.dll", ExactSpelling = true)] private static extern int MFShutdown();
    [DllImport("mfsensorgroup.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int MFCreateVirtualCamera(int type, int lifetime, int access, string name, string source, IntPtr categories, uint count, out IntPtr camera);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "OpenFileMappingW")] private static extern IntPtr OpenFileMapping(int access, bool inherit, string name);
    [DllImport("kernel32.dll")] private static extern IntPtr MapViewOfFile(IntPtr mapping, int access, uint high, uint low, nuint bytes);
    [DllImport("kernel32.dll")] private static extern bool UnmapViewOfFile(IntPtr view);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateWaitableTimerExW")] private static extern IntPtr CreateWaitableTimer(IntPtr security, string? name, uint flags, uint access);
    [DllImport("kernel32.dll")] private static extern bool SetWaitableTimer(IntPtr timer, in long due, int period, IntPtr done, IntPtr state, bool resume);
    [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private Thread? _thread;
    private volatile bool _stop;

    internal CameraState State { get; private set; }
    /// <summary>Why the last start failed, or null.</summary>
    internal Exception? Problem { get; private set; }
    /// <summary>Pictures handed to Windows since the start. For tests.</summary>
    internal int Sent { get; private set; }
    internal event Action? StateChanged;

    internal void Start()
    {
        if (_thread != null) return;
        Problem = null;
        Sent = 0;
        _stop = false;
        // The scene stays live for the camera while the Scenes page is closed.
        studio.Watch(this, true);
        _thread = new Thread(Run) { IsBackground = true, Name = "KillerShot camera" };
        _thread.Start();
        Tell(CameraState.Starting);
    }

    internal void Stop()
    {
        if (_thread == null || _stop) return;
        _stop = true;
        Tell(CameraState.Stopping);
    }

    public void Dispose()
    {
        _stop = true;
        _thread?.Join(3000);
    }

    /// <summary>Only for drawing the page in a self-test, where there is no camera.</summary>
    internal void Pretend(CameraState state) => Tell(state);

    private void Tell(CameraState state)
    {
        State = state;
        StateChanged?.Invoke();
    }

    private void Run()
    {
        Exception? problem = null;
        IntPtr camera = IntPtr.Zero;
        bool media = false;
        try
        {
            // The id and the secret are new each time. The secret keeps another account's camera
            // from being pointed at these pictures, so it is never written down anywhere.
            string id = RandomNumberGenerator.GetHexString(32, lowercase: true);
            string user = WindowsIdentity.GetCurrent().User!.Value;
            string setting = $"{user}|{id}|{RandomNumberGenerator.GetHexString(32, lowercase: true)}";
            Check(MFStartup(0x00020070, 0));
            media = true;
            // A software camera, for this session and this user only.
            Check(MFCreateVirtualCamera(0, 0, 0, WebcamFeed.OwnCameraName, CameraSetup.ClassId, IntPtr.Zero, 0, out camera));
            fixed (Guid* key = &Channel)
            fixed (char* text = setting)
                Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, char*, int>)WinRt.Slot(camera, 25))(camera, key, text));
            Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)WinRt.Slot(camera, 36))(camera, IntPtr.Zero));
            _dispatcher.BeginInvoke(() => { if (!_stop) Tell(CameraState.On); });
            Send(@"Global\KillerShot.Camera." + id);
        }
        catch (Exception error) { problem = error; }
        finally
        {
            if (camera != IntPtr.Zero)
            {
                ((delegate* unmanaged[Stdcall]<IntPtr, int>)WinRt.Slot(camera, 38))(camera);
                ((delegate* unmanaged[Stdcall]<IntPtr, int>)WinRt.Slot(camera, 43))(camera);
                Marshal.Release(camera);
            }
            if (media) MFShutdown();
        }
        _dispatcher.BeginInvoke(() =>
        {
            _thread = null;
            Problem = problem;
            studio.Watch(this, false);
            Tell(CameraState.Off);
        });
    }

    /// <summary>Gives the camera a picture 30 times a second until told to stop. A scene where nothing
    /// moves is sent again, because the camera goes blank when the pictures stop.</summary>
    private void Send(string name)
    {
        var picture = new SceneFrame(SceneStudio.Width, SceneStudio.Height);
        long size = CameraFrameWriter.SizeFor(picture.Width, picture.Height), looked = 0;
        IntPtr mapping = IntPtr.Zero, memory = IntPtr.Zero;
        IntPtr timer = CreateWaitableTimer(IntPtr.Zero, null, HighResolutionTimer, AllAccess);
        CameraFrameWriter? writer = null;
        var clock = Stopwatch.StartNew();
        try
        {
            while (!_stop)
            {
                // Windows makes the shared memory when an app first opens the camera. Until then
                // there is nobody to send to.
                if (writer == null && Environment.TickCount64 - looked > 100)
                {
                    looked = Environment.TickCount64;
                    if (mapping == IntPtr.Zero) mapping = OpenFileMapping(FileMapReadWrite, false, name);
                    if (mapping != IntPtr.Zero && memory == IntPtr.Zero) memory = MapViewOfFile(mapping, FileMapReadWrite, 0, 0, (nuint)size);
                    if (memory != IntPtr.Zero && Volatile.Read(ref *(int*)memory) == Magic) writer = new CameraFrameWriter((byte*)memory, picture.Width, picture.Height);
                }
                if (writer != null && studio.CopyTo(picture.Pixels))
                {
                    writer.Write(picture, Environment.TickCount64);
                    Sent++;
                }
                double now = clock.Elapsed.TotalSeconds, wait = (Math.Floor(now * SceneStudio.Rate) + 1) / SceneStudio.Rate - now;
                if (timer != IntPtr.Zero && SetWaitableTimer(timer, -(long)(wait * 1e7), 0, IntPtr.Zero, IntPtr.Zero, false)) WaitForSingleObject(timer, 100);
                else Thread.Sleep((int)(wait * 1000));
            }
        }
        finally
        {
            if (memory != IntPtr.Zero) UnmapViewOfFile(memory);
            if (mapping != IntPtr.Zero) CloseHandle(mapping);
            if (timer != IntPtr.Zero) CloseHandle(timer);
        }
    }

    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);
}
