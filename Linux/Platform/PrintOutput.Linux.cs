using System.Windows.Media.Imaging;

namespace KillerShot.Services;

/// <summary>Linux's printing. The desktop's Print portal (org.freedesktop.portal.Print) gives the
/// system print dialog; until it is wired in, Print says so and every caller reports the failure.</summary>
internal static class PrintOutput
{
    /// <summary>Replaces the print path in self-tests.</summary>
    internal static Func<BitmapSource, string, bool>? PrintOverride { get; set; }

    public static bool Print(BitmapSource picture, string jobName)
    {
        if (PrintOverride is { } print) return print(picture, jobName);
        throw new PlatformNotSupportedException("Printing is not in the Linux app yet.");
    }
}
