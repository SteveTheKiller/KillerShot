namespace KillerShot;

/// <summary>
/// The parts of App.Installation.cs that the rest of the app calls. On Windows they install the
/// Print Screen helper and the virtual camera through a permission prompt. On Linux a package
/// installs KillerShot, Print Screen needs no helper for elevated windows, and the camera is
/// v4l2loopback, so there is nothing to install from inside the app.
/// </summary>
public partial class App
{
    /// <summary>Windows asks to put the Print Screen helper in Program Files so the key works over
    /// windows run as administrator. Linux has no such split.</summary>
    internal static void OfferPrintScreenHelper() { }

    /// <summary>Nothing to install first; starting the camera reports what is missing itself
    /// (Linux/Platform/SceneCamera.Linux.cs).</summary>
    internal static bool OfferCamera(Window owner, out bool failed)
    {
        failed = false;
        return true;
    }
}
