using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;

// A source can reach past the edge of its scene. Its frame and handles show where it goes in the gray area around the scene, and
// nowhere else: nothing of them is drawn or caught over a panel or a bar, and a handle that would lie there waits at the edge of
// the gray area. Dragging from it changes the source by as much as the mouse moves. The list of scenes beside it fades where it
// goes on, and its button ends where the scene area ends. It starts the whole built Linux app without a display and opens no
// window. Run it on Linux:
//   dotnet LinuxSceneFrame.dll <folder with KillerShot.dll> [folder for pictures]
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        string? pictures = args.Length > 1 ? Directory.CreateDirectory(args[1]).FullName : null;
        string home = Directory.CreateTempSubdirectory("kst-frame").FullName;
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
        (window.Width, window.Height) = (1400, 790);
        window.Activate();
        Run(40);
        Parts.Run(window, "ShowScenes");
        object studio = Parts.Get(window, "Studio"), set = Parts.Get(studio, "Set");
        string file = Path.Combine(home, "plain.png");
        Plain(file);
        for (int i = 0; i < 4; i++) Parts.Run(set, "AddPicture", file, true);
        var source = ((System.Collections.IEnumerable)Parts.Get(Parts.Get(set, "Current"), "Sources")).Cast<object>().Single();
        Parts.Run(studio, "Edited");
        object page = Parts.Get(window, "_scenesPage");
        Parts.Run(page, "Select", Parts.Get(source, "Id"));
        var stage = (Control)Parts.Get(page, "Stage");
        var panel = (Control)Parts.Get(page, "_side");
        var pane = (Control)Parts.Get(window, "ContentPane");
        var dock = Parts.Get(window, "NavigationDock");
        var place = T("Scenes.SceneRect");
        Run(60);

        foreach (double scale in new[] { 1, 1.1, 1.25 })
            foreach (bool folded in new[] { false, true })
            {
                Parts.Run(window, "ApplyAppScale", scale, false);
                Parts.Set(dock, "IsMinimized", folded);
                Run(80);
                Frame($"{scale * 100:0}%{(folded ? " folded" : "")}");
            }
        Parts.Run(window, "ApplyAppScale", 1.0, false);
        Parts.Set(dock, "IsMinimized", false);
        Run(80);
        Sidebar();

        Directory.Delete(home, true);
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed == 0 ? 0 : 1;

        Rect In(Control part) { var at = part.TranslatePoint(default, window)!.Value; var end = part.TranslatePoint(new Point(part.Bounds.Width, part.Bounds.Height), window)!.Value; return new(at, end); }
        double[] Now() { var at = Parts.Get(source, "Place"); return [.. new[] { "X", "Y", "Width", "Height" }.Select(n => (double)Parts.Get(at, n))]; }
        void Put(double x, double y, double wide, double high)
        {
            Parts.Set(source, "Place", Activator.CreateInstance(place, x, y, wide, high));
            Parts.Run(studio, "Moved");
            stage.InvalidateVisual();
            Run(25);
        }
        double[] Drag(Point from, double dx, double dy)
        {
            double[] was = Now();
            window.MouseMove(from); window.MouseDown(from, MouseButton.Left);
            for (int i = 1; i <= 4; i++) { window.MouseMove(from + new Point(dx * i / 4, dy * i / 4)); Run(1); }
            window.MouseUp(from + new Point(dx, dy), MouseButton.Left);
            Run(5);
            return [.. Now().Zip(was, (a, b) => a - b)];
        }
        bool Are(double[] got, params double[] want) => got.Zip(want, (a, b) => Math.Abs(a - b) < .002).All(ok => ok);
        string Text(double[] of) => string.Join(", ", of.Select(v => v.ToString("0.000")));

        void Frame(string at)
        {
            var scene = In(stage);
            var gray = new Rect(new Point(In(pane).Left, In(pane).Top), new Point(In(panel).Left, In(pane).Bottom));
            double zoom = scene.Width / stage.Bounds.Width;
            // Everything but the gray area looks the same wherever the source's frame lies. The list of scenes shows the scene, so it is left out.
            Put(.2, .2, .3, .3);
            // After a new app size the camera's dial is drawn on another thread, and shows its old picture, stretched, until then.
            var dial = Parts.Get(page, "Plate");
            for (int i = 0; i < 2000 && !(bool)Parts.Get(dial, "Drawn"); i++) Run(1);
            Say($"{at}: the dial is drawn", (bool)Parts.Get(dial, "Drawn"));
            Run(25);
            using (var inside = Shot())
            {
                if (pictures != null) inside.Save(Path.Combine(pictures, $"{at.Replace('%', ' ')} inside.png"), new PngBitmapEncoderOptions());
                foreach (var (side, x, y) in new[] { ("right and bottom", .56, .58), ("left and top", -.27, -.25) })
                {
                    Put(x, y, .7, .7);
                    using var past = Shot();
                    if (pictures != null) past.Save(Path.Combine(pictures, $"{at.Replace('%', ' ')} {side}.png"), new PngBitmapEncoderOptions());
                    int strange = Different(inside, past, new Rect(gray.Right + 1, 0, window.Width - gray.Right - 1, window.Height))
                        + Different(inside, past, new Rect(0, 0, window.Width, gray.Top))
                        + Different(inside, past, new Rect(gray.Left, gray.Bottom + 1, gray.Width, window.Height - gray.Bottom - 1))
                        + Different(inside, past, new Rect(gray.Left - 32, gray.Top, 31, gray.Height));
                    Say($"{at}: past the {side}, nothing of the frame is over a panel or a bar ({strange} pixels)", strange == 0);
                    int caught = 0;
                    for (double px = 2; px < window.Width; px += 7)
                        for (double py = 2; py < window.Height; py += 7)
                            if (!gray.Contains(new Point(px, py)) && ReferenceEquals(window.InputHitTest(new Point(px, py)), stage)) caught++;
                    Say($"{at}: past the {side}, and nothing of it is caught there ({caught} places)", caught == 0);
                }
            }

            // Each handle that would lie outside is at the edge of the gray area, and a drag from it is only as long as the mouse goes.
            const double edge = 6;
            double Wide(double pixels) => pixels / scene.Width;
            double High(double pixels) => pixels / scene.Height;
            Point On(double x, double y) => new(scene.Left + x * scene.Width, scene.Top + y * scene.Height);
            double right = gray.Right - edge * zoom, bottom = gray.Bottom - edge * zoom, left = gray.Left + edge * zoom, top = gray.Top + edge * zoom;

            Put(.56, .3, .7, .4);
            Same($"{at}: the right edge past the panel gets smaller", Drag(new(right, On(0, .5).Y), -60, 0), 0, 0, -Wide(60), 0);
            Put(.56, .3, .7, .4);
            Same($"{at}: and larger", Drag(new(right, On(0, .5).Y), 40, 0), 0, 0, Wide(40), 0);
            Put(.56, .3, .7, .4);
            Same($"{at}: a click on it changes nothing", Drag(new(right, On(0, .5).Y), 1, 1), 0, 0, 0, 0);
            Put(.3, .56, .4, 1.4);
            Same($"{at}: the bottom edge below the gray area", Drag(new(On(.5, 0).X, bottom), 0, -50), 0, 0, 0, -High(50));
            Put(-.4, .3, .75, .4);
            Same($"{at}: the left edge past the gray area", Drag(new(left, On(0, .5).Y), 50, 0), Wide(50), 0, -Wide(50), 0);
            Put(.3, -.8, .4, 1.4);
            Same($"{at}: the top edge above it", Drag(new(On(.5, 0).X, top), 0, 50), 0, High(50), 0, -High(50));

            Put(.56, .56, .8, 1.4);
            var corner = Drag(new(right, bottom), -40, -40);
            Say($"{at}: the corner past both edges keeps the shape and goes no further than the mouse ({Text(corner)})",
                corner[0] == 0 && corner[1] == 0 && corner[2] < 0 && corner[2] > -Wide(80) && Math.Abs(corner[2] / corner[3] - .8 / 1.4) < .001);
            Put(.56, .56, .8, 1.4);
            corner = Drag(new(right, bottom), 40, 40);
            Say($"{at}: and larger the same way ({Text(corner)})", corner[2] > 0 && corner[2] < Wide(80));
            Put(.56, .58, .7, .7);
            Same($"{at}: a source past the right and the bottom moves as far as the mouse", Drag(On(.8, .8), 45, 25), Wide(45), High(25), 0, 0);
            Put(.56, .58, .7, .7);
            Same($"{at}: and back", Drag(On(.8, .8), -45, -25), -Wide(45), -High(25), 0, 0);
            Say($"{at}: and stays past the edge ({Text(Now())})", Now()[0] + Now()[2] > 1.15 && Now()[1] + Now()[3] > 1.15);

            // Made so small that it lies wholly under the panel, it can still be made larger.
            Put(1.2, .4, .05, .3);
            var lost = Drag(new(right, On(0, .55).Y), -60, 0);
            Say($"{at}: a source wholly past the edge comes back ({Text(lost)})", Math.Abs(lost[0] + Wide(60)) < .002 && Math.Abs(lost[2] - Wide(60)) < .002);

            // In the gray area the handles are where the source really ends.
            double close = 1 + (gray.Right - scene.Right) / scene.Width / 3;
            Put(.7, .3, close - .7, .4);
            Same($"{at}: a handle in the gray area is where the source ends", Drag(On(close, .5), -40, 0), 0, 0, -Wide(40), 0);

            // A slider under the frame gets its click.
            Put(.56, .3, 1.2, .9);
            var slider = panel.GetVisualDescendants().OfType<Slider>().Where(s => s.IsEffectivelyVisible && s.Maximum > 1 && !((Visual)Parts.Get(page, "Plate")).IsVisualAncestorOf(s))
                .FirstOrDefault(s => window.InputHitTest(In(s).Center) is Visual v && (v == s || s.IsVisualAncestorOf(v)));
            Say($"{at}: a slider under the frame is there to click", slider != null);
            if (slider == null) return;
            double[] before = Now();
            var to = In(slider);
            window.MouseMove(new(to.Left + to.Width * .8, to.Center.Y)); window.MouseDown(new(to.Left + to.Width * .8, to.Center.Y), MouseButton.Left);
            window.MouseUp(new(to.Left + to.Width * .8, to.Center.Y), MouseButton.Left); Run(5);
            Say($"{at}: a click there sets it ({slider.Value:0}) and leaves the source alone", slider.Value > slider.Minimum + (slider.Maximum - slider.Minimum) * .6 && Are(Now(), before));
            slider.Value = 0; Run(5);
        }

        void Sidebar()
        {
            var side = (Control)Parts.Get(window, "_sceneSidebar");
            var list = (Control)Parts.Get(side, "_list");
            var button = (Control)Parts.Get(side, "NewButton");
            var manager = T("Services.ThemeManager");
            var apply = manager.GetMethods(All).First(m => m.Name == "Apply" && m.GetParameters() is [{ ParameterType.Name: "Theme" }, ..]);
            foreach (int high in new[] { 790, 560 })
                foreach (string theme in new[] { "Dark", "Light", "TrashPolka", "SE98" })
                {
                    window.Height = high;
                    apply.Invoke(null, [Enum.Parse(apply.GetParameters()[0].ParameterType, theme), .. apply.GetParameters().Skip(1).Select(p => p.DefaultValue)]);
                    Run(60);
                    Say($"{theme}, {high} high: New scene ends where the scene area does ({In(button).Bottom:0.0}, {In(pane).Bottom:0.0})", Math.Abs(In(button).Bottom - In(pane).Bottom) < .6);
                    if (high > 600) continue;
                    var scroll = list.GetVisualDescendants().OfType<ScrollViewer>().First();
                    double most = scroll.Extent.Height - scroll.Viewport.Height;
                    Say($"{theme}: the scenes scroll in a low window ({most:0})", most > 60);
                    foreach (var (name, to) in new[] { ("top", 0.0), ("middle", most / 2), ("end", most) })
                    {
                        scroll.Offset = new Vector(0, to);
                        Run(30);
                        using var frame = Shot();
                        if (pictures != null) frame.Save(Path.Combine(pictures, $"list {theme} {name}.png"), new PngBitmapEncoderOptions());
                        var stops = (scroll.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ScrollContentPresenter>().First().OpacityMask as Avalonia.Media.IGradientBrush)?.GradientStops;
                        bool above = stops is { Count: > 0 } && stops[0].Color.A == 0, below = stops is { Count: > 0 } && stops[^1].Color.A == 0, fades = theme != "SE98";
                        Say($"{theme}, {name}: the list of scenes fades only where it goes on", above == (fades && name != "top") && below == (fades && name != "end"));
                    }
                }
        }

        void Same(string what, double[] got, params double[] want) => Say($"{what} ({Text(got)})", Are(got, want));
        Bitmap Shot() => Parts.Need(window.CaptureRenderedFrame());
        static void Run(int times) { for (int i = 0; i < times; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Thread.Sleep(10); } }
    }

    private static int Different(Bitmap one, Bitmap other, Rect at)
    {
        int left = Math.Max(0, (int)Math.Ceiling(at.Left)), top = Math.Max(0, (int)Math.Ceiling(at.Top));
        var place = new PixelRect(left, top, Math.Min(one.PixelSize.Width, (int)at.Right) - left, Math.Min(one.PixelSize.Height, (int)at.Bottom) - top);
        byte[] Read(Bitmap picture)
        {
            byte[] pixels = new byte[place.Width * place.Height * 4];
            var into = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try { picture.CopyPixels(place, into.AddrOfPinnedObject(), pixels.Length, place.Width * 4); }
            finally { into.Free(); }
            return pixels;
        }
        byte[] a = Read(one), b = Read(other);
        // Grain and the soft edge of cut paper can come out a few steps lighter or darker when they are drawn again.
        return Enumerable.Range(0, a.Length / 4).Count(i => Enumerable.Range(i * 4, 3).Any(c => Math.Abs(a[c] - b[c]) > 24));
    }

    private static void Plain(string file)
    {
        var picture = new WriteableBitmap(new PixelSize(640, 360), new Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Opaque);
        using (var locked = picture.Lock())
            for (int y = 0; y < 360; y++)
                for (int x = 0; x < 640; x++)
                    Marshal.WriteInt32(locked.Address, y * locked.RowBytes + x * 4, unchecked((int)(x < 320 ? 0xFF2060C0 : 0xFFC07020)));
        picture.Save(file, new PngBitmapEncoderOptions());
    }

    private static void Say(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) _failed++;
    }
}
