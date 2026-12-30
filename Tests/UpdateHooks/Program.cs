using System.Diagnostics;
using System.Security;
using KillerShot.Services;

// The shared updater leaves KillerShot's guard to three hooks (Services/TrustedUpdate.Extras.cs). An empty hook does nothing and
// says nothing, so this fails when one isn't filled.
const string injected = "COR_ENABLE_PROFILING", own = "KILLERSHOT_HOOK_TEST";
int failed = 0;
void Check(string what, bool right) { Console.WriteLine((right ? "ok    " : "WRONG ") + what); if (!right) failed++; }

string folder = Directory.CreateTempSubdirectory("ks-hooks-").FullName;
TextWriter errors = Console.Error;
try
{
    Environment.SetEnvironmentVariable(injected, "1");
    bool prompted = false;
    string refusal = "";
    try { TrustedUpdate.Start("missing.exe", "99.0.0", new UpdateService.Platform { Start = _ => { prompted = true; return null; } }); }
    catch (SecurityException error) { refusal = error.Message; }
    Check("an update for everybody is refused before the permission prompt", refusal.Contains(injected) && !prompted);

    using var said = new StringWriter();
    Console.SetError(said);
    int code = TrustedUpdate.Apply([]);
    Console.SetError(errors);
    Check("the administrator's copy stops before it reads the request", code != 0 && said.ToString().Contains(injected));
    Environment.SetEnvironmentVariable(injected, null);

    Environment.SetEnvironmentVariable(own, "1");
    string staged = Path.Combine(folder, "staged.exe");
    UpdateImagePublication.RememberVerified(staged, new string('a', 64), new string('b', 40));
    ProcessStartInfo start = TrustedUpdate.Publication(staged, Path.Combine(folder, "KillerShot.exe"), "99.0.0",
        new string('c', 64), 4242, 1, 4243, 1, new string('d', 40));
    Check("the administrator's PowerShell gets none of the user's variables", !start.Environment.ContainsKey(own)
        && start.Environment["PSModulePath"] == Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\Modules"));
}
finally { Console.SetError(errors); Directory.Delete(folder, true); }
Console.WriteLine(failed == 0 ? "PASS" : $"FAIL {failed}");
return failed;

namespace KillerShot.Services
{
    /// <summary>What the linked files ask of the rest of the app.</summary>
    internal static class AppInfo
    {
        internal const string DisplayName = "KillerShot", ExeName = "KillerShot.exe", GitHubRepo = "SteveTheKiller/KillerShot";
        internal static string UpdateCompanionPath => "";
        internal static string UpdateCompanionArguments => "";
        internal static string UpdateCompanionName => "";
    }
}
