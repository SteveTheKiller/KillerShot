using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace KillerShot.Services;

/// <summary>
/// Linux's side of the SQLCipher bootstrap. The package installs libe_sqlcipher.so next to the app, so
/// nothing is extracted; the SQLitePCLRaw provider's "e_sqlcipher" import resolves to that file by its
/// full path and nothing else, as the Windows side loads its verified copy by full path. Must run before
/// SQLitePCL.raw.SetProvider - see the CaptureLibrary static constructor. Thread-safe.
/// </summary>
internal static class SqlCipherBootstrap
{
    private const string LibraryName = "e_sqlcipher", FileName = "libe_sqlcipher.so";

    private static readonly object _gate = new();
    private static volatile bool _ready;
    private static IntPtr _handle;

    /// <summary>The Windows side's extraction cache for tests. Nothing is extracted on Linux, so it is unused.</summary>
    internal static void UseCacheFolderForTests(string folder)
    {
        lock (_gate)
            if (_ready) throw new InvalidOperationException("The native provider is already loaded.");
    }

    public static void EnsureLoaded()
    {
        if (_ready) return;
        lock (_gate)
        {
            if (_ready) return;
            string path = Path.Combine(AppContext.BaseDirectory, FileName);
            if (!File.Exists(path))
                throw new InvalidOperationException("The SQLCipher native library is missing from the app folder.");
            _handle = NativeLibrary.Load(path);
            NativeLibrary.SetDllImportResolver(typeof(SQLitePCL.SQLite3Provider_e_sqlcipher).Assembly, Resolve);
            _ready = true;
        }
    }

    private static IntPtr Resolve(string name, Assembly assembly, DllImportSearchPath? searchPath) =>
        name == LibraryName ? _handle : IntPtr.Zero;
}
