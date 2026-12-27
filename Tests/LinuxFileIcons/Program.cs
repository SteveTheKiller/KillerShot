using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

// On Linux, Files shows the Killer icons in its three views, each in the drawing for its size, and the switch in the theme
// menu changes them to the desktop's own and back at once. An icon that the desktop takes long to hand out still arrives.
// It drives the built Linux app without a display and opens no window. libe_sqlcipher.so has to be beside this test. Run it
// on Linux:
//   dotnet LinuxFileIcons.dll <folder with KillerShot.dll> [<folder for pictures>]
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static Assembly? _app;
    private static int _failed;

    [STAThread]
    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", "unix:path=/nonexistent");
        string work = Directory.CreateTempSubdirectory("kst-icons").FullName;
        string slow = MakeTheme(work);
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
        _app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);

        Parts.RunStatic(_app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", All) != null), "UseFolder", work);
        Parts.RunStatic(T("Services.CaptureLibrary"), "UseFolder", Path.Combine(work, "library"));
        var type = T("App");
        var configure = typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0);
        var builder = ((AppBuilder)Parts.Need(configure.MakeGenericMethod(type).Invoke(null, null))).UseSkia().UseHarfBuzz()
            .With((FontManagerOptions)Parts.GetStatic(_app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", All) != null), "Fonts"))
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        Parts.SetStatic(type, "Args", new[] { "--theme", "Dark" });
        // No desktop lifetime here, so the app's own start stops at its last step; the kit is loaded below.
        try { builder.SetupWithoutStarting(); }
        catch (InvalidOperationException) { }
        Parts.RunStatic(type, "InitializeKit");

        string files = Directory.CreateDirectory(Path.Combine(work, "files")).FullName;
        Directory.CreateDirectory(Path.Combine(files, "Albums"));
        foreach (string file in new[] { "Setlist.txt", "Stems.zip", "Stage rider.pdf", "Album.kshot", "something.xyz" }) File.WriteAllText(Path.Combine(files, file), "x");
        var view = (Control)Parts.Need(Activator.CreateInstance(T("Files.FilesView")));
        var window = (Window)Parts.Need(Activator.CreateInstance(Parts.Need(T("Shell.MainWindow").BaseType)));
        (window.Width, window.Height, window.Content) = (900, 420, view);
        window.Show();
        var open = (Task)Parts.Need(Parts.Run(view, "NavigateTo", files));
        for (int i = 0; i < 40 && !open.IsCompleted; i++) Settle();

        var icons = T("Services.KillerIcons");
        var art = T("Controls.PixelArt");
        var image = T("Controls.PixelImage");
        var path = Parts.Need(T("Files.TileArt").GetMethod("GetPath", All));
        string? Name(object? picture) => (string?)Parts.RunStatic(art, "NameOf", picture);
        IImage? Source(object row) => (IImage?)image.GetProperty("Source")?.GetValue(row);
        Dictionary<string, (string? Name, bool Drawn)> Rows() => ((Control)Parts.Get(view, "ResultsList")).GetVisualDescendants()
            .Where(row => row.GetType() == image && path.Invoke(null, [row]) is string)
            .ToDictionary(row => Path.GetFileName((string)Parts.Need(path.Invoke(null, [row]))), row => (Name(Source(row)), Source(row) != null));

        var killer = new Dictionary<string, string?>
        {
            ["Albums"] = "folder_icon", ["Setlist.txt"] = "text_document_icon", ["Stems.zip"] = "archive_document_icon",
            ["Stage rider.pdf"] = "pdf_document_icon", ["Album.kshot"] = "kshot_document_icon", ["something.xyz"] = null,
        };
        var desktop = killer.ToDictionary(one => one.Key, _ => (string?)null);
        foreach (var (mode, called) in new[] { (0, "list"), (1, "icons"), (2, "details") })
        {
            Parts.Run(view, "SetView", mode);
            if (mode == 1)
            {
                for (int i = 0; i < 9; i++) Settle();
                Say("icons: a file whose icon takes over two seconds has none yet", Rows()["something.xyz"] == (null, false));
                File.WriteAllBytes(slow, Square(96));
                File.Delete(slow);
                File.WriteAllBytes(slow, Square(96));          // an ordinary file for the next ones
            }
            Expect(called + ": every row has its Killer icon, and a type without one the desktop's", killer);
            Shoot(called);
            Parts.RunStatic(icons, "Set", false);
            Expect(called + ": turned off, every row has the desktop's icon", desktop);
            Shoot(called + "-off");
            Parts.RunStatic(icons, "Set", true);
            Expect(called + ": turned on again, the Killer icons are back", killer);
        }
        foreach (int size in new[] { 16, 20, 24, 48 })
            Say($"at {size} pixels a folder is the drawing for {size}", (Parts.RunStatic(art, "Picture", "folder_icon", size) as IImage)?.Size.Width == size);
        Say("the recents button has its picture", Name(Source(Parts.Get(view, "RecentsIcon"))) == "recents_icon");

        // Windows has two icon fonts, and the app names both. A Linux desktop has neither, so both have to be the app's own.
        foreach (var (called, mark) in new[] { ("a recording's play mark", "VideoMark"), ("a picture's QR mark", "QrMark") })
        {
            var card = (Control)Parts.Need(Parts.RunStatic(T("Controls." + mark), "Wrap", new Border { Width = 120, Height = 80 }, true));
            window.Content = card;
            Settle();
            Say(called + " has its icon", DrawsIcon(card.GetVisualDescendants().OfType<TextBlock>().Single(), mark));
        }
        foreach (string icon in new[] { "\uE768", "\uE8B7", "\uE72E" })
        {
            var text = new TextBlock { Text = icon, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 16, Foreground = Brushes.White };
            window.Content = text;
            Settle();
            Say($"the icon {(int)icon[0]:X} is drawn in either font", DrawsIcon(text, $"icon-{(int)icon[0]:X}"));
        }

        Directory.Delete(work, true);
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed == 0 ? 0 : 1;

        // The rows load their icons on another thread, so they get a few seconds.
        void Expect(string what, Dictionary<string, string?> names)
        {
            string[] wrong = [];
            for (int i = 0; i < 20; i++)
            {
                Settle();
                var rows = Rows();
                wrong = names.Where(one => !rows.TryGetValue(one.Key, out var row) || row.Name != one.Value || !row.Drawn)
                    .Select(one => $"{one.Key} has {(rows.TryGetValue(one.Key, out var row) ? row.Name ?? (row.Drawn ? "the desktop's" : "nothing") : "no row")}").ToArray();
                if (wrong.Length == 0) break;
            }
            Say(what + (wrong.Length == 0 ? "" : ", but " + string.Join(", ", wrong)), wrong.Length == 0);
        }

        // The text's own font draws the same picture as the icon font the rest of the app uses, and that isn't an empty one.
        bool DrawsIcon(TextBlock text, string name)
        {
            Shoot(name);
            byte[] own = Pixels();
            text.FontFamily = new FontFamily("Segoe MDL2 Assets");
            Settle();
            byte[] icon = Pixels();
            text.Text = "";
            Settle();
            return own.AsSpan().SequenceEqual(icon) && !icon.AsSpan().SequenceEqual(Pixels());
        }

        byte[] Pixels()
        {
            using var stream = new MemoryStream();
            Parts.Need(window.CaptureRenderedFrame()).Save(stream, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            return stream.ToArray();
        }

        void Shoot(string name)
        {
            if (args.Length < 2 || window.CaptureRenderedFrame() is not { } frame) return;
            using var file = File.Create(Path.Combine(Directory.CreateDirectory(args[1]).FullName, $"linux-files-{name}.png"));
            frame.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
    }

    // An icon theme of the test's own, so the PC's doesn't matter. Its large file icon is a pipe, which gives nothing until
    // somebody writes to it.
    private static string MakeTheme(string home)
    {
        Environment.SetEnvironmentVariable("HOME", home);
        foreach (string name in new[] { "XDG_CONFIG_HOME", "XDG_DATA_HOME", "XDG_CURRENT_DESKTOP" }) Environment.SetEnvironmentVariable(name, null);
        string theme = Directory.CreateDirectory(Path.Combine(home, ".icons", "Adwaita")).FullName;
        string index = "[Icon Theme]\nName=Test\nDirectories=16,96\n";
        foreach (int size in new[] { 16, 96 })
        {
            Directory.CreateDirectory(Path.Combine(theme, $"{size}"));
            index += $"[{size}]\nSize={size}\nType=Fixed\n";
        }
        File.WriteAllText(Path.Combine(theme, "index.theme"), index);
        File.WriteAllBytes(Path.Combine(theme, "16", "text-x-generic.png"), Square(16));
        string slow = Path.Combine(theme, "96", "text-x-generic.png");
        Process.Start("mkfifo", slow).WaitForExit();
        return slow;
    }

    private static byte[] Square(int size)
    {
        using var picture = new SkiaSharp.SKBitmap(size, size);
        picture.Erase(SkiaSharp.SKColors.SeaGreen);
        return picture.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100).ToArray();
    }

    private static Type T(string name) => Parts.Need(_app?.GetType("KillerShot." + name), name);

    private static void Settle()
    {
        var frame = new DispatcherFrame();
        DispatcherTimer.RunOnce(() => frame.Continue = false, TimeSpan.FromMilliseconds(300));
        Dispatcher.UIThread.PushFrame(frame);
    }

    private static void Say(string what, bool good)
    {
        Console.WriteLine($"{(good ? "PASS" : "FAIL")} {what}");
        if (!good) _failed++;
    }
}
