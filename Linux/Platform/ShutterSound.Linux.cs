using System.IO;
using System.Runtime.InteropServices;

namespace KillerShot.Services;

/// <summary>
/// The shutter click on Linux, played through libcanberra, the desktop's own event-sound library,
/// so it goes to whatever sound server the desktop runs. libcanberra plays files only, so the
/// synthesized click is written once to the user's cache. A desktop without libcanberra stays silent.
/// </summary>
internal static partial class ShutterSound
{
    private const string Library = "libcanberra.so.0";
    private static nint _context;
    private static string? _file;

    private static void PlayThroughDesktop(byte[] wav)
    {
        if (_file == null || !File.Exists(_file))
        {
            string cache = Environment.GetEnvironmentVariable("XDG_CACHE_HOME") is { Length: > 0 } set
                ? set : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache");
            string folder = Path.Combine(cache, "KillerShot");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "shutter.wav");
            File.WriteAllBytes(path, wav);
            _file = path;
        }
        // One context for the whole run: the sound plays after this returns, so it must outlive the call.
        if (_context == 0 && ca_context_create(out _context) != 0) { _context = 0; return; }
        if (ca_proplist_create(out nint properties) != 0) return;
        try
        {
            ca_proplist_sets(properties, "media.filename", _file);
            ca_proplist_sets(properties, "media.role", "event");
            ca_proplist_sets(properties, "event.description", "Capture taken");
            ca_context_play_full(_context, 0, properties, 0, 0);
        }
        finally { ca_proplist_destroy(properties); }
    }

    [DllImport(Library)] private static extern int ca_context_create(out nint context);
    [DllImport(Library)] private static extern int ca_proplist_create(out nint properties);
    [DllImport(Library)] private static extern int ca_proplist_destroy(nint properties);
    [DllImport(Library, CharSet = CharSet.Ansi)]
    private static extern int ca_proplist_sets(nint properties, [MarshalAs(UnmanagedType.LPUTF8Str)] string key, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);
    [DllImport(Library)] private static extern int ca_context_play_full(nint context, uint id, nint properties, nint callback, nint userdata);
}
