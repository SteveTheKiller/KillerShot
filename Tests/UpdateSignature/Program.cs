using System.Diagnostics;
using System.Security;
using System.Security.Principal;
using KillerShot.Services;

int failed = 0;
void Check(string what, bool right) { Console.WriteLine((right ? "ok    " : "WRONG ") + what); if (!right) failed++; }
bool Refused(Action verify) { try { verify(); return false; } catch (SecurityException) { return true; } }

string release = Path.GetFullPath(args[0]);
string folder = Directory.CreateTempSubdirectory("ks-signature-").FullName;
try
{
    // The other three: one byte of the program changed, no signature, and somebody else's valid one.
    string broken = Path.Combine(folder, "broken.exe"), unsigned = Environment.ProcessPath!;
    byte[] bytes = File.ReadAllBytes(release);
    bytes[bytes.Length / 2] ^= 0xFF;
    File.WriteAllBytes(broken, bytes);
    string other = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "dotnet.exe");
    bool admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
    Console.WriteLine($"{FileVersionInfo.GetVersionInfo(release).ProductVersion} {release}, administrator {admin}");

    var signed = CodeSignature.GetSignerInfo(release);
    var wrong = CodeSignature.GetSignerInfo(other);
    Check("the release's signature is valid and has the publisher's name", signed.valid && CodeSignature.SamePublisher(signed.subject, ReleaseIdentity.PublisherCommonName));
    Check("somebody else's signature is valid and has another name", wrong.valid && !CodeSignature.SamePublisher(wrong.subject, ReleaseIdentity.PublisherCommonName));
    Check("a changed file is not valid", !CodeSignature.GetSignerInfo(broken).valid);
    Check("a file with no signature is not valid", !CodeSignature.GetSignerInfo(unsigned).valid);

    void Verify((bool valid, string subject, string thumb) file) =>
        ReleaseIdentity.VerifySigner((true, ReleaseIdentity.PublisherCommonName), (file.valid, file.subject), true, file.thumb);
    Check("an update with the publisher's name is accepted", !Refused(() => Verify(signed)));
    Check("an update with a renewed certificate is accepted", !Refused(() => Verify((true, signed.subject, new string('B', 40)))));
    Check("an update with another name is refused", Refused(() => Verify(wrong)));
    Check("an update with the name inside a longer one is refused", Refused(() => Verify((true, "Not " + ReleaseIdentity.PublisherCommonName, signed.thumb))));
    Check("a changed update is refused", Refused(() => Verify(CodeSignature.GetSignerInfo(broken))));
    Check("an update with no signature is refused", Refused(() => Verify(CodeSignature.GetSignerInfo(unsigned))));
    Check("the installed release may be replaced by one with the same name", CodeSignature.MayReplace(release, release));
    Check("the installed release may not be replaced by somebody else's program", !CodeSignature.MayReplace(release, other));
    Check("the installed release may not be replaced by a changed one", !CodeSignature.MayReplace(release, broken));

    // The server that lists revoked certificates can't be reached (both of Windows' answers), then the signature itself is checked.
    foreach (uint offline in new uint[] { 0x80092013, 0x800B010E })
    {
        int asked = 0;
        Check($"offline ({offline:X}), an update goes through" + (admin ? " as administrator" : ""),
            CodeSignature.VerifyTrust((revocation, flags) => ++asked == 1 ? offline : revocation == 0 && flags == 0x1010 ? 0u : 1u) && asked == 2);
        Check($"offline ({offline:X}), a changed file is still refused", !CodeSignature.VerifyTrust((revocation, _) => revocation == 1 ? offline : 0x80096010));
    }
    foreach (uint failure in new uint[] { 0x800B010C, 0x80096010, 0x80092012 })
        Check($"{failure:X} is refused at once", !CodeSignature.VerifyTrust((_, _) => failure));

    // The helper that swaps the file has the same check of its own.
    string script = Path.Combine(folder, "guard.ps1");
    File.WriteAllText(script, "$ErrorActionPreference = 'Stop'\r\n" + UpdateImagePublication.Guard + "\r\n"
        + "foreach ($file in $args) { $thumb = ''; $subject = ''; \"$([KillerUpdateGuard]::Signature($file, [ref]$thumb, [ref]$subject))|$subject\" }\r\n"
        + "$script:asked = 0\r\n"
        + "\"$([KillerUpdateGuard]::VerifyTrust([Func[uint32,uint32,uint32]]{ param($r, $f) $script:asked++; if ($script:asked -eq 1) { [uint32]2148081683 } else { [uint32]0 } }))|offline\"\r\n");
    var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
    start.Environment.Remove("PSModulePath");
    foreach (string a in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script, release, other, broken, unsigned }) start.ArgumentList.Add(a);
    using var shell = Process.Start(start)!;
    var errors = shell.StandardError.ReadToEndAsync();
    string[] said = shell.StandardOutput.ReadToEnd().Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
    shell.WaitForExit();
    if (said.Length != 5) Console.WriteLine(string.Join("\n", said) + "\n" + errors.Result);
    Check("the helper accepts the release", said.Length == 5 && said[0] == "True|" + ReleaseIdentity.PublisherCommonName);
    Check("the helper reads another name from somebody else's program", said.Length == 5 && said[1].StartsWith("True|", StringComparison.Ordinal) && said[1] != said[0]);
    Check("the helper refuses a changed file", said.Length == 5 && said[2].StartsWith("False|", StringComparison.Ordinal));
    Check("the helper refuses a file with no signature", said.Length == 5 && said[3].StartsWith("False|", StringComparison.Ordinal));
    Check("offline, the helper goes on" + (admin ? " as administrator" : ""), said.Length == 5 && said[4] == "True|offline");
}
finally { Directory.Delete(folder, true); }
Console.WriteLine(failed == 0 ? "PASS" : $"FAIL {failed}");
return failed;

namespace KillerShot.Services
{
    /// <summary>What the linked files ask of the rest of the app.</summary>
    internal static class UpdateService { internal const string RelaunchArgument = "--updated"; }
    internal static class AppInfo { internal const string DisplayName = "KillerShot"; internal const string ExeName = "KillerShot.exe"; }
}
