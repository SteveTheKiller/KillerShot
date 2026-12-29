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

    /// <summary>What the running app answers a command with, so "record-stop" can say that nothing was being recorded.</summary>
    internal const string Recording = "recording", Idle = "idle";
    private const string Delivered = "delivered";

    /// <summary>Opens every request in the queue. <paramref name="state"/> is read as each one arrives, before it runs, and goes
    /// back to whoever sent it.</summary>
    public void Drain(Action<string> open, Func<string?>? state = null)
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
                    byte[] answer = Encoding.UTF8.GetBytes(state?.Invoke() ?? Delivered);
                    OutputFiles.WriteAtomic(request + ".ack", true, stream => stream.Write(answer));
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

    /// <summary>Sends one request and returns the state the running app was in, or null from a version that doesn't tell.</summary>
    public async Task<string?> SendAsync(string path, string wakeName, TimeSpan timeout)
    {
        string request = Publish(path);
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < timeout)
        {
            if (File.Exists(request + ".ack")) return TakeAnswer(request);
            Wake(wakeName);
            await Task.Delay(50);
        }
        // Withdraw the request, so a retry is not delivered twice once the app catches up. An app
        // that already took it has written the acknowledgment first: that counts as delivered.
        if (File.Exists(request + ".ack")) return TakeAnswer(request);
        try { File.Delete(request); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        if (File.Exists(request + ".ack")) return TakeAnswer(request);
        throw new TimeoutException("The running KillerShot did not confirm delivery in time, so the request was withdrawn.");
    }

    private static string? TakeAnswer(string request)
    {
        string answer = File.ReadAllText(request + ".ack");
        File.Delete(request + ".ack");
        return answer is Recording or Idle ? answer : null;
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
    internal static string WakeSocketPath(string wakeName) => Path.Combine(RuntimeFolder, wakeName.Replace('\\', '-') + ".sock");

    /// <summary>Linux's socket folder: $XDG_RUNTIME_DIR/KillerShot, or without one (su shells, some X11
    /// sessions, cron) ~/.cache/KillerShot/run, never a name in the shared /tmp that another account could
    /// make first.</summary>
    internal static string RuntimeFolder => Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } dir
        ? Path.Combine(dir, "KillerShot")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "KillerShot", "run");

    /// <summary>Makes a socket folder only this account can use. Setting the mode fails on a folder
    /// another account owns, and a link in its place is refused, so the sockets are never bound there.</summary>
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    internal static void MakePrivateFolder(string folder)
    {
        const UnixFileMode owner = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        var made = Directory.CreateDirectory(folder, owner);
        if (made.LinkTarget != null) throw new UnauthorizedAccessException(folder + " is a link, not a folder.");
        File.SetUnixFileMode(folder, owner);
    }
}
