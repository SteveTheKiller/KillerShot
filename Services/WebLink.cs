using System.Diagnostics;

namespace KillerShot.Services
{
    /// <summary>Hands a URL to the default browser.</summary>
    internal static class WebLink
    {
        /// <summary>What opens the page. A test puts its own here, so no browser comes up on somebody's screen.</summary>
        internal static Action<string> Opener { get; set; } = url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

        internal static void Open(string url)
        {
            try { Opener(url); }
            catch { /* no browser available */ }
        }
    }
}
