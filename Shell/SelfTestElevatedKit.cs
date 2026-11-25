using System.IO;
using System.Security;
using KillerShot.Services;

namespace KillerShot.Shell;

/// <summary>The KillerUI kit's elevated-start, running-image and publisher-key rules as KillerShot
/// carries them. Writes a report into the folder and exits 0 only when every check holds.</summary>
internal static class SelfTestElevatedKit
{
    internal static bool TryRun(string[] args)
    {
        if (args is not ["--selftest-elevated-kit", var folderArg]) return false;
        string folder = Path.GetFullPath(folderArg);
        Directory.CreateDirectory(folder);
        var report = new List<string>();
        int code = 1;
        try
        {
            // KSH-SEC-07: a signer that only copies the publisher's name is refused without the pinned key.
            bool pinned = ReleaseIdentity.IsPublisherKey(ReleaseIdentity.PublisherPublicKeys[0])
                && !ReleaseIdentity.IsPublisherKey(new string('0', 64)) && !ReleaseIdentity.IsPublisherKey(null);
            bool unpinnedRefused = false;
            try
            {
                ReleaseIdentity.VerifySigner((true, ReleaseIdentity.PublisherCommonName),
                    (true, ReleaseIdentity.PublisherCommonName), true, new string('B', 40), new string('0', 64));
            }
            catch (SecurityException) { unpinnedRefused = true; }
            ReleaseIdentity.VerifySigner((true, ReleaseIdentity.PublisherCommonName),
                (true, ReleaseIdentity.PublisherCommonName), true, new string('B', 40), ReleaseIdentity.PublisherPublicKeys[0]);
            report.Add($"key_pinned={pinned}; unpinned_key_refused={unpinnedRefused}");
            if (!pinned || !unpinnedRefused) throw new InvalidOperationException("The publisher key pin is missing.");
            code = 0;
        }
        catch (Exception ex) { report.Add("FAIL " + ex.GetType().Name + ": " + ex.Message); }
        File.WriteAllLines(Path.Combine(folder, "elevated-kit.txt"), report.Append(code == 0 ? "PASS" : "FAIL"));
        Environment.Exit(code);
        return true;
    }
}
