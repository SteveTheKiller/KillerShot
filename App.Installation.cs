using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using KillerShot.Services;
using Microsoft.Win32;

// Every DllImport in KillerShot names a Windows DLL, so none is looked for beside the exe, where a
// planted copy would load. SQLCipher's native library is loaded by full path (SqlCipherBootstrap).
[assembly: System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]

namespace KillerShot
{
    public partial class App
    {
        private const string RegKey = @"Software\KillerShot";
        private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\KillerShot";
        private static readonly string AppName = "KillerShot";
        private static readonly string ExeName = "KillerShot.exe";
        // The Print Screen helper (Services/PrintScreenHelper.cs) and the camera
        // (Services/CameraSetup.cs) sit beside the exe in an all-users install.
        private static readonly string[] InstalledFiles = { ExeName, PrintScreenHelper.FileName, CameraSetup.FileName };

        private static readonly string InstallDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName);
        private static readonly string InstallExe = Path.Combine(InstallDir, ExeName);
        // Machine-wide target, used by /silent with admin rights (winget, choco, RMM tools).
        private static readonly string MachineInstallDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), AppName);
        private static readonly string MachineInstallExe = Path.Combine(MachineInstallDir, ExeName);
        private static readonly string StartMenuDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName);
        private static readonly string StartMenuLnk = Path.Combine(StartMenuDir, AppName + ".lnk");
        private static readonly string DesktopLnk = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk");
        private static readonly string CommonDesktopLnk = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), AppName + ".lnk");

        /// <summary>Runs /silent, /uninstall, /uninstall-silent or /remove-machine-conflict.
        /// False for any other first argument.</summary>
        private static bool TryRunInstallSwitch(string[] args, out int exitCode)
        {
            exitCode = 0;
            string first = args[0];
            if (EntersElevatedMode(first, KillerFamily.Deployment.InstallerExitCodes.IsElevated()))
            {
                // Before anything is read or installed as administrator: no runtime injection
                // variables, and native DLLs without a full path load only from System32.
                try { ElevatedStart.Enter(); }
                catch (Exception error)
                {
                    Console.Error.WriteLine(error.Message);
                    exitCode = KillerFamily.Deployment.InstallerExitCodes.FromException(error);
                    return true;
                }
            }
            if (string.Equals(first, "/silent", StringComparison.OrdinalIgnoreCase))
            {
                exitCode = DoSilentInstall(args.Skip(1).Contains("/desktop", StringComparer.OrdinalIgnoreCase));
                return true;
            }
            bool uninstall = string.Equals(first, "/uninstall", StringComparison.OrdinalIgnoreCase);
            bool silent = string.Equals(first, "/uninstall-silent", StringComparison.OrdinalIgnoreCase);
            if (uninstall || silent)
            {
                if (!silent) InitializeKit();
                exitCode = args.Length <= 2 ? Uninstall(silent, args.Length == 2 ? args[1] : null)
                    : KillerFamily.Deployment.InstallerExitCodes.SecurityRejected;
                return true;
            }
            if (string.Equals(first, "/remove-machine-conflict", StringComparison.OrdinalIgnoreCase))
            {
                exitCode = RemoveMachineInstallConflict();
                return true;
            }
            if (string.Equals(first, "/install-printscreen-helper", StringComparison.OrdinalIgnoreCase))
            {
                exitCode = InstallPrintScreenHelper();
                return true;
            }
            if (string.Equals(first, "/install-camera", StringComparison.OrdinalIgnoreCase))
            {
                exitCode = InstallCamera();
                return true;
            }
            if (string.Equals(first, "/remove-printscreen-helper", StringComparison.OrdinalIgnoreCase))
            {
                exitCode = RemovePrintScreenHelper();
                return true;
            }
            return false;
        }

        /// <summary>Whether <paramref name="first"/> starts a mode that runs as administrator: the
        /// switches that only work elevated, and a silent install or an uninstall when elevated.</summary>
        internal static bool EntersElevatedMode(string first, bool elevated)
        {
            static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
            if (Is(first, "/remove-machine-conflict") || Is(first, "/install-printscreen-helper")
                || Is(first, "/remove-printscreen-helper") || Is(first, "/install-camera"))
                return true;
            return elevated && (Is(first, "/silent") || Is(first, "/uninstall") || Is(first, "/uninstall-silent"));
        }

        /// <summary>
        /// /install-printscreen-helper, run elevated from the Print Screen switch: puts the helper in
        /// Program Files\KillerShot so a per-user or portable copy can catch Print Screen over
        /// windows run as administrator too. Only a signed KillerShot.exe may do it.
        /// </summary>
        private static int InstallPrintScreenHelper()
        {
            try
            {
                if (!KillerFamily.Deployment.InstallerExitCodes.IsElevated())
                    return KillerFamily.Deployment.InstallerExitCodes.AccessDenied;
                if (!CodeSignature.OwnImageValid())
                    return KillerFamily.Deployment.InstallerExitCodes.SecurityRejected;
                PrintScreenHelper.Install(PrintScreenHelper.InstalledPath, requireSignature: true);
                return KillerFamily.Deployment.InstallerExitCodes.Success;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("The Print Screen helper was not installed: " + error.Message);
                return KillerFamily.Deployment.InstallerExitCodes.FromException(error);
            }
        }

        /// <summary>/install-camera, run elevated the first time the camera is started. Only a signed
        /// KillerShot.exe may do it.</summary>
        private static int InstallCamera()
        {
            try
            {
                if (!KillerFamily.Deployment.InstallerExitCodes.IsElevated())
                    return KillerFamily.Deployment.InstallerExitCodes.AccessDenied;
                if (!CodeSignature.OwnImageValid())
                    return KillerFamily.Deployment.InstallerExitCodes.SecurityRejected;
                using var lease = KillerFamily.Deployment.InstallerExitCodes.Acquire(AppName, MachineInstallDir);
                CameraSetup.Install();
                if (Environment.ProcessPath is { } exe) CameraSetup.AddUser(exe);
                return KillerFamily.Deployment.InstallerExitCodes.Success;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("The camera was not installed: " + error.Message);
                return KillerFamily.Deployment.InstallerExitCodes.FromException(error);
            }
        }

        /// <summary>/remove-printscreen-helper: takes out what a per-user copy put in Program Files,
        /// the Print Screen helper and the camera, unless an all-users install owns them.</summary>
        private static int RemovePrintScreenHelper()
        {
            try
            {
                if (!KillerFamily.Deployment.InstallerExitCodes.IsElevated())
                    return KillerFamily.Deployment.InstallerExitCodes.AccessDenied;
                if (!CodeSignature.OwnImageValid())
                    return KillerFamily.Deployment.InstallerExitCodes.SecurityRejected;
                using var lease = KillerFamily.Deployment.InstallerExitCodes.Acquire(AppName, MachineInstallDir);
                if (!Directory.Exists(MachineInstallDir)) return 0;
                using var pinned = InstallationFiles.PinDirectory(MachineInstallDir, mustExist: true);
                ExecutableDeployment.RemoveCompanionIfUnowned(MachineInstallExe, PrintScreenHelper.InstalledPath);
                // Other accounts' copies can still use the camera: it goes with the last of them.
                if (!File.Exists(MachineInstallExe) && Environment.ProcessPath is { } exe) CameraSetup.RemoveUser(exe);
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("The Print Screen helper could not be removed: " + error.Message);
                return KillerFamily.Deployment.InstallerExitCodes.FromException(error);
            }
        }

        /// <summary>
        /// A per-user uninstall removes the Print Screen helper from Program Files itself, while the
        /// installed exe still exists, so the hidden worker never needs elevation. Silent mode never
        /// prompts and leaves the helper for the receipt; a declined or failed prompt does the same.
        /// Returns the helper path when it stays behind, null when it is gone or not ours to remove.
        /// </summary>
        internal static string? RemoveHelperBeforeUserUninstall(bool silent, string helperPath, string machineExe, Action removeElevated)
        {
            if (!File.Exists(helperPath) || File.Exists(machineExe)) return null;
            if (silent) return helperPath;
            try { removeElevated(); }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException
                or UnauthorizedAccessException or System.Security.SecurityException) { }
            return File.Exists(helperPath) ? helperPath : null;
        }

        private static void RemovePerUserPrintScreenHelper()
        {
            if (File.Exists(MachineInstallExe)
                || (!File.Exists(PrintScreenHelper.InstalledPath) && !File.Exists(CameraSetup.InstalledPath))) return;
            if (!CodeSignature.GetSignerInfo().valid)
                throw new System.Security.SecurityException("The uninstall helper has no valid signature.");
            ElevatedStart.RefuseInjectedEnvironment();
            using var child = Process.Start(new ProcessStartInfo(Process.GetCurrentProcess().MainModule!.FileName,
                "/remove-printscreen-helper")
            {
                UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System)
            }) ?? throw new IOException("The Print Screen helper cleanup did not start.");
            if (!child.WaitForExit(30000))
                throw new System.ComponentModel.Win32Exception(KillerFamily.Deployment.InstallerExitCodes.Busy,
                    "The Print Screen helper cleanup has not finished.");
            if (child.ExitCode != 0) throw new System.ComponentModel.Win32Exception(child.ExitCode,
                "The Print Screen helper cleanup failed. Retry uninstall to finish removal.");
        }

        /// <summary>
        /// Called when the Print Screen switch is turned on. If the helper is not in Program Files
        /// yet, asks once whether to put it there, so Print Screen also works over windows run as
        /// administrator. Declining keeps the switch on for every other window. An unsigned
        /// development build cannot install it and does not ask.
        /// </summary>
        internal static void OfferPrintScreenHelper()
        {
            if (!PrintScreenKey.Enabled || PrintScreenHelper.IsInstalled || !CodeSignature.GetSignerInfo().valid) return;
            var dialog = new Controls.ConfirmDialog(LocaleManager.Loc("Str_CS_PrintScreenKey"),
                LocaleManager.Loc("Str_CS_PrintScreenHelperOffer"),
                LocaleManager.Loc("Str_CS_PrintScreenHelperInstall"), LocaleManager.Loc("Str_Btn_Cancel"));
            if (Current.MainWindow?.IsVisible == true) dialog.Owner = Current.MainWindow;
            else
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                dialog.ShowInTaskbar = true;
            }
            dialog.ShowDialog();
            if (dialog.Confirmed && RunElevatedPrintScreenHelperInstall()) Instance.Tray?.RegisterShortcuts();
        }

        /// <summary>Runs /install-printscreen-helper through a permission prompt and waits for it.
        /// False when it was declined or failed.</summary>
        internal static bool RunElevatedPrintScreenHelperInstall() =>
            RunElevatedSwitch("/install-printscreen-helper") && PrintScreenHelper.IsInstalled;

        /// <summary>Called when the camera is started. The first time, asks once whether to install it
        /// and goes through a permission prompt. False when it was declined or failed, and
        /// <paramref name="failed"/> tells the two apart.</summary>
        internal static bool OfferCamera(Window owner, out bool failed)
        {
            failed = false;
            if (CameraSetup.IsReady) return true;
            var dialog = new Controls.ConfirmDialog(LocaleManager.Loc("Str_Scene_CameraName"),
                LocaleManager.Loc("Str_Scene_CameraOffer"),
                LocaleManager.Loc("Str_Scene_CameraInstall"), LocaleManager.Loc("Str_Btn_Cancel")) { Owner = owner };
            dialog.ShowDialog();
            if (!dialog.Confirmed) return false;
            failed = !RunElevatedSwitch("/install-camera") || !CameraSetup.IsReady;
            return !failed;
        }

        private static bool RunElevatedSwitch(string argument)
        {
            try
            {
                ElevatedStart.RefuseInjectedEnvironment();
                var psi = new ProcessStartInfo(Process.GetCurrentProcess().MainModule!.FileName, argument)
                {
                    UseShellExecute = true,
                    Verb = "runas",
                };
                using var p = Process.Start(psi);
                p?.WaitForExit();
                return p is not null && p.ExitCode == 0;
            }
            catch
            {
                // Declining the prompt throws Win32Exception 1223 (ERROR_CANCELLED).
                return false;
            }
        }
        // ============================================================
        // Install state
        // ============================================================

        /// <summary>True when this exe is running from somewhere other than an install location,
        /// i.e. it is the portable copy and could offer to install itself.</summary>
        internal static bool IsPortable()
        {
            try
            {
                string currentExe = Process.GetCurrentProcess().MainModule!.FileName;
                return !string.Equals(currentExe, InstallExe, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(currentExe, MachineInstallExe, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        /// <summary>True when KillerShot is already installed machine-wide.</summary>
        internal static bool MachineInstallExists() => File.Exists(MachineInstallExe);

        private static bool ShowInstallDialog(string message, bool confirmation = false, string? heading = null)
        {
            // The badge's install runs off the interface thread; its dialogs still open on it.
            if (!Current.Dispatcher.CheckAccess())
                return Current.Dispatcher.Invoke(() => ShowInstallDialog(message, confirmation, heading));
            var dialog = new Controls.ConfirmDialog(heading ?? AppName, message,
                confirmation ? "Yes" : "OK", confirmation ? "No" : "");
            if (Current.MainWindow?.IsVisible == true)
                dialog.Owner = Current.MainWindow;
            else
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                dialog.ShowInTaskbar = true;
            }
            dialog.ShowDialog();
            return dialog.Confirmed;
        }

        internal static void OfferInstallConflictRepair()
        {
            if (!File.Exists(InstallExe) || !File.Exists(MachineInstallExe)) return;
            string current = Process.GetCurrentProcess().MainModule?.FileName ?? "";
            bool runningMachine = string.Equals(current, MachineInstallExe, StringComparison.OrdinalIgnoreCase);
            bool runningUser = string.Equals(current, InstallExe, StringComparison.OrdinalIgnoreCase);
            if (!runningMachine && !runningUser) return;

            // Asked once: a decline is remembered, so the question does not open every start.
            if (Settings.GetBool("InstallConflictDeclined", false)) return;
            string other = runningMachine ? "per-user" : "all-users";
            if (!ShowInstallDialog($"KillerShot is installed twice. Remove the other {other} copy now?\n\nYour albums and settings will not be removed.",
                true, AppName + " installation conflict"))
            {
                Settings.SetBool("InstallConflictDeclined", true);
                return;
            }

            if (runningMachine)
            {
                int result = RemovePerUserInstall();
                if (result != 0) ShowInstallDialog("The per-user installation could not be removed. Result: " + result);
            }
            else
            {
                try
                {
                    ElevatedStart.RefuseInjectedEnvironment();
                    using var p = Process.Start(new ProcessStartInfo(current, "/remove-machine-conflict")
                    { UseShellExecute = true, Verb = "runas" });
                    p?.WaitForExit();
                    if (p == null || p.ExitCode != 0)
                        ShowInstallDialog("The all-users installation could not be removed. Result: " + (p?.ExitCode ?? 1));
                }
                catch (Exception error) { ShowInstallDialog("The all-users installation could not be removed: " + error.Message); }
            }
        }

        private static int RemoveMachineInstallConflict()
        {
            try
            {
                if (!KillerFamily.Deployment.InstallerExitCodes.IsElevated())
                    return KillerFamily.Deployment.InstallerExitCodes.AccessDenied;
                using var lifecycle = KillerFamily.Deployment.InstallerExitCodes.Acquire(AppName, MachineInstallDir);
                CameraSetup.Remove();
                KillerFamily.Deployment.InstalledFileCleanup.Remove(MachineInstallDir, InstalledFiles);
                string common = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), AppName);
                try { Registry.LocalMachine.DeleteSubKeyTree(RegKey, false); } catch { }
                try { Registry.LocalMachine.DeleteSubKeyTree(UninstallKey, false); } catch { }
                try { File.Delete(Path.Combine(common, AppName + ".lnk")); } catch { }
                try { File.Delete(CommonDesktopLnk); } catch { }
                try { if (Directory.Exists(common)) Directory.Delete(common, false); } catch { }
                Services.CommandLinePath.Unregister(MachineInstallDir, machine: true);
                return KillerFamily.Deployment.InstallerExitCodes.Success;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("Installation conflict cleanup failed: " + error.Message);
                return KillerFamily.Deployment.InstallerExitCodes.FromException(error);
            }
        }

        /// <summary>
        /// Install, then relaunch from the installed location. An all-users install re-runs this
        /// exe elevated with /silent - the same machine-wide path winget and choco use - so UAC
        /// only appears when the user actually asked for it. False if elevation was declined.
        /// </summary>
        /// <summary>The family engine shape the kit's Shell/Install.cs names. The footer badge never
        /// takes this path: Shell/Install.Extras.cs runs the exit checks first and calls the
        /// overload below with the approval it captured.</summary>
        internal static bool InstallAndRelaunch(bool wantDesktop, bool allUsers)
            => InstallAndRelaunch(wantDesktop, allUsers, Instance.CaptureExitApproval(), out _);

        /// <summary>Demo mode, under the name the kit's Shell/Install.cs reads.</summary>
        internal static bool IsDemo => Shell.DemoMode.IsDemo;

        internal static bool InstallAndRelaunch(bool wantDesktop, bool allUsers, ExitApproval approval, out bool relaunchDeferred)
        {
            relaunchDeferred = false;
            if (allUsers)
            {
                if (!RunElevatedSilentInstall(wantDesktop)) return false;

                // Only ever one install: drop the per-user copy so there is a single Start Menu
                // entry and a single uninstall entry. Settings are deliberately left alone.
                RemovePerUserInstall();

                return Instance.TryCompleteRelaunch(approval,
                    () => new InstallRelaunch().StartInstalled(MachineInstallExe, ShutdownForRelaunch), out relaunchDeferred);
            }

            if (!DoInstall(wantDesktop) || !File.Exists(InstallExe)) return false;
            return Instance.TryCompleteRelaunch(approval,
                () => new InstallRelaunch().StartInstalled(InstallExe, ShutdownForRelaunch), out relaunchDeferred);
        }

        /// <summary>The installed copy starts once this process is gone; the exit checks already ran.</summary>
        private static void ShutdownForRelaunch() => Current.Dispatcher.Invoke(() =>
        {
            Instance.IsExiting = true;
            Current.Shutdown();
        });

        /// <summary>Re-run this exe elevated with /silent and wait for it to finish.</summary>
        private static bool RunElevatedSilentInstall(bool wantDesktop)
        {
            try
            {
                ElevatedStart.RefuseInjectedEnvironment();
                var psi = new ProcessStartInfo(Process.GetCurrentProcess().MainModule!.FileName, wantDesktop ? "/silent /desktop" : "/silent")
                {
                    UseShellExecute = true,
                    Verb = "runas",          // triggers the UAC prompt
                };
                using var p = Process.Start(psi);
                p?.WaitForExit();
                return p is not null && p.ExitCode == 0 && File.Exists(MachineInstallExe);
            }
            catch
            {
                // Declining the UAC prompt throws Win32Exception 1223 (ERROR_CANCELLED).
                return false;
            }
        }

        /// <summary>Remove a per-user install: files, shortcuts and its HKCU install markers.
        /// The settings file in LOCALAPPDATA is deliberately left alone so theme, accent, locale
        /// and window placement survive the move to a machine-wide install.</summary>
        private static int RemovePerUserInstall()
        {
            try
            {
                using var lifecycle = KillerFamily.Deployment.InstallerExitCodes.Acquire(AppName, InstallDir);
                KillerFamily.Deployment.InstalledFileCleanup.Remove(InstallDir, InstalledFiles);
                try { if (File.Exists(StartMenuLnk)) File.Delete(StartMenuLnk); } catch { }
                try { if (Directory.Exists(StartMenuDir)) Directory.Delete(StartMenuDir, false); } catch { }
                try { if (File.Exists(DesktopLnk)) File.Delete(DesktopLnk); } catch { }
                Services.CommandLinePath.Unregister(InstallDir, machine: false);
                try
                {
                    using var key = Registry.CurrentUser.OpenSubKey(RegKey, writable: true);
                    key?.DeleteValue("Installed", throwOnMissingValue: false);
                    key?.DeleteValue("InstallPath", throwOnMissingValue: false);
                }
                catch { }
                try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false); }
                catch { }
                return KillerFamily.Deployment.InstallerExitCodes.Success;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("Per-user installation cleanup failed: " + error.Message);
                return KillerFamily.Deployment.InstallerExitCodes.FromException(error);
            }
        }

        // ============================================================
        // Silent install - winget / choco / RMM and the Microsoft Store
        // ============================================================

        /// <summary>Writes the running image, read through a held handle, to <paramref name="copy"/>
        /// and checks the copy. False, with the copy removed, when <paramref name="requireSignature"/>
        /// is set and the copy isn't validly signed by the publisher on a pinned key. Throws
        /// <see cref="InvalidDataException"/> when the copy doesn't hash to the held image.</summary>
        internal static bool StageRunningImage(string copy, bool requireSignature)
        {
            using (var image = ExecutableDeployment.OpenRunningImage())
                ExecutableDeployment.Install(image, copy, new ExecutableDeployment.FileOperations());
            if (!requireSignature) return true;
            var signer = CodeSignature.GetOwnImageSigner(copy);
            if (signer.valid && CodeSignature.SamePublisher(signer.subject, ReleaseIdentity.PublisherCommonName)
                && ReleaseIdentity.IsPublisherKey(signer.key))
                return true;
            try { File.Delete(copy); } catch { }
            return false;
        }

        private static int DoSilentInstall(bool wantDesktop = false)
        {
            string? verified = null;
            try
            {
                if (!CodeSignature.OwnImageValid())
                {
                    Console.Error.WriteLine("Silent install refused: EXE has no valid Authenticode signature.");
                    return KillerFamily.Deployment.InstallerExitCodes.SecurityRejected;
                }

                // With admin rights (winget, choco, RMM) the install is machine-wide. Without them,
                // as the Microsoft Store runs installers, it is the normal per-user install with no
                // prompt. The app never needs admin rights.
                bool machine = KillerFamily.Deployment.InstallerExitCodes.IsElevated();
                string installDir = machine ? MachineInstallDir : InstallDir;
                using var installLease = KillerFamily.Deployment.InstallerExitCodes.Acquire(AppName, installDir);
                string installExe = machine ? MachineInstallExe : InstallExe;
                string startMenuDir = machine
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), AppName)
                    : StartMenuDir;
                string startMenuLnk = Path.Combine(startMenuDir, AppName + ".lnk");
                RegistryKey hive = machine ? Registry.LocalMachine : Registry.CurrentUser;

                Directory.CreateDirectory(installDir);
                // The private copy inside the install folder is made from the image this process
                // mapped, held against writers, and that copy is what gets published, so a file
                // swapped in at the downloaded path (it may sit in a folder other programs can write)
                // is never read. The copy must hash to the held image and be signed by the publisher
                // on a pinned key, so another signed program can't land under KillerShot's name.
                verified = Path.Combine(installDir, "." + Guid.NewGuid().ToString("N") + ".verify");
                if (!StageRunningImage(verified, requireSignature: true))
                {
                    Console.Error.WriteLine("Silent install refused: the copied EXE is not signed by the publisher.");
                    return KillerFamily.Deployment.InstallerExitCodes.SecurityRejected;
                }
                if (File.Exists(installExe))
                {
                    try { File.SetAttributes(installExe, FileAttributes.Normal); } catch { }
                }
                KillerFamily.Deployment.InstalledImagePublication.Publish(verified, installExe, () =>
                    KillerFamily.Deployment.InstallationIntegration.Register(hive, RegKey, UninstallKey, machine,
                    installDir, startMenuDir, wantDesktop ? [startMenuLnk, machine ? CommonDesktopLnk : DesktopLnk] : [startMenuLnk], () =>
                {
                    Directory.CreateDirectory(startMenuDir);
                    CreateShortcut(startMenuLnk, installExe);
                    if (wantDesktop) CreateShortcut(machine ? CommonDesktopLnk : DesktopLnk, installExe);
                    WriteInstallKeys(hive, installDir, installExe);
                    Services.CommandLinePath.Register(installDir, machine);
                }));
                // An all-users install sits in Program Files, the one place Windows lets the Print
                // Screen helper work over admin windows, so it goes in beside the exe. A helper that
                // cannot be written (an older one still running) never fails the install.
                if (machine)
                {
                    try { PrintScreenHelper.Install(Path.Combine(installDir, PrintScreenHelper.FileName), requireSignature: true); }
                    catch (Exception helperError) { Console.Error.WriteLine("The Print Screen helper was not installed: " + helperError.Message); }
                    // Starting the camera offers to install it again when this fails.
                    try { CameraSetup.Install(); }
                    catch (Exception cameraError) { Console.Error.WriteLine("The camera was not installed: " + cameraError.Message); }
                }
                return KillerFamily.Deployment.InstallerExitCodes.Success;
            }
            catch (Exception ex)
            {
                // No UI on this path by definition, so the exit code is the only signal a
                // deployment tool gets.
                Console.Error.WriteLine("Silent install failed: " + ex.Message);
                return KillerFamily.Deployment.InstallerExitCodes.FromException(ex);
            }
            finally
            {
                if (verified != null) try { File.Delete(verified); } catch { }
            }
        }

        // ============================================================
        // Per-user install
        // ============================================================

        private static bool DoInstall(bool wantDesktop)
        {
            string src = Process.GetCurrentProcess().MainModule!.FileName;

            if (!CodeSignature.OwnImageValid())
            {
                ShowInstallDialog(
                    "Installation refused: the running EXE does not carry a valid Authenticode " +
                    "signature.\n\nOnly signed builds of KillerShot can be installed.");
                return false;
            }

            if (File.Exists(InstallExe))
            {
                string runningText = FileVersionInfo.GetVersionInfo(src).FileVersion ?? "";
                string installedText = FileVersionInfo.GetVersionInfo(InstallExe).FileVersion ?? "";
                if (Version.TryParse(runningText, out var runningVersion) &&
                    Version.TryParse(installedText, out var installedVersion) &&
                    runningVersion < installedVersion)
                {
                    var choice = ShowInstallDialog(
                        $"You are about to install an older version ({runningText}) over " +
                        $"the currently installed version ({installedText}).\n\nDowngrade anyway?",
                        true);
                    if (!choice) return false;
                }
            }

            try
            {
                using var installLease = KillerFamily.Deployment.InstallerExitCodes.Acquire(AppName, InstallDir);
                Directory.CreateDirectory(InstallDir);
                if (File.Exists(InstallExe))
                {
                    try { File.SetAttributes(InstallExe, FileAttributes.Normal); } catch { }
                }
                try
                {
                    KillerFamily.Deployment.InstalledImagePublication.Publish(src, InstallExe, () =>
                        KillerFamily.Deployment.InstallationIntegration.Register(Registry.CurrentUser, RegKey, UninstallKey, false,
                        InstallDir, StartMenuDir, wantDesktop ? [StartMenuLnk, DesktopLnk] : [StartMenuLnk], () =>
                    {
                        Directory.CreateDirectory(StartMenuDir);
                        CreateShortcut(StartMenuLnk, InstallExe);
                        if (wantDesktop) CreateShortcut(DesktopLnk, InstallExe);
                        WriteInstallKeys(Registry.CurrentUser, InstallDir, InstallExe);
                        Services.CommandLinePath.Register(InstallDir, machine: false);
                    }));
                }
                catch (Exception copyEx) when (copyEx is UnauthorizedAccessException or IOException)
                {
                    ShowInstallDialog(
                        "Couldn't write the installed copy at:\n" + InstallExe +
                        "\n\n" + copyEx.Message +
                        "\n\nClose any open KillerShot window, then run the installer again.");
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                ShowInstallDialog("Installation failed:\n" + ex.Message);
                return false;
            }
        }

        /// <summary>Install markers plus the Add/Remove Programs entry. Same shape for both
        /// scopes; only the hive and the paths differ.</summary>
        private static void WriteInstallKeys(RegistryKey hive, string installDir, string installExe)
        {
            string version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "";

            using (var key = hive.CreateSubKey(RegKey))
            {
                key.SetValue("Installed", 1);
                key.SetValue("InstallPath", installExe);
                key.SetValue("Version", version);
            }

            using (var key = hive.CreateSubKey(UninstallKey))
            {
                key.SetValue("DisplayName", AppName);
                key.SetValue("DisplayVersion", version);
                key.SetValue("Publisher", "Steve the Killer");
                key.SetValue("InstallLocation", installDir);
                key.SetValue("DisplayIcon", installExe + ",0");
                key.SetValue("UninstallString", "\"" + installExe + "\" /uninstall");
                key.SetValue("QuietUninstallString", "\"" + installExe + "\" /uninstall-silent");
                key.SetValue("NoModify", 1);
                key.SetValue("NoRepair", 1);
            }
        }

        private static void CreateShortcut(string lnkPath, string targetPath)
        {
            // Reflection over IDispatch rather than `dynamic`, so this does not need the
            // Microsoft.CSharp runtime binder at run time.
            try
            {
                var shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType is null) return;
                object shell = Activator.CreateInstance(shellType)!;
                object shortcut = shellType.InvokeMember("CreateShortcut",
                    BindingFlags.InvokeMethod, null, shell, [lnkPath])!;
                var sc = shortcut.GetType();
                sc.InvokeMember("TargetPath", BindingFlags.SetProperty,
                    null, shortcut, [targetPath]);
                sc.InvokeMember("WorkingDirectory", BindingFlags.SetProperty,
                    null, shortcut, [Path.GetDirectoryName(targetPath)!]);
                sc.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            }
            catch { /* best-effort: a missing shortcut is not worth failing an install over */ }
        }

        // ============================================================
        // Uninstall
        // ============================================================

        /// <summary>Machine-wide uninstall entries launch an asInvoker executable. If the
        /// Program Files copy is not already elevated, relaunch that same copy with UAC before
        /// showing the confirmation or touching HKLM/Program Files.</summary>
        private static int? RelaunchMachineUninstallElevatedIfNeeded(bool machine, bool silent, string operationId)
        {
            return UninstallWorkflow.RequestElevation(machine,
                KillerFamily.Deployment.InstallerExitCodes.IsElevated,
                () =>
                {
                    ElevatedStart.RefuseInjectedEnvironment();
                    return Process.Start(new ProcessStartInfo(
                        Process.GetCurrentProcess().MainModule!.FileName,
                        (silent ? "/uninstall-silent " : "/uninstall ") + operationId)
                    {
                        UseShellExecute = true,
                        Verb = "runas",
                    });
                }, ex =>
                {
                    string message = "Uninstall could not request administrator access:\n" + ex.Message;
                    if (silent) Console.Error.WriteLine(message);
                    else ShowInstallDialog(message);
                }, accepted: RemoveUserUninstallIntegration);
        }

        // Not Path.GetTempPath, which a TEMP variable can move or shorten: the copy compares its own path with this one.
        private static string UninstallStagingRoot(bool machine) => machine ? MachineInstallDir
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp");

        private static int RunUninstallHelper(string[] args)
        {
            if (args.Length != 3 || (args[1] != "machine" && args[1] != "user") || !Guid.TryParseExact(args[2], "N", out _))
                return KillerFamily.Deployment.InstallerExitCodes.SecurityRejected;
            bool machine = args[1] == "machine";
            if (machine && !KillerFamily.Deployment.InstallerExitCodes.IsElevated())
                return KillerFamily.Deployment.InstallerExitCodes.AccessDenied;
            return new DeferredUninstall().RunWorker(Process.GetCurrentProcess().MainModule!.FileName,
                UninstallStagingRoot(machine), machine ? MachineInstallDir : InstallDir, InstalledFiles,
                machine, args[2], () => RemoveUninstallMetadata(machine),
                removeIntegration: () => RemoveUninstallIntegration(machine));
        }

        private static int Uninstall(bool silent, string? requestedOperationId)
        {
            string operationId = requestedOperationId ?? Guid.NewGuid().ToString("N");
            if (!Guid.TryParseExact(operationId, "N", out _)) return KillerFamily.Deployment.InstallerExitCodes.SecurityRejected;
            bool machine = string.Equals(Process.GetCurrentProcess().MainModule?.FileName,
                                         MachineInstallExe, StringComparison.OrdinalIgnoreCase);
            string operationDirectory = DeferredUninstall.OperationDirectory(UninstallStagingRoot(machine), operationId);
            int? elevatedResult = RelaunchMachineUninstallElevatedIfNeeded(machine, silent, operationId);
            if (elevatedResult.HasValue)
            {
                Console.Error.WriteLine("Uninstall result: " + elevatedResult.Value + ". Status and retained helper files: " + operationDirectory);
                return elevatedResult.Value;
            }

            // KillerShot often runs in the tray, and its exe cannot be removed while it does.
            if (OtherCopyRunning(machine ? MachineInstallExe : InstallExe))
            {
                const string running = "KillerShot is still running. Exit it from its tray icon, then uninstall again.";
                if (silent) Console.Error.WriteLine(running);
                else ShowInstallDialog(running);
                return KillerFamily.Deployment.InstallerExitCodes.Busy;
            }

            if (!silent)
            {
                var confirm = new Controls.ConfirmDialog(
                    "Uninstall KillerShot?",
                    "Your albums and captures will be kept.\n\nRemoval finishes after KillerShot closes. Status and retained helper files:\n" + operationDirectory,
                    "Uninstall",
                    "Cancel")
                { WindowStartupLocation = WindowStartupLocation.CenterScreen, ShowInTaskbar = true };
                confirm.Destructive();
                confirm.ShowDialog();
                if (!confirm.Confirmed) return KillerFamily.Deployment.InstallerExitCodes.Cancelled;
            }

            string? helperLeftover = machine ? null : RemoveHelperBeforeUserUninstall(silent,
                PrintScreenHelper.InstalledPath, MachineInstallExe, RemovePerUserPrintScreenHelper);
            // One permission prompt takes out both, so a declined one is not asked again for the camera.
            string? cameraLeftover = machine ? null : RemoveHelperBeforeUserUninstall(silent || helperLeftover != null,
                CameraSetup.InstalledPath, MachineInstallExe, RemovePerUserPrintScreenHelper);
            string[] leftovers = new[] { helperLeftover, cameraLeftover }.OfType<string>().ToArray();
            int result = new DeferredUninstall().Start(Process.GetCurrentProcess().MainModule!.FileName,
                UninstallStagingRoot(machine), machine ? MachineInstallDir : InstallDir, InstalledFiles, machine, operationId, leftovers);
            if (leftovers.Length > 0)
                Console.Error.WriteLine("Still in Program Files: " + string.Join(", ", leftovers) + ". To remove, run as administrator: KillerShot.exe "
                    + DeferredUninstall.RemovePrintScreenHelperArgument);
            if (result == UninstallWorkflow.Pending && machine && requestedOperationId == null)
                RemoveUserUninstallIntegration();
            Console.Error.WriteLine("Uninstall result: " + result + ". Status and retained helper files: " + operationDirectory);
            if (result != UninstallWorkflow.Pending && !silent)
                ShowInstallDialog("Uninstall could not start. Result: " + result + "\n\nRetained files and status, if created:\n" + operationDirectory);
            return result;
        }

        /// <summary>True when another KillerShot process runs from this exe. One that cannot be
        /// inspected, such as another account's, counts as not running.</summary>
        private static bool OtherCopyRunning(string exe)
        {
            int self = Environment.ProcessId;
            foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(ExeName)))
                using (process)
                {
                    if (process.Id == self) continue;
                    try { if (string.Equals(process.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase)) return true; }
                    catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { }
                }
            return false;
        }

        /// <summary>Shortcuts, PATH and startup: removed while the program is still in
        /// place, so a failure here leaves an uninstall entry that still works.</summary>
        private static void RemoveUninstallIntegration(bool machine)
        {
            string startMenuDir = machine
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), AppName)
                : StartMenuDir;
            string targetDir = machine ? MachineInstallDir : InstallDir;

            string shortcut = Path.Combine(startMenuDir, AppName + ".lnk");
            string desktop = machine ? CommonDesktopLnk : DesktopLnk;
            UninstallWorkflow.DeleteLiteral(shortcut);
            UninstallWorkflow.DeleteLiteral(desktop);
            if (!UninstallWorkflow.Absent(shortcut) || !UninstallWorkflow.Absent(desktop))
                throw new IOException("An installed shortcut remains.");
            if (Directory.Exists(startMenuDir) && Directory.GetFileSystemEntries(startMenuDir).Length == 0)
                Directory.Delete(startMenuDir, recursive: false);
            Services.CommandLinePath.Unregister(targetDir, machine);
            using (var environment = (machine ? Registry.LocalMachine : Registry.CurrentUser).OpenSubKey(machine
                ? @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment" : "Environment"))
            {
                string value = environment?.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? "";
                if (Services.CommandLinePath.WithoutEntry(value, targetDir) != value)
                    throw new IOException("The installed command path remains registered.");
            }
            if (machine) CameraSetup.Remove();
            else RemoveUserUninstallIntegration();
        }

        private static void RemoveUserUninstallIntegration()
        {
            // Puts back Windows' Print Screen setting if the first version of the Print Screen switch
            // changed it (the switch now uses a keyboard hook and leaves the setting alone). Best
            // effort: the key is a preference, never a reason to leave a half-removed install.
            try { Services.PrintScreenKey.RestoreLegacy(); }
            catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException or IOException) { }
            if (!KillerFamily.Deployment.StartupRegistration.Set(Services.AppInfo.DisplayName, false))
                throw new UnauthorizedAccessException("The startup registration could not be removed.");
            using (var startup = Registry.CurrentUser.OpenSubKey(KillerFamily.Deployment.StartupRegistration.RunKeyPath))
                if (startup?.GetValue(Services.AppInfo.DisplayName) != null)
                    throw new IOException("The startup registration remains.");
        }

        private static void RemoveUninstallMetadata(bool machine)
        {
            var hive = machine ? Registry.LocalMachine : Registry.CurrentUser;


            hive.DeleteSubKeyTree(RegKey, throwOnMissingSubKey: false);
            using (var remaining = hive.OpenSubKey(RegKey))
                if (remaining != null) throw new IOException("The install registration remains.");
            // Keep the uninstall entry available until every mandatory cleanup check succeeded.
            hive.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);
            using (var remaining = hive.OpenSubKey(UninstallKey))
                if (remaining != null) throw new IOException("The uninstall registration remains.");
        }

    }
}
