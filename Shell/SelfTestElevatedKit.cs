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

            // KSH-SEC-01: startup hooks are off in the runtime, and an injection variable stops an elevated mode.
            bool hooksOff = AppContext.TryGetSwitch("System.StartupHookProvider.IsSupported", out bool supported) && !supported;
            string[] injected = ElevatedStart.InjectedVariables(new System.Collections.Hashtable
            {
                ["DOTNET_STARTUP_HOOKS"] = @"C:\evil.dll", ["COR_PROFILER_PATH"] = "x", ["DOTNET_ROOT_X64"] = "y", ["PATH"] = "z",
                ["DOTNET_GCPath"] = @"C:\evil.dll", ["DOTNET_gcServer"] = "1",
            });
            bool refused = false;
            Environment.SetEnvironmentVariable("DOTNET_STARTUP_HOOKS", @"C:\evil.dll");
            try { ElevatedStart.RefuseInjectedEnvironment(); }
            catch (SecurityException) { refused = true; }
            finally { Environment.SetEnvironmentVariable("DOTNET_STARTUP_HOOKS", null); }
            // The elevated switches enter through ElevatedStart before doing anything. The variable is a
            // profiler switch set to 0, which the runtime ignores, so only the refusal can stop the child.
            bool wired = App.EntersElevatedMode("/remove-machine-conflict", elevated: false)
                && App.EntersElevatedMode("/install-printscreen-helper", elevated: false)
                && App.EntersElevatedMode("/remove-printscreen-helper", elevated: false)
                && App.EntersElevatedMode("/install-camera", elevated: false)
                && App.EntersElevatedMode("/silent", elevated: true) && !App.EntersElevatedMode("/silent", elevated: false)
                && App.EntersElevatedMode("/uninstall", elevated: true) && App.EntersElevatedMode("/uninstall-silent", elevated: true)
                && !App.EntersElevatedMode("/uninstall", elevated: false) && !App.EntersElevatedMode("--selftest-x", elevated: true);
            // Only the injected run is started: a clean elevated run of this switch would really remove
            // an all-users install. The refusal names the variable, which no other failure does.
            var start = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, "/remove-machine-conflict")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
            start.Environment["COR_ENABLE_PROFILING"] = "0";
            int injectedExit;
            string error;
            using (var child = System.Diagnostics.Process.Start(start)!)
            {
                error = child.StandardError.ReadToEnd();
                if (!child.WaitForExit(60000)) child.Kill();
                injectedExit = child.HasExited ? child.ExitCode : -1;
            }
            bool childRefused = injectedExit == KillerFamily.Deployment.InstallerExitCodes.SecurityRejected
                && error.Contains("COR_ENABLE_PROFILING", StringComparison.Ordinal);
            report.Add($"startup_hooks_off={hooksOff}; injected={string.Join(",", injected.OrderBy(v => v))}; refused={refused}; "
                + $"switches_guarded={wired}; child_exit_injected={injectedExit}; child_refusal_named={childRefused}");
            if (!hooksOff || injected.Length != 4 ||!refused || !wired || !childRefused)
                throw new InvalidOperationException("Elevated modes accept runtime injection.");

            // KSH-SEC-02: the silent install copies the mapped running image, never the path it started from.
            string target = Path.Combine(folder, "installed", "KillerShot.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            ExecutableDeployment.InstallRunningImage(target, requireSignature: false);
            bool same;
            using (var image = ExecutableDeployment.OpenRunningImage())
            using (var copy = File.OpenRead(target))
                same = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(image))
                    == Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(copy));
            // The silent install's own copy step: the staged copy is the held image, and a signed
            // install of this unsigned build is refused and leaves nothing behind.
            string staged = Path.Combine(folder, "silent", ".copy.verify");
            Directory.CreateDirectory(Path.GetDirectoryName(staged)!);
            bool stagedSame = App.StageRunningImage(staged, requireSignature: false);
            using (var image = ExecutableDeployment.OpenRunningImage())
            using (var copy = File.OpenRead(staged))
                stagedSame &= Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(image))
                    == Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(copy));
            File.Delete(staged);
            bool unsignedRefused = CodeSignature.GetSignerInfo().valid
                || (!App.StageRunningImage(staged, requireSignature: true) && !File.Exists(staged));
            report.Add($"running_image_installed={same}; silent_copy_is_running_image={stagedSame}; unsigned_image_refused={unsignedRefused}");
            if (!same || !stagedSame || !unsignedRefused) throw new InvalidOperationException("The installed copy is not the verified running image.");
            code = 0;
        }
        catch (Exception ex) { report.Add("FAIL " + ex.GetType().Name + ": " + ex.Message); }
        File.WriteAllLines(Path.Combine(folder, "elevated-kit.txt"), report.Append(code == 0 ? "PASS" : "FAIL"));
        Environment.Exit(code);
        return true;
    }
}
