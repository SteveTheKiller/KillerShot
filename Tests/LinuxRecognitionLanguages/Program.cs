using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;

// The text card's language list in the whole built Linux app without a display: every installed Tesseract language has a row of the
// language menu, with its flag, its own name and its code, a pick is kept, and a Norwegian system finds Norwegian. It runs on
// settings of its own and opens no window. Run it on Linux:
//   dotnet LinuxRecognitionLanguages.dll <folder with KillerShot.dll> <theme> [folder for pictures]
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static readonly string[] Installed = ["tha", "nld", "eng", "deu", "ell", "chi_tra", "nor", "por", "ara", "jpn", "fra", "ukr"];
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]), colors = args[1];
        string? pictures = args.Length > 2 ? Directory.CreateDirectory(args[2]).FullName : null;
        string home = Directory.CreateTempSubdirectory("kst-recognition").FullName;
        // Before the app reads them: this run's own folders, and no desktop to ask for anything.
        foreach (string name in new[] { "HOME", "XDG_CONFIG_HOME", "XDG_DATA_HOME", "XDG_CACHE_HOME", "XDG_RUNTIME_DIR" })
            Environment.SetEnvironmentVariable(name, Directory.CreateDirectory(Path.Combine(home, name)).FullName);
        Environment.SetEnvironmentVariable("WAYLAND_DISPLAY", null);
        Environment.SetEnvironmentVariable("XDG_SESSION_TYPE", "x11");
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", "unix:path=/nonexistent");
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
        var app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        Type T(string name) => app.GetType("KillerShot." + name, true)!;
        UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);

        var settings = app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", All) != null);
        Parts.RunStatic(settings, "UseFolder", Directory.CreateDirectory(Path.Combine(home, "settings")).FullName);
        Parts.RunStatic(settings, "Set", "Animations", "0");
        Parts.RunStatic(T("Services.CaptureLibrary"), "UseFolder", Path.Combine(home, "library"));
        foreach (var action in Enum.GetValues(T("Capture.ShortcutAction")))
            Parts.RunStatic(T("Services.CaptureSettings"), "SetShortcutText", action, "");   // nothing to grab
        Parts.SetStatic(T("App"), "Args", new[] { "--theme", colors });
        var builder = ((AppBuilder)typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0)
            .MakeGenericMethod(T("App")).Invoke(null, null)!).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)Parts.GetStatic(app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", All) != null), "Fonts"))
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        builder.SetupWithLifetime(new ClassicDesktopStyleApplicationLifetime());
        var window = (Window)Parts.Get(Parts.Need(Application.Current), "EditorWindow");
        window.Activate();
        Wait(800);

        var recognition = T("Services.TextRecognition");
        foreach (string system in new[] { "nb-NO", "nn-NO", "nl-NL", "th-TH" })
        {
            string wanted = system[..2] is "nb" or "nn" ? "nor" : system[..2] == "nl" ? "nld" : "tha";
            string? found = Parts.RunStatic(recognition, "Match", system, Installed) as string;
            Say(found == wanted, $"a system in {system} reads with {wanted}", found ?? "none");
        }

        Parts.Set(window, "InstalledRecognition", (Func<IReadOnlyList<(string Tag, string Name)>>)(() => [.. Installed.Select(code => (code, code))]));
        Parts.Run(window, "ShowTextPanel");
        Wait(600);
        var combo = (ComboBox)Parts.Get(window, "_textLanguage");
        combo.IsDropDownOpen = true;
        Wait(600);
        var popup = combo.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.Popup>().First(p => p.Name == "PART_Popup");
        var list = Parts.Need(popup.Child);
        var rows = list.GetVisualDescendants().OfType<RadioButton>().ToList();
        string[] Words(RadioButton row) => [.. ((Control)row.Content!).GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")];
        var said = rows.Select(Words).ToList();
        Say(said.Count == Installed.Length + 1 && Installed.All(code => said.Any(w => w.Length == 2 && w[1] == code)), "every installed language has a row", said.Count + " rows");
        foreach (var (code, name) in new[] { ("nld", "Nederlands"), ("tha", "ไทย"), ("eng", "English"), ("ell", "Ελληνικά"), ("nor", "Norsk bokmål") })
        {
            string found = said.FirstOrDefault(w => w.Length == 2 && w[1] == code)?[0] ?? "none";
            Say(found == name, $"{code} is called {name}", found);
        }
        bool Flag(string code) => rows.Any(r => Words(r) is [_, var at] && at == code && ((Control)r.Content!).GetVisualDescendants().OfType<Image>().Any());
        Say(Flag("nld") && Flag("tha") && !Flag("ell"), "a language of the app has its flag and another has none", $"{Flag("nld")} {Flag("tha")} {Flag("ell")}");
        Say(rows.Count(r => r.IsChecked == true) == 1, "one of them is picked", rows.Count(r => r.IsChecked == true) + "");
        if (pictures != null && TopLevel.GetTopLevel(list) is { } top) top.CaptureRenderedFrame()?.Save(Path.Combine(pictures, $"linux-{colors}.png"), new PngBitmapEncoderOptions());
        if (rows.FirstOrDefault(r => Words(r) is [_, "nld"]) is { } row) row.IsChecked = true;
        Wait(300);
        string? kept = recognition.GetProperty("LanguageTag", All)!.GetValue(null) as string;
        Say(kept == "nld" && !combo.IsDropDownOpen, "a pick of nld is kept and closes the list", $"{kept} open {combo.IsDropDownOpen}");
        Console.WriteLine(_failed == 0 ? "PASS" : _failed + " FAILED");
        Directory.Delete(home, true);
        Environment.Exit(_failed);
        return _failed;
    }

    private static void Wait(int ms) => Dispatcher.UIThread.MainLoop(new CancellationTokenSource(ms).Token);

    private static void Say(bool good, string what, string found)
    {
        Console.WriteLine((good ? "PASS: " : "FAIL: ") + what + ": " + found);
        if (!good) _failed++;
    }
}
