using System.IO;

namespace KillerShot.Shell;

/// <summary>
/// Whether this is a machine kept for tests. A few self-tests open menus and windows, or take the mouse and keyboard, so they
/// refuse to run on a PC somebody works on. A test machine says so itself, with a file that has to be put there by hand.
/// </summary>
internal static class SelfTestMachine
{
    internal static readonly string Marker =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "killer-test-machine");

    internal static bool IsMarked => File.Exists(Marker);
}
