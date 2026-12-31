using System.Collections;
using System.Runtime.Loader;

// What the command line tells a script: which windows it can capture, and whether KillerShot was recording. It calls into the
// built app. On Linux it also runs the edit command, which needs no desktop:
//   dotnet LinuxCommandLine.dll <folder with the Linux build's KillerShot.dll>
internal static class Program
{
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            Path.Combine(folder, name.Name + ".dll") is var file && File.Exists(file) ? context.LoadFromAssemblyPath(file) : null;
        var app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));

        Windows(name => Parts.Need(app.GetType(name), name));

        Recording(Parts.Need(app.GetType("KillerShot.Services.ImageOpenRequests")));

        QrCodes(Parts.Need(app.GetType("KillerTools.Qr.QrLink")));

        if (OperatingSystem.IsLinux()) Editing(folder);

        Console.WriteLine(_failed == 0 ? "PASS" : $"FAIL {_failed}");
        return _failed == 0 ? 0 : 1;
    }

    /// <summary>Programs keep small windows nobody sees, off the screen or in it. They are no picture anybody asks for.</summary>
    private static void Windows(Func<string, Type> type)
    {
        Type top = type("KillerShot.Capture.TopWindow"), rect = type("KillerShot.Native.Win32+RECT");
        var all = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(top))!;
        void Add(int handle, int left, int up, int width, int height) => all.Add(Activator.CreateInstance(top,
            (IntPtr)handle, 0u, Activator.CreateInstance(rect, left, up, left + width, up + height), false, null, false));
        Add(1, 100, 100, 800, 600);
        Add(2, -32000, -32000, 2, 2);
        Add(3, -9997, -9999, 2, 6);
        Add(4, 0, 0, 1920, 1);
        Add(5, 50, 50, 16, 16);

        var listed = (IEnumerable)Parts.Need(Parts.RunStatic(type("KillerShot.Capture.FrozenDesktop"), "Capturable", all));
        string handles = string.Join(" ", listed.Cast<object>().Select(w => Parts.Get(w, "Handle")));
        Check("a small helper window isn't offered, and a small real one is", handles == "1 5", "listed " + handles);
    }

    /// <summary>A stop sent while nothing records is delivered too, so the answer says whether something was recording.</summary>
    private static void Recording(Type queue)
    {
        string folder = Path.Combine(Path.GetTempPath(), "KillerShot-command-line-" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (string? state in new[] { "recording", "idle", null })
            {
                object running = Activator.CreateInstance(queue, folder)!, asking = Activator.CreateInstance(queue, folder)!;
                var taken = new List<string>();
                // The command ends the recording, so the state has to be the one from before it.
                string? now = state;
                Func<string?>? tell = state == null ? null : () => now;
                var answer = (Task<string?>)Parts.Need(Parts.Run(asking, "SendAsync", "cmd:record-stop", "KillerShot-test-nobody-listens", TimeSpan.FromSeconds(10)));
                for (int i = 0; i < 200 && !answer.IsCompleted; i++)
                {
                    Parts.Run(running, "Drain", (Action<string>)(command => { taken.Add(command); now = "idle"; }), tell);
                    Thread.Sleep(20);
                }
                string? said = answer.GetAwaiter().GetResult();
                Check($"the answer to a command sent while the app is {state ?? "an older one"}", said == state && taken is ["cmd:record-stop"], $"answered {said ?? "nothing"}, took {taken.Count}");
            }
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    /// <summary>A code that holds a sign-in secret or encrypted text is there to read and copy. What won't open says why.</summary>
    private static void QrCodes(Type link)
    {
        foreach (var (text, expected) in new[]
        {
            ("otpauth://totp/Example:me%40example.com?secret=JBSWY3DPEHPK3PXP&issuer=Example", "DisplayOnly"),
            ("OTPAUTH-MIGRATION://offline?data=CjEKCkhlbGxv", "DisplayOnly"),
            ("kt1:04oOdFPq7x", "DisplayOnly"),
            ("WIFI:S:Shop;P:word;;", "DisplayOnly"),
            ("https://killershot.net/qr", "Allowed"),
            ("javascript:alert(1)", "Blocked UnsupportedScheme"),
            ("file:///C:/Windows/notepad.exe", "Blocked UnsupportedScheme"),
            ("data:text/html,hello", "Blocked UnsupportedScheme"),
            ("ms-settings:privacy", "Blocked UnsupportedScheme"),
            ("http://", "Blocked InvalidAddress"),
            ("https://example.com/%E2%80%AEgnp.exe", "Blocked HiddenCharacters"),
        })
        {
            object result = Parts.Need(Parts.RunStatic(link, "Check", text));
            string found = (Parts.Get(result, "Disposition") + " " + string.Join(" ", ((IEnumerable)Parts.Get(result, "Warnings")).Cast<string>())).Trim();
            Check("a QR code with " + text.Split(':')[0] + ": is " + expected, found == expected, found);
        }
    }

    /// <summary>A picture can be saved in another format, or as a smaller JPEG, with nothing else done to it.</summary>
    private static void Editing(string app)
    {
        string folder = Path.Combine(Path.GetTempPath(), "KillerShot-command-line-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string png = Path.Combine(folder, "a.png"), jpg = Path.Combine(folder, "b.jpg"), small = Path.Combine(folder, "c.jpg");
        try
        {
            File.WriteAllBytes(png, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg=="));
            string Edit(params string[] args)
            {
                var start = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!) { RedirectStandardOutput = true, RedirectStandardError = true };
                foreach (string arg in new[] { Path.Combine(app, "KillerShot.dll"), "edit" }.Concat(args)) start.ArgumentList.Add(arg);
                // Its settings and its other files stay in the test's folder, and it needs no desktop.
                start.Environment["HOME"] = start.Environment["XDG_RUNTIME_DIR"] = folder;
                start.Environment.Remove("XDG_CONFIG_HOME"); start.Environment.Remove("XDG_DATA_HOME");
                start.Environment.Remove("DISPLAY"); start.Environment.Remove("WAYLAND_DISPLAY");
                using var command = System.Diagnostics.Process.Start(start)!;
                var errors = command.StandardError.ReadToEndAsync();
                string said = command.StandardOutput.ReadToEnd();
                command.WaitForExit();
                return command.ExitCode switch { 0 => said, 2 => "refused: " + errors.Result, _ => "failed: " + errors.Result };
            }
            string Steps(string answer) => answer.StartsWith('{')
                ? string.Join(", ", System.Text.Json.JsonDocument.Parse(answer).RootElement.GetProperty("steps").EnumerateArray().Select(s => s.GetString())) : answer.Trim();
            bool Jpeg(string path) => File.Exists(path) && File.ReadAllBytes(path) is [0xFF, 0xD8, ..];

            string steps = Steps(Edit(png, "--out", jpg, "--json"));
            Check("a PNG is saved as a JPEG with nothing else done to it", steps == "convert jpg" && Jpeg(jpg), steps);
            steps = Steps(Edit(png, "--out", small, "--quality", "20", "--json"));
            Check("the answer names the new format and the quality", steps == "convert jpg, quality 20" && Jpeg(small), steps);
            steps = Steps(Edit(jpg, "--quality", "20", "--json"));
            Check("a JPEG is saved again at a lower quality", steps == "quality 20" && Jpeg(Path.Combine(folder, "b edited.jpg")), steps);
            // A JPEG can't be transparent, so what was clear is white in it, exactly as a white picture is. It came out black.
            string clear = Path.Combine(folder, "clear.png"), white = Path.Combine(folder, "white.png");
            File.WriteAllBytes(clear, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAgAAAAICAYAAADED76LAAAADUlEQVR42mNgGAUgAAABCAABXbcZDQAAAABJRU5ErkJggg=="));
            File.WriteAllBytes(white, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAgAAAAICAYAAADED76LAAAAD0lEQVR42mP4TwAwjAwFAIS1/wHNOWXHAAAAAElFTkSuQmCC"));
            steps = Steps(Edit(clear, "--out", clear + ".jpg", "--json")) + " and " + Steps(Edit(white, "--out", white + ".jpg", "--json"));
            Check("a clear picture is white as a JPEG", Jpeg(clear + ".jpg") && Jpeg(white + ".jpg") &&
                File.ReadAllBytes(clear + ".jpg").AsSpan().SequenceEqual(File.ReadAllBytes(white + ".jpg")), steps);
            steps = Steps(Edit(png, "--flip", "h", "--quality", "20", "--json"));
            Check("a quality a PNG has no use for isn't named", steps == "flip horizontal", steps);
            steps = Steps(Edit(png, "--quality", "20"));
            Check("a quality alone does nothing to a PNG, and that is refused", steps.StartsWith("refused: ") && steps.Contains("JPEG"), steps);
            steps = Steps(Edit(png, "--out", Path.Combine(folder, "d.png")));
            Check("nothing to do is still refused", steps.StartsWith("refused: ") && !File.Exists(Path.Combine(folder, "d.png")), steps);
        }
        finally { Directory.Delete(folder, true); }
    }

    private static void Check(string what, bool ok, string found)
    {
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {what}{(ok ? "" : ": " + found)}");
        if (!ok) _failed++;
    }
}
