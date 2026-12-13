using System.IO;
using System.Security.Cryptography;
using Microsoft.Win32;

namespace KillerShot.Services
{
    /// <summary>
    /// KillerShot.Camera.dll (Camera/), the part of the KillerShot camera that Windows runs in its own
    /// camera service. The service starts under another account and looks the DLL up in the machine's
    /// registry, so it goes in Program Files\KillerShot with administrator permission: an all-users
    /// install puts it there, and any other copy asks once, the first time the camera is started
    /// (App.OfferCamera). KillerShot.exe carries the DLL as a resource.
    /// </summary>
    internal static class CameraSetup
    {
        internal const string FileName = "KillerShot.Camera.dll";
        /// <summary>CLSID_KillerShotCamera in Camera/shared.h.</summary>
        internal const string ClassId = "{07B65023-680B-4E42-B2F1-563623D170BB}";
        private const string ResourceName = "KillerShot.Camera.dll";
        private const string MachineClasses = @"SOFTWARE\Classes\CLSID";

        internal static string InstalledPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "KillerShot", FileName);

        /// <summary>Whether Windows can start the camera this KillerShot carries. An older one counts
        /// as missing, so an update that changes the camera asks to install it again.</summary>
        internal static bool IsReady
        {
            get
            {
                try
                {
                    using var classes = Registry.LocalMachine.OpenSubKey(MachineClasses);
                    return IsInstalled(InstalledPath, classes);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return false; }
            }
        }

        internal static bool IsInstalled(string target, RegistryKey? classes)
        {
            using var server = classes?.OpenSubKey(ClassId + @"\InprocServer32");
            return string.Equals(server?.GetValue(null) as string, target, StringComparison.OrdinalIgnoreCase)
                && File.Exists(target) && Same(target);
        }

        internal static void Install()
        {
            using var classes = Registry.LocalMachine.CreateSubKey(MachineClasses);
            Install(InstalledPath, classes, requireSignature: true);
        }

        /// <summary>Writes the DLL through a temporary file in the same folder, which must carry a valid
        /// signature before it takes its place, and only then tells Windows about it.</summary>
        internal static void Install(string target, RegistryKey classes, bool requireSignature)
        {
            string folder = Path.GetDirectoryName(target)!;
            Directory.CreateDirectory(folder);
            string temp = Path.Combine(folder, "." + Guid.NewGuid().ToString("N") + ".camera");
            try
            {
                using (var source = Carried())
                using (var copy = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    source.CopyTo(copy);
                if (requireSignature && !CodeSignature.GetOwnImageSigner(temp).valid)
                    throw new System.Security.SecurityException("The camera has no valid signature.");
                if (!File.Exists(target) || !Same(target))
                {
                    Clear(target);
                    File.Move(temp, target);
                }
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            }
            using var key = classes.CreateSubKey(ClassId);
            key.SetValue(null, "KillerShot camera");
            using var server = key.CreateSubKey("InprocServer32");
            server.SetValue(null, target);
            server.SetValue("ThreadingModel", "Both");
        }

        internal static void Remove()
        {
            using var classes = Registry.LocalMachine.OpenSubKey(MachineClasses, writable: true);
            Remove(InstalledPath, classes);
        }

        internal static void Remove(string target, RegistryKey? classes)
        {
            classes?.DeleteSubKeyTree(ClassId, throwOnMissingSubKey: false);
            Clear(target);
        }

        /// <summary>Takes the DLL out of its place. While an app is using a camera, Windows' camera
        /// service can hold the file. Stopping the service would cut that app off, so the file is moved
        /// aside instead, which Windows allows, and goes at the next restart.</summary>
        private static void Clear(string target)
        {
            if (!File.Exists(target)) return;
            try { File.Delete(target); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                string aside = Path.Combine(Path.GetDirectoryName(target)!, "." + Guid.NewGuid().ToString("N") + ".camera");
                File.Move(target, aside);
                DeferredUninstall.ScheduleRemoval(aside);
            }
        }

        private static Stream Carried() => typeof(CameraSetup).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new FileNotFoundException("This build of KillerShot does not carry the camera.");

        private static bool Same(string file)
        {
            using var carried = Carried();
            using var installed = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return carried.Length == installed.Length && SHA256.HashData(carried).AsSpan().SequenceEqual(SHA256.HashData(installed));
        }
    }
}
