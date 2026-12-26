using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;

// The text of a scene: its font, Bold, the outline and the drop shadow, each set in the panel and looked for in the picture
// that the page, the camera and a recording share. It starts the whole built Linux app without a display and opens no
// window. Run it on Linux:
//   dotnet LinuxSceneText.dll <folder with KillerShot.dll> [folder for pictures]
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private const string NoSuchFont = "No Such Font 5150";
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        string? pictures = args.Length > 1 ? Directory.CreateDirectory(args[1]).FullName : null;
        string home = Directory.CreateTempSubdirectory("kst-text").FullName;
        // Before the app reads them: this run's own folders, and no desktop to ask for anything.
        foreach (string name in new[] { "HOME", "XDG_CONFIG_HOME", "XDG_DATA_HOME", "XDG_CACHE_HOME", "XDG_RUNTIME_DIR" })
            Environment.SetEnvironmentVariable(name, Directory.CreateDirectory(Path.Combine(home, name)).FullName);
        Environment.SetEnvironmentVariable("WAYLAND_DISPLAY", null);
        Environment.SetEnvironmentVariable("XDG_SESSION_TYPE", "x11");
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", "unix:path=/nonexistent");
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
        var app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        Type T(string name) => Parts.Need(app.GetType(name), name);
        UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);

        Parts.RunStatic(app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", All) != null),
            "UseFolder", Directory.CreateDirectory(Path.Combine(home, "settings")).FullName);
        Parts.RunStatic(T("KillerShot.Services.CaptureLibrary"), "UseFolder", Path.Combine(home, "library"));
        foreach (var action in Enum.GetValues(T("KillerShot.Capture.ShortcutAction")))
            Parts.RunStatic(T("KillerShot.Services.CaptureSettings"), "SetShortcutText", action, "");   // nothing to grab
        Parts.SetStatic(T("KillerShot.App"), "Args", new[] { "--theme", "Dark" });
        var configure = typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0);
        var builder = ((AppBuilder)Parts.Need(configure.MakeGenericMethod(T("KillerShot.App")).Invoke(null, null))).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)Parts.GetStatic(app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", All) != null), "Fonts"))
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        builder.SetupWithLifetime(new ClassicDesktopStyleApplicationLifetime());

        // ---- the file ----
        var setType = T("KillerShot.Scenes.SceneSet");
        var art = T("KillerShot.Scenes.SceneArt");
        string old = Path.Combine(home, "old.json");
        File.WriteAllText(old, """
            {"Scenes": [{"Id": "s", "Name": "Card", "Sources": [
              {"Id": "a", "Kind": "Text", "Text": "Typo", "Face": "Plain", "Place": {"X": 0.1, "Y": 0.1, "Width": 0.5, "Height": 0.2}},
              {"Id": "b", "Kind": "Text", "Text": "Typo", "Font": null, "OutlineColor": null}]}]}
            """);
        var set = Parts.Need(Parts.RunStatic(setType, "Load", old));
        var plain = Sources(set)[0];
        Say("a scene from before has no font of its own, no Bold, no outline and no shadow",
            Parts.Get(plain, "Font") is "" && !(bool)Parts.Get(plain, "Bold") && !(bool)Parts.Get(plain, "Outline") && !(bool)Parts.Get(plain, "Shadow"));
        Say("an empty font or outline color in the file gets its default", Sources(set).All(s => Parts.Get(s, "Font") is string && Parts.Get(s, "OutlineColor") is string { Length: 7 }));
        Parts.Set(plain, "Font", NoSuchFont);
        Parts.Run(set, "Save", old);
        Say("a font this PC lacks stays in the file", Parts.Get(Sources(Parts.Need(Parts.RunStatic(setType, "Load", old)))[0], "Font") is NoSuchFont);
        // An earlier version stops at a word it doesn't know in Face, and then the whole file counts as damaged.
        Say("the file says nothing in Face that an earlier version doesn't know",
            JsonNode.Parse(File.ReadAllText(old))!["Scenes"]![0]!["Sources"]!.AsArray().All(s => (string?)s!["Face"] is "Plain" or "Headline"));

        // ---- the drawing ----
        (int Width, int Height, byte[] Pixels) Draw(Action<object>? change = null)
        {
            var one = Parts.Need(Parts.Run(plain, "Copy"));
            Parts.Set(one, "Font", "");
            change?.Invoke(one);
            var frame = Parts.Need(Parts.RunStatic(art, "Text", one, 1920, 1080));
            return ((int)Parts.Get(frame, "Width"), (int)Parts.Get(frame, "Height"), (byte[])Parts.Get(frame, "Pixels"));
        }
        var bare = Draw();
        Say("a font this PC lacks draws as Plain", Draw(s => Parts.Set(s, "Font", NoSuchFont)).Pixels.AsSpan().SequenceEqual(bare.Pixels));
        Say("Headline draws its own letters", !Draw(s => Parts.Set(s, "Face", Enum.Parse(T("KillerShot.Scenes.TextFace"), "Headline"))).Pixels.AsSpan().SequenceEqual(bare.Pixels));
        foreach (string lines in new[] { "HHHHHH\nHH", "سسسسسس\nسس" })
        foreach (string align in new[] { "Left", "Center", "Right" })
        {
            var two = Draw(s => { Parts.Set(s, "Text", lines);Parts.Set(s, "Align", Enum.Parse(T("KillerShot.Scenes.TextAlign"), align)); });
            var (long1, short1) = (Reach(two, 0, two.Height / 2), Reach(two, two.Height / 2, two.Height));
            Say($"{align}: a shorter second line lines up with the first ({long1.From} to {long1.To}, {short1.From} to {short1.To})", Math.Abs(align switch
            {
                "Left" => long1.From - short1.From, "Right" => long1.To - short1.To, _ => (long1.From + long1.To - short1.From - short1.To) / 2,
            }) < 4);
        }
        Say("Punktype draws its own letters", !Draw(s => Parts.Set(s, "Font", "#Punktype")).Pixels.AsSpan().SequenceEqual(bare.Pixels));
        string? installed = Avalonia.Media.FontManager.Current.SystemFonts.Select(f => f.Name).FirstOrDefault(n => n.Contains("Mono") && !n.Contains("Emoji"));
        if (installed != null) Say($"an installed font, {installed}, draws its own letters", !Draw(s => Parts.Set(s, "Font", installed)).Pixels.AsSpan().SequenceEqual(bare.Pixels));
        Say("Bold is heavier", Ink(Draw(s => Parts.Set(s, "Bold", true)).Pixels) > Ink(bare.Pixels) * 1.05);
        foreach (string text in new[] { "Typo", "Two lines\nof text", "مرحبا" })
            foreach (string face in new[] { "Headline", "Plain" })
            {
                var with = Draw(s =>
                {
                    Parts.Set(s, "Text", text);
                    Parts.Set(s, "Face", Enum.Parse(T("KillerShot.Scenes.TextFace"), face));
                    foreach (string name in new[] { "Outline", "Shadow" }) Parts.Set(s, name, true);
                    Parts.Set(s, "OutlineWidth", 20.0);
                });
                Say($"{face} \"{text.ReplaceLineEndings(" ")}\": an outline and a shadow are whole at every edge", !TouchesEdge(with));
            }
        var red = Draw(s => { Parts.Set(s, "Outline", true); Parts.Set(s, "OutlineColor", "#FF0000"); });
        Say("the outline has its color, around white letters", Has(red.Pixels, 0, 0, 255) && Has(red.Pixels, 255, 255, 255));

        // ---- the panel ----
        var window = (Window)Parts.Get(Parts.Need(Application.Current), "EditorWindow");
        (window.Width, window.Height) = (1200, 900);
        Run(40);
        var studio = Parts.Get(window, "Studio");
        var scenes = Parts.Get(studio, "Set");
        var scene = Parts.Need(Activator.CreateInstance(T("KillerShot.Scenes.Scene"), true));
        var text1 = Parts.Need(Parts.Run(plain, "Copy"));
        Parts.Set(text1, "Font", NoSuchFont);
        ((System.Collections.IList)Parts.Get(scene, "Sources")).Add(text1);
        Parts.Run(scenes, "Add", scene);
        // Thousands of fonts, as on a designer's PC.
        Parts.SetStatic(T("KillerShot.Scenes.SceneFonts"), "InstalledForTests", Enumerable.Range(0, 5000).Select(i => $"Font {i:0000}").Append("Zapp Sans").ToArray());
        Parts.Run(window, "ShowScenes");
        Run(30);
        Parts.Run(Parts.Get(window, "_scenesPage"), "Select", "a");
        Run(40);
        Shoot("missing");
        ComboBox Box() => Panel().GetVisualDescendants().OfType<ComboBox>().First(b => b.Items.Count > 3);
        Say("a font this PC lacks is still the one chosen", Box().SelectedItem?.ToString() == NoSuchFont && Parts.Get(text1, "Font") is NoSuchFont);
        Say("and the panel says so", Panel().GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsVisible && t.Text?.Contains(NoSuchFont) == true && t.Text.Length > NoSuchFont.Length + 5));
        var names = Box().Items.Select(i => i!.ToString()).ToList();
        Say($"the app's own faces come before the installed ones ({string.Join(", ", names.Take(5))})", names.IndexOf("Punktype") is > 0 and < 4 && names.IndexOf("Font 0000") > names.IndexOf("Punktype"));

        var clock = System.Diagnostics.Stopwatch.StartNew();
        Box().IsDropDownOpen = true;
        Run(3);
        long open = clock.ElapsedMilliseconds;
        int rows = Box().GetRealizedContainers().Count();
        Say($"5000 fonts: the list makes only the rows it shows ({rows}) and opens at once ({open} ms)", rows is > 3 and < 40 && open < 1000);
        Shoot("list");
        Box().IsDropDownOpen = false;
        Run(5);

        Changes("a font from the list", () => Box().SelectedItem = Box().Items.First(i => i!.ToString() == "Punktype"));
        Say("and its name is kept", Parts.Get(text1, "Font") is "#Punktype");
        foreach (string name in new[] { "Bold", "Outline", "Shadow" })
        {
            Changes(name, () => Tick("Str_Scene_" + name));
            Say(name + " is kept", (bool)Parts.Get(text1, name));
        }
        Shoot("all");
        var width = Panel().GetVisualDescendants().OfType<Slider>().First(s => s.IsEffectivelyVisible);
        Changes("the outline's width", () => width.Value = 30);
        Changes("Headline again", () => Box().SelectedItem = Box().Items[0]);
        Say("Headline is the app's face and no font", Parts.Get(text1, "Font") is "" && Parts.Get(text1, "Face").ToString() == "Headline");

        Directory.Delete(home, true);
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed == 0 ? 0 : 1;

        Visual Panel() => (Visual)Parts.Get(Parts.Get(window, "_scenesPage"), "_settings");
        byte[] Shown() => (byte[])((byte[])Parts.Get(Parts.Need(((System.Collections.IDictionary)Parts.Get(studio, "_drawn"))["a"]), "Pixels")).Clone();
        void Changes(string what, Action change)
        {
            var before = Shown();
            change();
            Run(5);
            Say(what + " changes the picture", !Shown().AsSpan().SequenceEqual(before));
        }
        void Tick(string key)
        {
            string label = (string)Parts.Need(Application.Current!.FindResource(key));
            var box = Panel().GetVisualDescendants().OfType<CheckBox>().First(b => Avalonia.Automation.AutomationProperties.GetName(b) == label);
            box.IsChecked = true;
            box.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        }
        void Shoot(string name) { if (pictures != null) window.CaptureRenderedFrame()?.Save(Path.Combine(pictures, name + ".png"), new PngBitmapEncoderOptions()); }
        static List<object> Sources(object set) =>
            [.. ((System.Collections.IEnumerable)Parts.Get(set, "Scenes")).Cast<object>().SelectMany(s => ((System.Collections.IEnumerable)Parts.Get(s, "Sources")).Cast<object>())];
        static void Run(int times) { for (int i = 0; i < times; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Thread.Sleep(10); } }
    }

    private static long Ink(byte[] pixels) { long sum = 0; for (int i = 3; i < pixels.Length; i += 4) sum += pixels[i]; return sum; }

    /// <summary>The first and the last column with letters in some rows.</summary>
    private static (int From, int To) Reach((int Width, int Height, byte[] Pixels) frame, int top, int bottom)
    {
        int from = frame.Width, to = -1;
        for (int y = top; y < bottom; y++)
            for (int x = 0; x < frame.Width; x++)
                if (frame.Pixels[(y * frame.Width + x) * 4 + 3] > 128) { from = Math.Min(from, x); to = Math.Max(to, x); }
        return (from, to);
    }

    private static bool Has(byte[] pixels, int blue, int green, int red)
    {
        for (int i = 0; i < pixels.Length; i += 4)
            if (pixels[i + 3] == 255 && Math.Abs(pixels[i] - blue) < 4 && Math.Abs(pixels[i + 1] - green) < 4 && Math.Abs(pixels[i + 2] - red) < 4) return true;
        return false;
    }

    /// <summary>More than the last trace of a shadow in the outermost row or column.</summary>
    private static bool TouchesEdge((int Width, int Height, byte[] Pixels) frame)
    {
        int At(int x, int y) => frame.Pixels[(y * frame.Width + x) * 4 + 3];
        for (int x = 0; x < frame.Width; x++) if (At(x, 0) > 12 || At(x, frame.Height - 1) > 12) return true;
        for (int y = 0; y < frame.Height; y++) if (At(0, y) > 12 || At(frame.Width - 1, y) > 12) return true;
        return false;
    }

    private static void Say(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) _failed++;
    }
}
