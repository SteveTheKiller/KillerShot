using System.Diagnostics;

namespace KillerShot.Services;

/// <summary>
/// GNOME Shell binds Print Screen to its own screenshot tool, and its bindings beat every app's portal
/// shortcuts. GNOME has no default screenshot app setting, so handing Print Screen to KillerShot means
/// emptying the shell's three screenshot bindings. Their values are kept in KillerShot's settings, and
/// giving the keys back writes them again. Nothing here runs unless the person asks in Settings.
/// The shell keeps its window screenshot under Wayland, where KillerShot has none to put in its place.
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

    /// <summary>The keys GNOME's own screenshot tool has now, in GNOME's words, such as &lt;Shift&gt;Print.</summary>
    public static IReadOnlyList<string> Held() => !Available ? []
        : [.. Keys.SelectMany(key => System.Text.RegularExpressions.Regex.Matches(Get(key) ?? "", "'([^']+)'").Select(m => m.Groups[1].Value))];

    /// <summary>Empties GNOME's screenshot bindings, keeping their values to give back.</summary>
    public static bool HandOver()
    {
        return Keys.Where(key => key != WindowKey || TakesWindow).All(Take);
    }

    /// <summary>Writes back the bindings GNOME gave up, or its default for one that was empty.</summary>
    public static bool GiveBack()
    {
        bool ok = true;
        foreach (var key in Keys.Where(key => Settings.Get(KeptPrefix + key) != null)) ok &= Return(key);
        return ok;
    }

    /// <summary>Keys handed over in another session, or to 2.0.0, which took the window key under Wayland too: the window
    /// key goes with the rest where KillerShot captures windows, and back to GNOME where it doesn't.</summary>
    /// <returns>True when GNOME just gave up its window key.</returns>
    public static bool MatchSession()
    {
        if (!HandedOver || Settings.Get(KeptPrefix + WindowKey) != null == TakesWindow) return false;
        if (TakesWindow) return Take(WindowKey);
        Return(WindowKey);
        return false;
    }

    private const string WindowKey = "screenshot-window";
    private static bool TakesWindow => Capture.CaptureChoices.Offered(Capture.ShortcutAction.Window);

    private static bool Take(string key)
    {
        if (Get(key) is not { } value) return false;
        bool first = Settings.Get(KeptPrefix + key) == null;
        if (first) Settings.Set(KeptPrefix + key, value);
        if (Set(key, "[]")) return true;
        // A key GNOME still has isn't KillerShot's, so a later try asks for it again.
        try { if (first && Get(key) == value) Settings.SetRequired(KeptPrefix + key, null); } catch (IOException) { }
        return false;
    }

    private static bool Return(string key)
    {
        string? kept = Settings.Get(KeptPrefix + key);
        // The value stays kept until GNOME has it, so a later try can still give it back.
        if (!(kept is { Length: > 0 } && kept != "@as []" ? Set(key, kept) : Run("reset", Schema, key) != null)) return false;
        try { Settings.SetRequired(KeptPrefix + key, null); return true; } catch (IOException) { return false; }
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
