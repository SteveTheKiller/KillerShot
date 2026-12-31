using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;

// The sidebar's rail: a right-click anywhere on it opens the sidebar's card, on the Scenes page too, and with Autohide rail on
// a folded sidebar's icons leave the window and come back over the page when the mouse rests at that edge. It starts the
// whole built Linux app without a display and opens no window. Run it on Linux:
//   dotnet LinuxRailAutohide.dll <folder with KillerShot.dll> [folder for pictures]
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        // A second run of this program: the last one was closed with the sidebar folded and Autohide rail on.
        bool startsFolded = args.Contains("--folded");
        string? pictures = args.Length > 1 && !startsFolded ? Directory.CreateDirectory(args[1]).FullName : null;
        string home = Directory.CreateTempSubdirectory("kst-rail").FullName;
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

        var settings = app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", All) != null);
        Parts.RunStatic(settings, "UseFolder", Directory.CreateDirectory(Path.Combine(home, "settings")).FullName);
        Parts.RunStatic(T("KillerShot.Services.CaptureLibrary"), "UseFolder", Path.Combine(home, "library"));
        if (startsFolded) foreach (string name in new[] { "AlbumStripMinimized", "SidebarRailAutohide" }) Parts.RunStatic(settings, "SetBool", name, true);
        foreach (var action in Enum.GetValues(T("KillerShot.Capture.ShortcutAction")))
            Parts.RunStatic(T("KillerShot.Services.CaptureSettings"), "SetShortcutText", action, "");   // nothing to grab
        Parts.SetStatic(T("KillerShot.App"), "Args", new[] { "--theme", "Dark" });
        var configure = typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0);
        var builder = ((AppBuilder)Parts.Need(configure.MakeGenericMethod(T("KillerShot.App")).Invoke(null, null))).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)Parts.GetStatic(app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", All) != null), "Fonts"))
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        builder.SetupWithLifetime(new ClassicDesktopStyleApplicationLifetime());
        var window = (Window)Parts.Get(Parts.Need(Application.Current), "EditorWindow");
        (window.Width, window.Height) = (1100, 700);
        Wait(500);

        object dock = Parts.Get(window, "TestNavigationDock");
        var stack = Named("RailStack");
        var pane = Named("ContentPane");
        var rail = (Control)Parts.Get(dock, "RailArea");

        if (startsFolded)
        {
            Say("a sidebar that starts folded starts without its rail", !Shown() && In(pane).Left == window.Width - In(pane).Right);
            Rest("Left");
            Wait(900);
            Say("which comes out at the edge", Shown() && In(rail).Left == 0, In(rail).ToString());
            Directory.Delete(home, true);
            return _failed;
        }

        // The card, on the whole rail.
        var whole = In(rail);
        Say($"the rail has a card of its own, from its top to its foot ({whole.Height})", Parts.Get(rail, "ContextMenu") != null && whole.Width == 32 && whole.Height > In(stack).Height + 100);
        Say("with both sides and Autohide rail in one row, the rail's sizes in the next, then Compact",
            string.Join(",", Tiles()) == "Left,Right,Autohide rail,Small,Medium,Large,Minimize collections,Collection,Collection previews", string.Join(",", Tiles()));
        Parts.Run(window, "ShowScenes");
        Wait(500);
        Say("and on the Scenes page", string.Join(",", Tiles()) == "Left,Right,Autohide rail,Small,Medium,Large", string.Join(",", Tiles()));
        Parts.Run(window, "ShowLibraryView", "grid");
        Wait(500);

        // Off until somebody turns it on.
        double beside = In(pane).Left;
        Fold();
        Say("folded, the rail stays", Shown() && In(rail).Left == 0);
        double folded = In(pane).Left;
        Pick("Autohide rail");
        Wait(1500);
        Say("the tile turns it on, and the rail goes", !Shown());
        Say("which is remembered", (string?)Parts.RunStatic(settings, "Get", "SidebarRailAutohide") is "1" or "True" or "true");

        foreach (string side in new[] { "Left", "Right" })
        {
            Pick(side);
            Wait(700);
            Say($"{side}: the open sidebar has its rail beside it", Shown());
            var open = In(pane);
            Fold();
            var still = In(rail);
            Say($"{side}: folding doesn't take it at once", Shown() && still.Width == 32, still.ToString());
            Wait(1200);
            Say($"{side}: then it goes", !Shown());
            var page = In(pane);
            Say($"{side}: the page has the same room on both sides ({page.Left}, {window.Width - page.Right})", page.Left == window.Width - page.Right && page.Left < folded);
            Rest(side);
            Wait(900);
            Say($"{side}: resting at the edge brings it back", Shown() && In(rail) == still, In(rail).ToString());
            Say($"{side}: over the page, which doesn't move", In(pane) == page);
            var icon = In(Named("ThemeButton"));
            Say($"{side}: its icons stand in its middle ({icon.Center.X - In(rail).Left})", Math.Abs(icon.Center.X - In(rail).Center.X) < 0.6);
            foreach (string theme in new[] { "Dark", "Light", "SE98", "TrashPolka" })
            {
                Theme(theme);
                Move(300, 300);
                Wait(1200);
                Say($"{side}, {theme}: away", !Shown());
                Picture($"{side}-{theme}-away");
                Rest(side);
                Wait(900);
                Say($"{side}, {theme}: out", Shown());
                Picture($"{side}-{theme}-out");
            }
            Theme("Dark");
            Parts.Run(window, "ShowScenes");
            Move(300, 300);
            Wait(1200);
            Say($"{side}: on the Scenes page it goes too", !Shown());
            Parts.Run(window, "ShowLibraryView", "grid");
            Wait(300);
            foreach (double scale in new[] { 1.5, 1.25, 1.0 })
            {
                Parts.Run(window, "ApplyAppScale", scale, false);
                Move(300, 300);
                Wait(1300);
                Rest(side);
                Wait(900);
                Say($"{side}: at an app size of {scale * 100}% it is as wide as it was ({In(rail).Width * scale})", Shown() && Math.Abs(At(rail).Width - 32 * scale) < 0.6, At(rail).ToString());
                // Trash Polka's ink runs on behind the rail as if it had never left. Picked while the rail is out, coming
                // from the theme with a lower toolbar.
                Theme("SE98");
                Move(300, 300);
                Wait(1200);
                Rest(side);
                Wait(900);
                Theme("TrashPolka");
                Rest(side);
                Wait(900);
                double[] over = Ink();
                Picture($"{side}-TrashPolka-{scale * 100}");
                Parts.Set(dock, "AutohideRail", false);
                Wait(500);
                double[] own = Ink();
                Picture($"{side}-TrashPolka-{scale * 100}-own");
                Parts.Set(dock, "AutohideRail", true);
                Theme("Dark");
                double apart = over.Zip(own, (a, b) => Math.Abs(a - b)).Average();
                // The grain alone is 1.5 apart.
                Say($"{side}: at {scale * 100}% Trash Polka's ink is the same behind it ({apart:0.0} apart)", apart < 2);
            }
            Fold();
            Say($"{side}: opening the sidebar puts everything back", Shown() && In(pane) == open, $"{In(pane)} {open}");
        }

        Pick("Left");
        Wait(700);
        Fold();
        Wait(1300);
        Pick("Autohide rail");
        Wait(700);
        Say("turned off, the rail is back for good", Shown() && In(pane).Left == folded);
        Fold();
        Say("and the sidebar opens as it did", In(pane).Left == beside);
        var first = Named("ThemeButton").GetVisualAncestors().OfType<StackPanel>().First();
        void Press(double y) { Move(In(rail).Center.X, y); window.MouseDown(new(In(rail).Center.X, y), MouseButton.Left); window.MouseUp(new(In(rail).Center.X, y), MouseButton.Left); Wait(700); }
        Press(In(rail).Top + 90);
        Say("a click on the free part of the rail folds the sidebar", In(pane).Left == folded);
        Press(In(first).Top - 4);
        Say("one right above the first icon does nothing", In(pane).Left == folded);
        Press(In(rail).Top + 90);
        Say("and a second one opens it", In(pane).Left == beside);

        // The rail's three sizes. The list beside it keeps its width, and the page gives or takes the difference.
        var list = (Control)Parts.Get(dock, "Pane");
        double wide = list.Bounds.Width;
        void Size(string size, double width, double button)
        {
            Wait(500);
            Say($"{size}: the rail is {width} wide, its icons' buttons {button}", In(rail).Width == width && Named("ThemeButton").Bounds.Width == button && Named("ShortcutsButton").Bounds.Width == button,
                $"{In(rail).Width}, {Named("ThemeButton").Bounds.Width}, {Named("ShortcutsButton").Bounds.Width}");
            Say($"{size}: the list keeps its width, and the page has the rest", list.Bounds.Width == wide && In(pane).Left == beside + width - 32, $"{list.Bounds.Width}, {In(pane).Left}");
            Say($"{size}: it is remembered", (string?)Parts.RunStatic(settings, "Get", "RailSize") == size);
        }
        // Small is 4 wider than in 98SE, for the Killer icons, whose smallest size is 20.
        foreach (var (size, width, button) in new[] { ("Small", 28, 24), ("Large", 40, 36), ("Medium", 32, 28) })
        {
            Pick(size);
            Size(size, width, button);
            Picture("size-" + size);
        }
        void Press3(Key key, PhysicalKey at)
        {
            window.KeyPress(key, RawInputModifiers.Alt | RawInputModifiers.Shift, at, null);
            window.KeyRelease(key, RawInputModifiers.Alt | RawInputModifiers.Shift, at, null);
        }
        Press3(Key.OemMinus, PhysicalKey.Minus);
        Size("Small", 28, 24);
        Press3(Key.D0, PhysicalKey.Digit0);
        Size("Medium", 32, 28);
        Press3(Key.OemPlus, PhysicalKey.Equal);
        Size("Large", 40, 36);
        double tall = window.Height;
        window.Height = window.MinHeight;
        Wait(500);
        var chevron = rail.GetVisualDescendants().OfType<Button>().OrderBy(b => In(b).Top).First();
        Say("the largest icons fit in the lowest window", In(first).Top >= In(chevron).Bottom, $"icons from {In(first).Top}, chevron to {In(chevron).Bottom}");
        Picture("size-Large-lowest");
        window.Height = tall;
        Fold();
        Pick("Autohide rail");
        Move(500, 300);
        Wait(1300);
        Say("Large: folded away, it goes", !Shown());
        Rest("Left");
        Wait(900);
        Say("Large: it comes back as wide", Shown() && In(rail).Width == 40, In(rail).ToString());
        Press3(Key.D0, PhysicalKey.Digit0);
        Wait(500);
        Say("another size while it is out", Shown() && In(rail).Width == 32 && In(rail).Left == 0, In(rail).ToString());

        Directory.Delete(home, true);
        using (var again = System.Diagnostics.Process.Start(Parts.Need(Environment.ProcessPath), [typeof(Program).Assembly.Location, folder, "--folded"]))
        {
            again.WaitForExit();
            _failed += again.ExitCode;
        }
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed == 0 ? 0 : 1;

        Control Named(string name) => window.GetVisualDescendants().OfType<Control>().First(c => c.Name == name);
        Rect In(Visual v) => new(v.TranslatePoint(default, window) ?? throw new InvalidOperationException("not in the window"), v.Bounds.Size);
        Rect At(Visual v) => new Rect(v.Bounds.Size).TransformToAABB(v.TransformToVisual(window)!.Value);
        // How light the rail is, in squares of eight pixels, which evens out the film grain.
        double[] Ink()
        {
            using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("nothing was drawn");
            var at = At(rail);
            return [.. from y in Enumerable.Range(0, (int)at.Height / 8) from x in Enumerable.Range(0, 2)
                select (from down in Enumerable.Range(0, 8) from right in Enumerable.Range(0, 8)
                    select (double)(Pixel(frame, (int)at.Left + 4 + x * 8 + right, (int)at.Top + y * 8 + down) >> 16)).Average()];
        }
        bool Shown() => rail.GetSelfAndVisualAncestors().All(v => v.IsVisible && v.Opacity > 0) && rail.IsHitTestVisible;
        void Fold() { Parts.Run(dock, "Toggle"); Wait(450); }
        void Move(double x, double y) { window.MouseMove(new(x + 1, y)); window.MouseMove(new(x, y)); }
        // Above the icons at every app size, so no tooltip opens over the rail.
        void Rest(string side) => Move(side == "Left" ? 2 : window.Width - 2, 215);
        void Theme(string name) { Parts.RunStatic(T("KillerShot.Services.ThemeManager"), "Apply", Enum.Parse(T("KillerShot.Services.Theme"), name)); Wait(500); }
        string[] Tiles() => [.. Card().Select(b => AutomationProperties.GetName(b) ?? "")];
        void Pick(string tile)
        {
            Card().First(b => AutomationProperties.GetName(b) == tile).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Wait(100);
        }
        // The tiles of a card filled as a right-click on the rail fills it.
        Button[] Card()
        {
            var menu = Parts.Need(Parts.RunStatic(T("KillerShot.Shell.ShotCards"), "Menu"));
            Parts.Run(window, "FillSidebarMenu", menu);
            var grid = ((System.Collections.IEnumerable)Parts.Get(menu, "Items")).Cast<object>().Last();
            return [.. ((System.Collections.IEnumerable)Parts.Need(Parts.RunStatic(T("KillerShot.Shell.ShotCards"), "ButtonsIn", grid))).Cast<Button>()];
        }
        void Picture(string name) { if (pictures != null) window.CaptureRenderedFrame()?.Save(Path.Combine(pictures, name + ".png"), new PngBitmapEncoderOptions()); }
        static void Wait(int milliseconds)
        {
            // A running dispatcher, because the slides and the rail's own clock are its timers.
            var frame = new DispatcherFrame();
            DispatcherTimer.RunOnce(() => frame.Continue = false, TimeSpan.FromMilliseconds(milliseconds));
            Dispatcher.UIThread.PushFrame(frame);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    private static unsafe uint Pixel(Bitmap picture, int x, int y)
    {
        uint pixel = 0;
        picture.CopyPixels(new PixelRect(x, y, 1, 1), (IntPtr)(&pixel), 4, 4);
        return pixel & 0xffffff;
    }

    private static void Say(string what, bool ok, string found = "")
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what + (ok || found == "" ? "" : $" ({found})"));
        if (!ok) _failed++;
    }
}
