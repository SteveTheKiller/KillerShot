using System.Diagnostics;

namespace KillerShot.Services;

/// <summary>
/// GNOME Shell binds Print Screen to its own screenshot tool, and its bindings beat every app's portal
/// shortcuts. GNOME has no default screenshot app setting, so handing Print Screen to KillerShot means
/// emptying the shell's three screenshot bindings. Their values are kept in KillerShot's settings, and
/// giving the keys back writes them again. Nothing here runs unless the person asks in Settings.
/// </summary>
internal static class GnomeScreenshotKeys
{
    private const string Schema = "org.gnome.shell.keybindings";
    private static readonly string[] Keys = ["show-screenshot-ui", "screenshot", "screenshot-window"];
    private const string KeptPrefix = "GnomeScreenshotKeys.";

    /// <summary>True on a GNOME session whose shell has the screenshot bindings.</summary>
    public static bool Available =>
        (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "").Split(':').Any(d => d.Equals("GNOME", StringComparison.OrdinalIgnoreCase))
        && Get(Keys[0]) != null;

    /// <summary>True when KillerShot holds the keys: it emptied them and kept the old values.</summary>
    public static bool HandedOver => Settings.Get(KeptPrefix + Keys[0]) != null;

    /// <summary>Empties GNOME's screenshot bindings, keeping their values to give back.</summary>
    public static bool HandOver()
    {
        foreach (var key in Keys)
        {
            string? value = Get(key);
            if (value == null) return false;
            if (Settings.Get(KeptPrefix + key) == null) Settings.Set(KeptPrefix + key, value);
            if (!Set(key, "[]")) return false;
        }
        return true;
    }

    /// <summary>Writes GNOME's kept bindings back, or its defaults when none were kept.</summary>
    public static bool GiveBack()
    {
        bool ok = true;
        foreach (var key in Keys)
        {
            string? kept = Settings.Get(KeptPrefix + key);
            ok &= kept is { Length: > 0 } && kept != "@as []" ? Set(key, kept) : Run("reset", Schema, key) != null;
            try { Settings.SetRequired(KeptPrefix + key, null); } catch (IOException) { ok = false; }
        }
        return ok;
    }

    private static string? Get(string key) => Run("get", Schema, key)?.Trim();
    private static bool Set(string key, string value) => Run("set", Schema, key, value) != null;

    private static string? Run(params string[] args)
    {
        try
        {
            var start = new ProcessStartInfo("gsettings") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (var a in args) start.ArgumentList.Add(a);
            using var process = Process.Start(start);
            if (process == null) return null;
            // Both pipes drain at once, under the one deadline, so warnings filling stderr cannot stall it.
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(5000) || !Task.WaitAll([output, errors], 1000)) { process.Kill(); return null; }
            return process.ExitCode == 0 ? output.Result : null;
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { return null; }
    }
}
