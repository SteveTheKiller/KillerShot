using System.Diagnostics;
using KillerShot.Capture;

namespace KillerShot.Video;

/// <summary>
/// One sound device for a Linux recording: the default playback device's monitor (what Windows calls
/// loopback) or the default microphone, read through GStreamer's pulsesrc, which PipeWire and
/// PulseAudio both serve. The child process writes 48 kHz stereo 16-bit sound to a pipe; a reader
/// thread turns it into floats for the shared mixer in AudioCapture, which drains it as WASAPI's is.
/// </summary>
internal sealed class PulseSource : IAudioCaptureSource
{
    private readonly bool _loopback;
    private readonly Queue<float> _buffer = new();
    private readonly object _lock = new();
    private Process? _gst;
    private Thread? _reader;
    private volatile bool _stop;
    private volatile Exception? _error;

    public PulseSource(bool loopback) => _loopback = loopback;

    public Exception? Error => _error;

    public int Buffered { get { lock (_lock) return _buffer.Count / AudioCapture.Channels; } }

    public void Start()
    {
        string name = _loopback ? "System audio" : "Microphone";
        if (!Gst.Has("pulsesrc"))
            throw new InvalidOperationException(name + " recording needs GStreamer's pulsesrc. Install gstreamer1.0-plugins-good and gstreamer1.0-pulseaudio.");
        var start = new ProcessStartInfo("gst-launch-1.0") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        var args = new List<string> { "-q", "pulsesrc" };
        if (_loopback) args.Add("device=@DEFAULT_MONITOR@");
        args.AddRange(["do-timestamp=true", "!", "audioconvert", "!", "audioresample", "!",
            $"audio/x-raw,format=S16LE,rate={AudioCapture.Rate},channels={AudioCapture.Channels},layout=interleaved", "!", "fdsink", "fd=1", "sync=false"]);
        foreach (var a in args) start.ArgumentList.Add(a);
        _gst = Process.Start(start) ?? throw new InvalidOperationException(name + " capture could not start.");
        _gst.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) Console.Error.WriteLine("KillerShot: pulsesrc: " + e.Data); };
        _gst.BeginErrorReadLine();
        _reader = new Thread(Read) { IsBackground = true, Name = _loopback ? "KillerShot loopback" : "KillerShot microphone" };
        _reader.Start();
    }

    private void Read()
    {
        var stream = _gst!.StandardOutput.BaseStream;
        var bytes = new byte[AudioCapture.Rate / 50 * AudioCapture.Channels * 2];
        int carry = 0;
        try
        {
            while (!_stop)
            {
                int n = stream.Read(bytes, carry, bytes.Length - carry);
                if (n <= 0)
                {
                    if (!_stop) _error = new InvalidOperationException((_loopback ? "System audio" : "Microphone") + " capture stopped.");
                    return;
                }
                int have = carry + n, whole = have & ~1;
                lock (_lock)
                {
                    for (int i = 0; i < whole; i += 2) _buffer.Enqueue((short)(bytes[i] | bytes[i + 1] << 8) / 32768f);
                    while (_buffer.Count > AudioCapture.Rate * AudioCapture.Channels / 2) _buffer.Dequeue();
                }
                carry = have - whole;
                if (carry > 0) bytes[0] = bytes[whole];
            }
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException) { }
    }

    /// <summary>Adds up to <paramref name="frames"/> frames into <paramref name="mix"/>,
    /// silence where the device delivered nothing. A null mix only discards.</summary>
    public void Drain(int frames, float[]? mix)
    {
        lock (_lock)
        {
            long want = Math.Min((long)frames, _buffer.Count / AudioCapture.Channels) * AudioCapture.Channels;
            for (long i = 0; i < want; i++)
            {
                float v = _buffer.Dequeue();
                if (mix != null) mix[i] += v;
            }
        }
    }

    public void Stop()
    {
        _stop = true;
        try { if (_gst is { HasExited: false }) _gst.Kill(); } catch (InvalidOperationException) { }
        _reader?.Join(2000);
    }

    public void Dispose()
    {
        Stop();
        _gst?.Dispose();
    }
}
