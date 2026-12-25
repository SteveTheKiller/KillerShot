using System.Runtime.InteropServices;
using KillerShot.Native;

namespace KillerShot.Scenes;

/// <summary>
/// A webcam through the Media Foundation source reader, which also decodes whatever the webcam
/// sends. Windows shares webcams, so it can be in use in another app at the same time.
///
/// GUIDs and vtable slots come from mfidl.h, mfobjects.h and mfreadwrite.h (Windows SDK
/// 10.0.26100.0). IMFAttributes: GetUINT64 = 8, GetGUID = 10, GetAllocatedString = 13, SetUINT32 = 21,
/// SetGUID = 24. IMFActivate: ActivateObject = 33. IMFMediaSource: Shutdown = 12. IMFSourceReader:
/// GetNativeMediaType = 5, GetCurrentMediaType = 6, SetCurrentMediaType = 7, ReadSample = 9. IMFSample:
/// ConvertToContiguousBuffer = 41. IMF2DBuffer: Lock2D = 3, Unlock2D = 4. IMFMediaBuffer: Lock = 3, Unlock = 4.
/// </summary>
internal sealed unsafe class WebcamFeed(string target) : SceneFeed
{
    /// <summary>What KillerShot's own camera is called. Offering it here would feed it its own picture.</summary>
    internal const string OwnCameraName = "KillerShot";

    private static readonly Guid SourceType = new("c60ac5fe-252a-478f-a0ef-bc8fa5f7cad3");
    private static readonly Guid SourceTypeWebcam = new("8ac3587a-4ae7-42d8-99e0-0a6013eef90f");
    private static readonly Guid FriendlyName = new("60d0e559-52f8-4fa2-bbce-acdb34a8ec01");
    private static readonly Guid SymbolicLink = new("58f0aad8-22bf-4f8a-bb3d-d2c4978c6e2f");
    private static readonly Guid AdvancedProcessing = new("0f81da2c-b537-4672-a8b2-a681b17307a3");
    private static readonly Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    private static readonly Guid Subtype = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    private static readonly Guid FrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d");
    private static readonly Guid FrameRate = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
    private static readonly Guid Video = new("73646976-0000-0010-8000-00AA00389B71");
    private static readonly Guid Rgb32 = new("00000016-0000-0010-8000-00AA00389B71");
    private static readonly Guid Nv12 = new("3231564E-0000-0010-8000-00AA00389B71");
    private static readonly Guid Yuy2 = new("32595559-0000-0010-8000-00AA00389B71");
    private static readonly Guid MediaSource = new("279a808d-aec7-40c8-9c6b-a6b492c78a66");
    private static readonly Guid Buffer2D = new("7DC9D5F9-9ED9-44ec-9BBF-0600BB589FBB");

    private static readonly Guid CameraControl = new("C6E13370-30AC-11d0-A18C-00A0C9118956");

    private const int ExposureProperty = 4, Automatic = 1, Manual = 2;
    private const uint FirstVideoStream = 0xFFFFFFFC;
    private const uint ReaderError = 1, ReaderEnd = 2, FormatChanged = 0x20;
    private const int AccessDenied = unchecked((int)0x80070005), StartFailed = unchecked((int)0xC00D3704),
        Unplugged = unchecked((int)0xC00D3EA2), Taken = unchecked((int)0xC00D3EA3);

    [DllImport("mfplat.dll", ExactSpelling = true)] private static extern int MFStartup(int version, int flags);
    [DllImport("mfplat.dll", ExactSpelling = true)] private static extern int MFShutdown();
    [DllImport("mfplat.dll", ExactSpelling = true)] private static extern int MFCreateAttributes(out IntPtr attributes, int size);
    [DllImport("mfplat.dll", ExactSpelling = true)] private static extern int MFCreateMediaType(out IntPtr type);
    [DllImport("mf.dll", ExactSpelling = true)] private static extern int MFEnumDeviceSources(IntPtr attributes, out IntPtr* devices, out uint count);
    [DllImport("mfreadwrite.dll", ExactSpelling = true)] private static extern int MFCreateSourceReaderFromMediaSource(IntPtr source, IntPtr attributes, out IntPtr reader);

    private readonly object _sourceGate = new();
    private IntPtr _source, _reader;
    private int _width, _height, _found;
    private bool _started;

    /// <summary>The webcams on this PC, without KillerShot's own camera.</summary>
    internal static IReadOnlyList<Webcam> Available()
    {
        Check(MFStartup(0x00020070, 0));
        try
        {
            var list = new List<Webcam>();
            Enumerate((device, webcam) => { list.Add(webcam); return false; });
            return list;
        }
        finally { MFShutdown(); }
    }

    private static bool IsOwn(string name) =>
        name == OwnCameraName || name.StartsWith(OwnCameraName + " (", StringComparison.Ordinal);

    /// <summary>Goes through the webcams until <paramref name="stop"/> says so.</summary>
    private static void Enumerate(Func<IntPtr, Webcam, bool> stop, bool own = false)
    {
        Check(MFCreateAttributes(out IntPtr wanted, 1));
        IntPtr* devices = null;
        uint count = 0;
        try
        {
            SetGuid(wanted, SourceType, SourceTypeWebcam);
            Check(MFEnumDeviceSources(wanted, out devices, out count));
            for (uint i = 0; i < count; i++)
            {
                string name = GetString(devices[i], FriendlyName), link = GetString(devices[i], SymbolicLink);
                if (link.Length > 0 && IsOwn(name) == own && stop(devices[i], new(name, link))) break;
            }
        }
        finally
        {
            for (uint i = 0; i < count; i++) Marshal.Release(devices[i]);
            Marshal.FreeCoTaskMem((IntPtr)devices);
            Marshal.Release(wanted);
        }
    }

    protected override void Open()
    {
        Check(MFStartup(0x00020070, 0));
        _started = true;
        IntPtr source = IntPtr.Zero;
        // Only a self-test asks for KillerShot's own camera.
        bool own = target == OwnCameraName;
        Enumerate((device, webcam) =>
        {
            if (!own && target.Length > 0 && !string.Equals(webcam.Target, target, StringComparison.OrdinalIgnoreCase)) return false;
            Guid iid = MediaSource;
            IntPtr made;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)WinRt.Slot(device, 33))(device, &iid, &made));
            source = made;
            return true;
        }, own);
        if (source == IntPtr.Zero) throw new SceneFeedException(FeedProblem.Missing);
        lock (_sourceGate) _source = source;

        Check(MFCreateAttributes(out IntPtr options, 1));
        try
        {
            // Lets the reader turn the webcam's own format into RGB.
            SetUInt32(options, AdvancedProcessing, 1);
            Check(MFCreateSourceReaderFromMediaSource(source, options, out _reader));
        }
        finally { Marshal.Release(options); }
        ChooseFormat();
        ReadSize();
    }

    private void ChooseFormat()
    {
        var types = new List<IntPtr>();
        var formats = new List<WebcamFormat>();
        IntPtr output = IntPtr.Zero;
        try
        {
            for (uint i = 0; i < 1000; i++)
            {
                IntPtr type;
                if (((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, int>)WinRt.Slot(_reader, 5))(_reader, FirstVideoStream, i, &type) < 0) break;
                types.Add(type);
                ulong size = GetUInt64(type, FrameSize), rate = GetUInt64(type, FrameRate);
                Guid kind = GetGuid(type, Subtype);
                formats.Add(new((int)(size >> 32), (int)(uint)size, (uint)rate == 0 ? 0 : (rate >> 32) / (double)(uint)rate, kind != Nv12 && kind != Yuy2));
            }
            int best = WebcamFormat.Best(formats);
            if (best < 0) throw new SceneFeedException(FeedProblem.Other);
            SetType(types[best]);

            Check(MFCreateMediaType(out output));
            SetGuid(output, MajorType, Video);
            SetGuid(output, Subtype, Rgb32);
            SetType(output);
        }
        finally
        {
            foreach (IntPtr type in types) Marshal.Release(type);
            WinRt.Release(ref output);
        }
    }

    private void SetType(IntPtr type) =>
        Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, IntPtr, int>)WinRt.Slot(_reader, 7))(_reader, FirstVideoStream, IntPtr.Zero, type));

    private void ReadSize()
    {
        IntPtr type;
        Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)WinRt.Slot(_reader, 6))(_reader, FirstVideoStream, &type));
        ulong size = GetUInt64(type, FrameSize);
        Marshal.Release(type);
        (_width, _height) = ((int)(size >> 32), (int)(uint)size);
        if (_width <= 0 || _height <= 0) throw new SceneFeedException(FeedProblem.Other);
    }

    /// <summary>The webcam's own controls. IAMCameraControl: GetRange = 3, Set = 4, Get = 5 (strmif.h).</summary>
    private T WithControl<T>(T without, Func<IntPtr, T> use)
    {
        IntPtr control = WinRt.Query(_source, CameraControl);
        if (control == IntPtr.Zero) return without;
        try { return use(control); }
        finally { Marshal.Release(control); }
    }

    protected override CameraExposure? ReadExposure() => WithControl<CameraExposure?>(null, control =>
    {
        int least, most, step, usual, can, flags;
        if (((delegate* unmanaged[Stdcall]<IntPtr, int, int*, int*, int*, int*, int*, int>)WinRt.Slot(control, 3))(control, ExposureProperty, &least, &most, &step, &usual, &can) < 0) return null;
        if ((can & (Automatic | Manual)) != (Automatic | Manual) || most <= least) return null;
        int found;
        _found = ((delegate* unmanaged[Stdcall]<IntPtr, int, int*, int*, int>)WinRt.Slot(control, 5))(control, ExposureProperty, &found, &flags) < 0 ? usual : found;
        return new(least, most, Math.Max(1, step), usual);
    });

    protected override void SetExposure(double? value) => WithControl(0, control =>
        ((delegate* unmanaged[Stdcall]<IntPtr, int, int, int, int>)WinRt.Slot(control, 4))(control, ExposureProperty, value is { } fix ? (int)Math.Round(fix) : _found, value == null ? Automatic : Manual));

    protected override bool Read()
    {
        uint flags;
        IntPtr sample;
        // Waits for the webcam's next picture.
        Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, uint*, uint*, long*, IntPtr*, int>)WinRt.Slot(_reader, 9))(_reader, FirstVideoStream, 0, null, &flags, null, &sample));
        try
        {
            if ((flags & (ReaderError | ReaderEnd)) != 0) throw new SceneFeedException(FeedProblem.Missing);
            if ((flags & FormatChanged) != 0) ReadSize();
            if (sample == IntPtr.Zero) return false;
            Copy(sample);
            return true;
        }
        finally { WinRt.Release(ref sample); }
    }

    private void Copy(IntPtr sample)
    {
        IntPtr buffer;
        Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)WinRt.Slot(sample, 41))(sample, &buffer));
        IntPtr flat = WinRt.Query(buffer, Buffer2D);
        try
        {
            byte* top;
            int pitch;
            if (flat != IntPtr.Zero)
            {
                // The pitch is negative for a picture stored from the bottom up.
                Check(((delegate* unmanaged[Stdcall]<IntPtr, byte**, int*, int>)WinRt.Slot(flat, 3))(flat, &top, &pitch));
                try { CopyRows(top, pitch); }
                finally { ((delegate* unmanaged[Stdcall]<IntPtr, int>)WinRt.Slot(flat, 4))(flat); }
                return;
            }
            uint length;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, byte**, uint*, uint*, int>)WinRt.Slot(buffer, 3))(buffer, &top, null, &length));
            try
            {
                if (length < (long)_width * _height * 4) throw new SceneFeedException(FeedProblem.Other);
                CopyRows(top, _width * 4);
            }
            finally { ((delegate* unmanaged[Stdcall]<IntPtr, int>)WinRt.Slot(buffer, 4))(buffer); }
        }
        finally
        {
            WinRt.Release(ref flat);
            Marshal.Release(buffer);
        }
    }

    private void CopyRows(byte* top, int pitch)
    {
        var frame = Begin(_width, _height);
        int row = _width * 4;
        for (int y = 0; y < _height; y++) new ReadOnlySpan<byte>(top + (long)y * pitch, row).CopyTo(frame.Pixels.AsSpan(y * row));
        FeedPixels.MakeOpaque(frame.Pixels);
        Publish();
    }

    // Turns a stalled webcam off. The Read waiting on it may never return, which is why a working
    // one is left to finish its picture instead.
    protected override void ForceClose() => ShutSource();

    private void ShutSource()
    {
        lock (_sourceGate)
            if (_source != IntPtr.Zero) ((delegate* unmanaged[Stdcall]<IntPtr, int>)WinRt.Slot(_source, 12))(_source);
    }

    protected override void Close()
    {
        ShutSource();
        WinRt.Release(ref _reader);
        lock (_sourceGate) WinRt.Release(ref _source);
        if (_started) MFShutdown();
        _started = false;
    }

    private static void Check(int result)
    {
        if (result >= 0) return;
        throw new SceneFeedException(result switch
        {
            AccessDenied => FeedProblem.Blocked,
            StartFailed or Taken => FeedProblem.InUse,
            Unplugged => FeedProblem.Missing,
            _ => FeedProblem.Other,
        });
    }

    private static void SetUInt32(IntPtr attributes, Guid key, uint value) =>
        Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, uint, int>)WinRt.Slot(attributes, 21))(attributes, &key, value));

    private static void SetGuid(IntPtr attributes, Guid key, Guid value) =>
        Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, Guid*, int>)WinRt.Slot(attributes, 24))(attributes, &key, &value));

    private static ulong GetUInt64(IntPtr attributes, Guid key)
    {
        ulong value;
        return ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, ulong*, int>)WinRt.Slot(attributes, 8))(attributes, &key, &value) < 0 ? 0 : value;
    }

    private static Guid GetGuid(IntPtr attributes, Guid key)
    {
        Guid value;
        return ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, Guid*, int>)WinRt.Slot(attributes, 10))(attributes, &key, &value) < 0 ? Guid.Empty : value;
    }

    private static string GetString(IntPtr attributes, Guid key)
    {
        IntPtr text;
        uint length;
        if (((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, uint*, int>)WinRt.Slot(attributes, 13))(attributes, &key, &text, &length) < 0) return "";
        try { return Marshal.PtrToStringUni(text, (int)length); }
        finally { Marshal.FreeCoTaskMem(text); }
    }
}
