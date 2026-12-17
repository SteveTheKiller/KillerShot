using System.IO;
using System.Diagnostics;
using System.Text;

namespace KillerShot.Services;

internal sealed class ImageOpenRequests(string folder)
{
    private bool _draining;
    public bool IsDraining => _draining;
    public bool HasPending => Directory.Exists(folder) && Directory.EnumerateFiles(folder, "*.request").Any();

    public string Publish(string path)
    {
        Directory.CreateDirectory(folder);
        string request = Path.Combine(folder, $"{DateTime.UtcNow.Ticks:D19}-{Guid.NewGuid():N}.request");
        OutputFiles.WriteAtomic(request, false, stream => stream.Write(Encoding.UTF8.GetBytes(path)));
        return request;
    }

    public void Drain(Action<string> open)
    {
        if (_draining || !Directory.Exists(folder)) return;
        _draining = true;
        try
        {
            foreach (string acknowledgment in Directory.EnumerateFiles(folder, "*.ack"))
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(acknowledgment) < DateTime.UtcNow.AddMinutes(-1))
                        File.Delete(acknowledgment);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
            // Process every queued request in timestamp/ID order. Keep dirty-document prompts
            // serialized even when a modal prompt pumps another wake callback.
            // A request whose open fails is still retired, so it cannot sit first in the queue
            // forever and starve every later request; the first failure is rethrown afterwards.
            Exception? failure = null;
            for (int count = 0; count < 64; count++)
            {
                string? request = Directory.EnumerateFiles(folder, "*.request").Order(StringComparer.Ordinal).FirstOrDefault();
                if (request == null) break;
                try
                {
                    string path = File.ReadAllText(request);
                    OutputFiles.WriteAtomic(request + ".ack", true, stream => stream.Write("delivered"u8));
                    open(path);
                }
                catch (Exception error) { failure ??= error; }
                finally
                {
                    try { File.Delete(request); }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException) { failure ??= error; }
                }
                if (File.Exists(request)) break;
            }
            if (failure != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
        }
        finally { _draining = false; }
    }

    public async Task SendAsync(string path, string wakeName, TimeSpan timeout)
    {
        string request = Publish(path);
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < timeout)
        {
            if (File.Exists(request + ".ack"))
            {
                File.Delete(request + ".ack");
                return;
            }
            Wake(wakeName);
            await Task.Delay(50);
        }
        // Withdraw the request, so a retry is not delivered twice once the app catches up. An app
        // that already took it has written the acknowledgment first: that counts as delivered.
        if (File.Exists(request + ".ack")) { File.Delete(request + ".ack"); return; }
        try { File.Delete(request); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        if (File.Exists(request + ".ack")) { File.Delete(request + ".ack"); return; }
        throw new TimeoutException("The running KillerShot did not confirm delivery in time, so the request was withdrawn.");
    }

    /// <summary>Nudges the running app to read its requests. Windows sets a named event; Linux has
    /// none, so the running app listens on a datagram socket named after the wake instead.</summary>
    private static void Wake(string wakeName)
    {
        if (OperatingSystem.IsWindows())
        {
            try { using var wake = EventWaitHandle.OpenExisting(wakeName); wake.Set(); }
            catch (WaitHandleCannotBeOpenedException) { }
            return;
        }
        try
        {
            using var socket = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.Unix, System.Net.Sockets.SocketType.Dgram, System.Net.Sockets.ProtocolType.Unspecified);
            socket.SendTo([1], new System.Net.Sockets.UnixDomainSocketEndPoint(WakeSocketPath(wakeName)));
        }
        catch (System.Net.Sockets.SocketException) { }
    }

    /// <summary>Linux's wake socket, in the person's own runtime folder.</summary>
    internal static string WakeSocketPath(string wakeName)
    {
        string runtime = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } dir ? dir : Path.GetTempPath();
        return Path.Combine(runtime, "KillerShot", wakeName.Replace('\\', '-') + ".sock");
    }
}
