using System.IO;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace KillerShot.Services;

/// <summary>
/// Linux's side of the album change signal. Windows names an event per album; .NET has no named events
/// on Linux, so each process watching an album binds its own datagram socket in a per-user folder named
/// after the album, and a writer sends one byte to every socket there. A socket nobody answers on belongs
/// to a process that is gone, and the writer removes it.
/// </summary>
internal static partial class CaptureLibrary
{
    private static ExternalAlbumChanges? _externalChanges;

    /// <summary>$XDG_RUNTIME_DIR/KillerShot/&lt;album&gt;, the person's own 0700 folder. Socket paths
    /// are limited to 107 bytes, so the album part is half of the path's hash.</summary>
    private static string ChangeFolder
    {
        get
        {
            string runtime = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } dir ? dir : Path.GetTempPath();
            string album = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(FilePath))), 0, 16);
            return Path.Combine(runtime, "KillerShot", album);
        }
    }

    private static void ObserveExternalChanges()
    {
        lock (_gate)
        {
            if (_db == null || !BackgroundWork || _externalChanges != null) return;
            try { _externalChanges = new ExternalAlbumChanges(ChangeFolder); }
            catch (Exception error) when (error is IOException or SocketException or UnauthorizedAccessException)
            {
                System.Diagnostics.Trace.TraceWarning("Album change watching failed: {0}", error.Message);
            }
        }
    }

    private static void NotifyExternalChange()
    {
        try
        {
            string folder = ChangeFolder;
            if (!Directory.Exists(folder)) return;
            using var sender = new Socket(AddressFamily.Unix, SocketType.Dgram, ProtocolType.Unspecified);
            foreach (string socket in Directory.EnumerateFiles(folder, "*.sock"))
            {
                try { sender.SendTo([1], new UnixDomainSocketEndPoint(socket)); }
                catch (SocketException error) when (error.SocketErrorCode is SocketError.ConnectionRefused or SocketError.AddressNotAvailable)
                {
                    try { File.Delete(socket); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
            }
        }
        catch (Exception error) { System.Diagnostics.Trace.TraceWarning("Album change notification failed: {0}", error.Message); }
    }

    private sealed class ExternalAlbumChanges : IDisposable
    {
        private readonly Socket _socket;
        private readonly string _path;

        internal ExternalAlbumChanges(string folder)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(folder)!, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            _path = Path.Combine(folder, $"{Environment.ProcessId}-{Guid.NewGuid():N}"[..20] + ".sock");
            _socket = new Socket(AddressFamily.Unix, SocketType.Dgram, ProtocolType.Unspecified);
            _socket.Bind(new UnixDomainSocketEndPoint(_path));
            new Thread(Listen) { IsBackground = true, Name = "Album changes" }.Start();
        }

        private void Listen()
        {
            var buffer = new byte[16];
            while (true)
            {
                try { _socket.Receive(buffer); }
                catch (Exception error) when (error is SocketException or ObjectDisposedException) { return; }
                lock (_gate)
                {
                    if (!ReferenceEquals(_externalChanges, this) || _db == null) continue;
                    ClearThumbCache();
                }
                RaiseChanged();
                StartOcr();
                StartQrReading();
            }
        }

        public void Dispose()
        {
            _socket.Dispose();
            try { File.Delete(_path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
