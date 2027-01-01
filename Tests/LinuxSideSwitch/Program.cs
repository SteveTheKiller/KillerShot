using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;

// The switch in the title bar between the album and the virtual camera: a click or F10 goes to the other side and back to
// what was there, the piece slides unless the desktop asks for less motion, a screen reader gets two radio buttons, and the
// words give way to their icons when the bar is short. It starts the whole built Linux app without a display and opens no
// window. Run it on Linux:
//   dotnet LinuxSideSwitch.dll <folder with KillerShot.dll> [folder for pictures]
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static int _failed;
    private static Func<string> State = () => "";

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        string? pictures = args.Length > 1 ? Directory.CreateDirectory(args[1]).FullName : null;
        string home = Directory.CreateTempSubdirectory("kst-side").FullName;
        // Before the app reads them: this run's own folders, and no desktop to ask for anything.
        foreach (string name in new[] { "HOME", "XDG_CONFIG_HOME", "XDG_DATA_HOME", "XDG_CACHE_HOME", "XDG_RUNTIME_DIR" })
            Environment.SetEnvironmentVariable(name, Directory.CreateDirectory(Path.Combine(home, name)).FullName);
        Environment.SetEnvironmentVariable("WAYLAND_DISPLAY", null);
        Environment.SetEnvironmentVariable("XDG_SESSION_TYPE", "x11");
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", "unix:path=/nonexistent");
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
        var app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        Type T(string name) => Parts.Need(app.GetType("KillerShot." + name), name);
        UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);

        Parts.RunStatic(app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", All) != null),
            "UseFolder", Directory.CreateDirectory(Path.Combine(home, "settings")).FullName);
        Parts.RunStatic(T("Services.CaptureLibrary"), "UseFolder", Path.Combine(home, "library"));
        foreach (var action in Enum.GetValues(T("Capture.ShortcutAction")))
            Parts.RunStatic(T("Services.CaptureSettings"), "SetShortcutText", action, "");   // nothing to grab
        Parts.SetStatic(T("App"), "Args", new[] { "--theme", "Dark" });
        var configure = typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0);
        var builder = ((AppBuilder)Parts.Need(configure.MakeGenericMethod(T("App")).Invoke(null, null))).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)Parts.GetStatic(app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", All) != null), "Fonts"))
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        builder.SetupWithLifetime(new ClassicDesktopStyleApplicationLifetime());
        var window = (Window)Parts.Get(Parts.Need(Application.Current), "EditorWindow");
        (window.Width, window.Height) = (1200, 600);
        window.Activate();
        Run(40);

        var track = (Control)Parts.Get(window, "SideSwitch");
        var album = (RadioButton)Parts.Get(window, "AlbumSide");
        var camera = (RadioButton)Parts.Get(window, "CameraSide");
        bool Scenes() => (bool)Parts.Get(window, "_scenesShown");
        bool Words() => (bool)Parts.Get(window, "_sideSaysWords") && album.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == (string?)album.Content);
        void F10() { window.KeyPress(Key.F10, RawInputModifiers.None, PhysicalKey.F10, null); window.KeyRelease(Key.F10, RawInputModifiers.None, PhysicalKey.F10, null); }
        void Click(Control on)
        {
            var at = on.TranslatePoint(new Point(on.Bounds.Width / 2, on.Bounds.Height / 2), window)!.Value;
            window.MouseMove(at); window.MouseDown(at, MouseButton.Left); window.MouseUp(at, MouseButton.Left);
        }
        // Where the sliding piece is, and where the side it belongs to is. The track slants, so the two are a few pixels apart.
        double Left(Control part) => part.TranslatePoint(default, track)!.Value.X;
        Point[] Piece() => (Point[])Parts.Need(Parts.Run(track, "Piece"));
        bool On(RadioButton side) => Piece() is var piece && Math.Abs((piece[0].X + piece[3].X) / 2 - Left(side)) < 4
            && Math.Abs((piece[1].X + piece[2].X) / 2 - Left(side) - side.Bounds.Width) < 4;

        State = () => $"scenes {Scenes()}, on {(album.IsChecked == true ? "Album" : "")}{(camera.IsChecked == true ? "Virtual camera" : "")}, piece {string.Join(' ', Piece())}, "
            + $"Album {Left(album):0.##} {album.Bounds.Width:0.##}, Virtual camera {Left(camera):0.##} {camera.Bounds.Width:0.##}, tip {ToolTip.GetTip(camera)}, picture {Parts.Get(window, "EditorWorkspaceActive")}";
        Say("the album is on at first", album.IsChecked == true && camera.IsChecked != true && On(album) && !Scenes());
        Say("the rail has no Scenes icon", !((Panel)Parts.Get(window, "RailStack")).Children.OfType<Button>().Any(b => Equals(b.Content, "\uE7F8")));
        foreach (var (side, name) in new[] { (album, "Album"), (camera, "Virtual camera") })
        {
            var peer = ControlAutomationPeer.CreatePeerForElement(side);
            Say($"a screen reader gets a radio button named {name} ({peer.GetAutomationControlType()}, {peer.GetName()})",
                peer.GetAutomationControlType() == AutomationControlType.RadioButton && peer.GetName() == name
                && peer.GetProvider<ISelectionItemProvider>() is { } item && item.IsSelected == (side == album));
        }
        Say("nothing in it casts a shadow", track.GetSelfAndVisualDescendants().All(v => v.Effect == null));

        Click(camera);
        Run(40);
        Say("a click on Virtual camera shows the scenes", Scenes() && camera.IsChecked == true && album.IsChecked != true && On(camera));
        // The slide is counted on the way back, because the first look at the scenes also builds their page. Nothing is drawn
        // meanwhile: on a busy computer one frame here takes longer than the whole slide.
        int steps = 0;
        void Step(object? sender, AvaloniaPropertyChangedEventArgs e) { if (e.Property.Name == "SlideSwitch_Slide" && e.NewValue is > 0.0 and < 1.0) steps++; }
        track.PropertyChanged += Step;
        Click(album);
        Run(40, draws: false);
        track.PropertyChanged -= Step;
        Say($"the piece slides over after a click ({steps} steps)", steps > 0);
        Run(5);
        Say("a click on Album goes back", !Scenes() && album.IsChecked == true && On(album));
        F10(); Run(40);
        Say("F10 goes to the virtual camera", Scenes() && On(camera));
        F10(); Run(40);
        Say("F10 again goes back to the album", !Scenes() && On(album));
        void Select(RadioButton side) => ControlAutomationPeer.CreatePeerForElement(side).GetProvider<ISelectionItemProvider>()!.Select();
        Select(camera); Run(40);
        Say("a screen reader that selects Virtual camera gets the scenes", Scenes() && camera.IsChecked == true && On(camera));
        Select(album); Run(40);
        Say("a screen reader that selects Album gets the album", !Scenes() && album.IsChecked == true && On(album));
        // Files counts folders and files at the bottom of the window. The collection beside it counts captures.
        object library = Parts.Get(window, "Library");
        string Count() => ((TextBlock)Parts.Get(window, "CollectionCountText")).Text ?? "";
        Parts.Run(library, "SetView", "files"); Run(80);
        string counted = Count();
        F10(); Run(40); F10(); Run(40);
        Say($"Files still counts its files after a look at the camera (\"{counted}\", then \"{Count()}\")", counted.Contains("file(s)") && Count() == counted);
        Parts.Run(library, "SetView", "shelves"); Run(80);
        Say($"and the album counts its captures ({Count()})", Count().Contains("capture"));

        Parts.Run(window, "ShowScenes"); Run(5);
        Parts.Run(window, "LeaveScenes"); Run(5);
        Parts.Run(window, "ShowScenes"); Run(40);
        Say("back and forth in the middle of a slide ends on the right side", On(camera));

        // An open picture is on the album's side, and F10 comes back to it.
        var picture = new WriteableBitmap(new PixelSize(40, 30), new Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Opaque);
        string file = Path.Combine(home, "picture.png");
        picture.Save(file, new PngBitmapEncoderOptions());
        object loaded = T("Services.ImageOutput").GetMethod("Load", All, [typeof(string)])!.Invoke(null, [file])!;
        var document = T("Editor.EditorDocument");
        var make = document.GetConstructors(All).Where(c => !c.IsStatic && c.GetParameters() is { Length: > 0 } p && p[0].ParameterType.IsInstanceOfType(loaded)).OrderBy(c => c.GetParameters().Length).First();
        Parts.Run(Parts.Need(Application.Current), "SetDocument", make.Invoke([loaded, .. make.GetParameters().Skip(1).Select(p => p.HasDefaultValue ? p.DefaultValue : null)]));
        Run(40);
        bool Picture() => (bool)Parts.Get(window, "EditorWorkspaceActive");
        Say("an opened picture is on the album's side", Picture() && On(album));
        F10(); Run(40); F10(); Run(40);
        Say("F10 there and back comes back to the picture", Picture() && On(album));
        F10(); Run(40);
        window.KeyPress(Key.L, RawInputModifiers.Control, PhysicalKey.L, "l"); Run(40);
        Say("Ctrl+L goes from the scenes to the album", !Scenes() && !Picture() && On(album));

        // The keyboard: Tab lands on the side that is on, an arrow moves to the other, Space takes it.
        album.Focus(NavigationMethod.Tab);
        window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null); Run(5);
        Say("an arrow key moves to the other side without taking it", camera.IsFocused && !Scenes());
        window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " "); window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " "); Run(40);
        Say("Space takes it", Scenes() && On(camera));

        Parts.SetStatic(T("Controls.Anim"), "Enabled", false);
        F10(); Run(1);
        Say("with animations off the piece jumps", On(album));
        Parts.SetStatic(T("Controls.Anim"), "Enabled", true);

        // Every language, wide and narrow: the words in a wide window, in the narrowest only where they fit, and never into the window's buttons.
        var languages = T("Services.Locale");
        var slot = (Control)Parts.Get(window, "TitleSearchSlot");
        var search = (Control)Parts.Get(window, "TitleSearch");
        foreach (double width in new[] { 1200.0, 900, 640 })
        {
            window.Width = width;
            var wrong = new List<string>();
            foreach (var language in Enum.GetValues(languages))
            {
                Parts.RunStatic(T("Services.LocaleManager"), "Apply", language);
                Run(8);
                bool mirrored = window.FlowDirection == Avalonia.Media.FlowDirection.RightToLeft;
                double foot = search.TranslatePoint(new Point(search.Bounds.Width, 0), slot)!.Value.X;
                if (width > 700 && !Words() || !On(album) || foot > slot.Bounds.Width) wrong.Add($"{language} (words {Words()}, search ends at {foot:0} of {slot.Bounds.Width:0})");
                double first = album.TranslatePoint(default, window)!.Value.X, second = camera.TranslatePoint(default, window)!.Value.X;
                if (first < second == mirrored) wrong.Add($"{language} (Album at {first:0}, Virtual camera at {second:0})");
                if (pictures != null && width == 900) window.CaptureRenderedFrame()?.Save(Path.Combine(pictures, $"{language}.png"), new PngBitmapEncoderOptions());
            }
            Say($"in all languages at {width} it {(width > 700 ? "says its words" : "has words only where they fit")} and leaves the search in the bar{(wrong.Count > 0 ? ": " + string.Join(", ", wrong) : "")}", wrong.Count == 0);
        }
        Parts.RunStatic(T("Services.LocaleManager"), "Apply", Enum.Parse(languages, "EnUS"));
        string Tip(RadioButton side) => string.Concat(((Panel)Parts.Need(ToolTip.GetTip(side))).Children.OfType<TextBlock>().Select(t => t.Text));
        Run(10);
        Say($"a side's tooltip says its name, and F10 on the side that isn't showing ({Tip(album)}, {Tip(camera)})",
            Tip(album) == "Album" && Tip(camera) == "Virtual camera (F10)");
        // A larger app has a larger bar, and the words stay for as long as they fit. The icon and the name are there to drag
        // the window by, so no more than a small gap is kept.
        double Free() => ((Control)Parts.Get(window, "LibrarySettingsButton")).TranslatePoint(default, window)!.Value.X
            - search.TranslatePoint(new Point(search.Bounds.Width, 0), window)!.Value.X;
        foreach (double size in new[] { 1, 1.25, 1.5 })
        {
            window.Width = 1500; Run(20);
            Parts.Run(window, "ApplyAppScale", size, false); Run(30);
            double withWords = track.TranslatePoint(new Point(track.Bounds.Width, 0), window)!.Value.X - track.TranslatePoint(default, window)!.Value.X;
            double narrowest = 1500, left = Free();
            bool wide = Words();
            for (double width = 1500; width >= Math.Max(640, 640 * size) && Words(); width -= 4)
            {
                (narrowest, left) = (width, Free());
                window.Width = width - 4; Run(4);
            }
            Say($"at {size * 100}% the words ({withWords:0} wide) show in a window from {narrowest} on, with {left:0} pixels free there", wide && left is >= 7 and < 30);
            if (pictures == null) continue;
            foreach (double width in new[] { narrowest, narrowest - 8, 1024, 1500 })
            {
                window.Width = width; Run(20);
                window.CaptureRenderedFrame()?.Save(Path.Combine(pictures, $"size-{size * 100}-{width}.png"), new PngBitmapEncoderOptions());
                Console.WriteLine($"     {size * 100}% at {width}: words {Words()}, {Free():0} pixels free");
            }
        }
        Parts.Run(window, "ApplyAppScale", 1.0, false); Run(20);
        window.Width = 640; Run(20);
        Parts.Run(window, "SetTitleSearchExpanded", true, false, false); Run(20);
        Say($"the open search field fits beside it in the narrowest window ({search.Bounds.Width:0})",
            search.TranslatePoint(new Point(search.Bounds.Width, 0), slot)!.Value.X <= slot.Bounds.Width + .5 && search.Bounds.Width > 150);
        Parts.Run(window, "SetTitleSearchExpanded", false, false, false);

        // On a screen with little room at 250%, the bar stops growing before the album's button covers the search.
        var albums = (Control)Parts.Get(window, "LibrarySettingsButton");
        var icon = (Control)Parts.Get(window, "TitleSearchIcon");
        foreach (double width in new[] { 1600.0, 1280, 1097, 1024, 800 })
        {
            Parts.Set(window, "SettingsWindowLimit", new Size(width, 700));   // the screen
            Parts.Run(window, "ApplyAppScale", 1.0, false); Run(5);
            Parts.Run(window, "ApplyAppScale", 2.5, false);
            window.MinWidth = 0; window.Width = width; Run(40);
            double end = icon.TranslatePoint(new Point(icon.Bounds.Width, 0), window)!.Value.X, start = albums.TranslatePoint(default, window)!.Value.X;
            Say($"at 250% on a screen {width} wide the search ends at {end:0}, before the album's button at {start:0}, in a bar at {(double)Parts.Get(window, "TitleBarScale") * 100:0}%", end <= start + 1);
        }
        Parts.Set(window, "SettingsWindowLimit", null);
        Parts.Run(window, "ApplyAppScale", 1.0, false); window.Width = 1500; Run(40);

        // The folder tabs in the title bar keep clear of it.
        object files = Parts.Get(Parts.Get(window, "Library"), "FilesWorkspace");
        Parts.Run(Parts.Get(window, "Library"), "SetView", "files"); Run(20);
        foreach (string name in new[] { "one", "two", "three" })
        {
            var opening = (Task)Parts.Need(Parts.Run(files, "NewTab", Directory.CreateDirectory(Path.Combine(home, name)).FullName));
            for (int i = 0; i < 300 && !opening.IsCompleted; i++) Run(1);
        }
        Parts.Run(window, "TestSetToolbarHidden", true);
        foreach (var (width, up) in new[] { (1320.0, true), (1150.0, true), (1030.0, false) })
        {
            window.Width = width; Run(60);
            var band = (Control)Parts.Get(files, "TabBand");
            double tabs = band.TranslatePoint(default, window)!.Value.X, end = track.TranslatePoint(new Point(track.Bounds.Width, 0), window)!.Value.X;
            Say($"at {width} four folder tabs are {(up ? "in the title bar, clear of it" : "in their own row")} ({end:0}, {tabs:0})",
                (int)Parts.Get(window, "_titleTabRow") == (up ? 1 : 0) && (!up || tabs > end + 32));   // the search is between them
        }

        Directory.Delete(home, true);
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        Console.Out.Flush();
        Environment.Exit(_failed == 0 ? 0 : 1);
        return 0;

        // The app's own event loop for ten milliseconds at a time, because a slide's timer only runs in one.
        static void Run(int times, bool draws = true)
        {
            for (int i = 0; i < times; i++)
            {
                var frame = new DispatcherFrame();
                using var _ = new Timer(_ => Dispatcher.UIThread.Post(() => frame.Continue = false, DispatcherPriority.Background), null, 10, Timeout.Infinite);
                Dispatcher.UIThread.PushFrame(frame);
                if (draws) AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            }
        }
    }

    private static void Say(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) { _failed++; Console.WriteLine("     " + State()); }
    }
}
