using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;

// 98SE puts the Files tabs in the title bar while the toolbar is hidden, as the other themes do, with its own gray tabs: the
// open one from 2 px under the bar's top and into the page without a line, the closed ones 2 px lower and ending where the
// page begins. The bar is as tall as that needs, and has its own height again without them. It starts the whole built Linux
// app without a display and opens no window. Run it on Linux:
//   dotnet LinuxClassicTabs.dll <folder with KillerShot.dll> [folder for pictures]
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        string? pictures = args.Length > 1 ? Directory.CreateDirectory(args[1]).FullName : null;
        string home = Directory.CreateTempSubdirectory("kst-98").FullName;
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
        var window = (Window)Parts.Get(Parts.Need(Application.Current), "EditorWindow");
        (window.Width, window.Height) = (1280, 720);
        Run(40);

        object library = Parts.Get(window, "Library");
        Parts.Run(library, "SetView", "files");
        Run(30);
        object files = Parts.Get(library, "FilesWorkspace");
        foreach (string name in new[] { "Lodging", "Paying guests" })
            Wait((Task)Parts.Need(Parts.Run(files, "NewTab", Directory.CreateDirectory(Path.Combine(home, name)).FullName)));
        // Builds from before the bar grew have the tabs in RootGrid, and this has to run on them to show what it catches.
        var tabHost = window.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == "TitleTabHost") ?? (Control)Parts.Get(window, "RootGrid");
        var bar = window.GetVisualDescendants().OfType<Control>().Single(g => g.Name == "TitleBarGrid");

        // One shadow runs around the open tab and its page: as dark on both sides of the tab, at the ends of the strip too, as
        // beside the page, and about a third of that over the tab's top. In the title bar it falls on the bar.
        Theme("Light");
        var resources = Parts.Need(Application.Current).Resources;
        foreach (bool hidden in new[] { false, true })
        {
            Toolbar(hidden);
            object[] all = [.. ((System.Collections.IEnumerable)Parts.Get(files, "Tabs")).Cast<object>().Where(t => (bool)Parts.Get(t, "IsStripVisible"))];
            foreach (object tab in all)
            {
                Wait((Task)Parts.Need(Parts.Run(files, "SelectTab", tab)));
                Run(20);
                var at = In(Tabs().Open);
                var page = In((Control)Parts.Get(Parts.Get(files, "ActiveTab"), "FootEdge"));
                using var with = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("nothing was drawn");
                resources["PaneShadowOpacity"] = 0.0;
                Run(5);
                using var without = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("nothing was drawn");
                resources.Remove("PaneShadowOpacity");
                Run(5);
                // What the shadow alone takes from the pixels right beside an edge, so the grain and the closed tabs don't count.
                double Taken(double x, double y, int wide, int high) => Enumerable.Range((int)Math.Round(x), wide).SelectMany(c => Enumerable.Range((int)Math.Round(y), high)
                    .Select(r => (int)((Pixel(without, c, r) >> 8) & 255) - (int)((Pixel(with, c, r) >> 8) & 255))).Average();
                // A cut tab's sides lean up to 5 px past its place, so each row is read where the shadow is darkest, right beside the edge.
                double Beside(double x, int step) => Enumerable.Range(0, 5).Average(row => Enumerable.Range(0, 6).Max(by => Taken(x + by * step, at.Top + 13 + row, 1, 1)));
                double left = Beside(at.Left - 1, -1), right = Beside(at.Right, 1),
                    over = Taken(at.Left + 30, at.Top - 1, 40, 1), side = Taken(page.Left - 1, page.Top + 60, 1, 60);
                string where = $"{(hidden ? "in the title bar" : "in their own row")}, tab {Array.IndexOf(all, tab) + 1} open:", says = $"(left {left:0}, right {right:0}, over it {over:0}, beside the page {side:0})";
                Say($"{where} its shadow is as dark on both sides {says}", left > 15 && Math.Abs(left - right) <= 7);   // half a pixel of a leaning edge
                Say($"{where} and as dark as the page's {says}", side > 15 && Math.Abs(left - side) <= 8);
                Say($"{where} over its top it is lighter, about a third {says}", over > 0.15 * left && over < 0.55 * left);
            }
        }

        // The page's shadow is as dark beside its top corner as further down. An album page has the same one, from a sibling behind
        // it: a shadow on the page itself draws the page into a picture first, which blurs its words.
        Toolbar(hidden: false);
        Even("in Files", In((Control)Parts.Get(Parts.Get(files, "ActiveTab"), "FootEdge")));
        var album = Named("ContentPane");
        Say("in Files the album page's shadow is away", Shade() is null);
        Parts.Run(library, "SetView", "grid");
        Run(30);
        Say("in the album no element around its words has an effect", album.GetSelfAndVisualAncestors().OfType<Visual>().All(v => v.Effect is null));
        Say($"and its shadow stands behind it, in its place ({(Shade() is { } shade ? In(shade) : null)}, {In(album)})", Shade() is { } behindIt && In(behindIt) == In(album));
        Even("in the album", In(album));
        Parts.Run(library, "SetView", "files");
        Run(30);

        Theme("SE98");
        Toolbar(hidden: false);
        Say("under a showing toolbar the tabs keep their own row", !Up());
        double plain = bar.Bounds.Height;
        Picture("toolbar");
        // The view in use has its icon in the accent on the gray footer. White is for the other themes, whose icon sits on a filled piece.
        var used = window.GetVisualDescendants().OfType<RadioButton>().Where(b => b.IsEffectivelyVisible && b.IsChecked == true && In(b).Top > window.Height - 60).ToArray();
        string accent = $"{(window.FindResource("SelectionAccent") as Avalonia.Media.ISolidColorBrush)?.Color}";
        string inUse = string.Join(" ", used.Select(b => $"{(b.Foreground as Avalonia.Media.ISolidColorBrush)?.Color}"));
        Say($"in the footer the view in use has the accent's color ({inUse}, not {accent})", used.Length > 0 && inUse.Split(' ').All(c => c == accent));
        var row = In((Control)Parts.Get(files, "TabBand"));
        using (var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("nothing was drawn"))
        {
            uint behind = Pixel(frame, (int)row.Right - 100, (int)row.Center.Y);
            Say($"on the window's gray, also after the theme changed ({behind:x6})", behind == 0xc0c0c0);
        }
        Edges("in their own row", Tabs().Closed[0], 1);
        Say("and the + there is flat, as the page's other buttons", !Bevel(Named("NewTabButton"), 1).SequenceEqual(Bevel(Named("MinimizeBtn"), 1)));
        // The search rests as its magnifier on the blue bar, and opens into a white field.
        Say($"the magnifier is white on the blue bar ({Ink()})", Ink() > 700);
        Parts.Run(window, "SetTitleSearchExpanded", true, false, false);
        Run(30);
        Say($"in the open field it is dark on white ({Ink()})", Ink() < 300);
        Parts.Run(window, "SetTitleSearchExpanded", false, false, false);
        Run(30);
        Say($"white again once the field closes ({Ink()})", Ink() > 700);
        Theme("Light");
        Say($"dark on Light's bar ({Ink()})", Ink() < 400);
        Theme("SE98");
        Say($"and white again in 98SE ({Ink()})", Ink() > 700);
        // The window has the family's line around it, on its outermost pixels, in every theme but 98SE and not when it fills the screen.
        string Around()
        {
            using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("nothing was drawn");
            int right = frame.PixelSize.Width - 1, foot = frame.PixelSize.Height - 1;
            uint line = ((Avalonia.Media.ISolidColorBrush)Parts.Need(window.FindResource("AppBorderBrush"))).Color.ToUInt32() & 0xffffff;
            int[] across = [.. Enumerable.Range(1, 19).Select(i => i * right / 20)], down = [.. Enumerable.Range(1, 19).Select(i => i * foot / 20)];
            return string.Join(" ", new[] { ("top", across.Count(x => Pixel(frame, x, 0) == line)), ("bottom", across.Count(x => Pixel(frame, x, foot) == line)),
                ("left", down.Count(y => Pixel(frame, 0, y) == line)), ("right", down.Count(y => Pixel(frame, right, y) == line)) }.Where(s => s.Item2 == 19).Select(s => s.Item1));
        }
        Say($"98SE has its own frame and no line around the window ({Around()})", Around() == "");
        Theme("Dark");
        foreach (double scale in new[] { 1, 1.25, 1.5 })
        {
            window.SetRenderScaling(scale);
            Run(30);
            Say($"at {scale * 100}% the window has a line on all four sides ({Around()})", Around() == "top bottom left right");
        }
        window.SetRenderScaling(1);
        window.WindowState = WindowState.Maximized;
        Run(30);
        Say($"a maximized window has none ({Around()})", Around() == "");
        window.WindowState = WindowState.Normal;
        (window.Width, window.Height) = (1280, 720);
        Run(30);
        Say($"and it is back afterwards ({Around()})", Around() == "top bottom left right");
        Theme("SE98");
        foreach (double scale in new[] { 1.25, 1.5 })
        {
            window.SetRenderScaling(scale);
            Run(30);
            Edges($"in their own row at {scale * 100}%", Tabs().Closed[0], scale);
            Edges($"in their own row at {scale * 100}%", Tabs().Open, scale);
        }
        window.SetRenderScaling(1);
        Run(30);

        Toolbar(hidden: true);
        Say("with the toolbar hidden they are in the title bar", Up());
        Picture("title-bar");
        Classic("three tabs");
        foreach (double scale in new[] { 1.25, 1.5 })
        {
            window.SetRenderScaling(scale);
            Run(30);
            Picture($"title-bar-{scale * 100}");
            var (open, closed, edge) = Tabs();
            Joined($"at {scale * 100}%", open, closed, edge, scale);
            Raised($"at {scale * 100}%", "NewTabButton", scale);
        }
        window.SetRenderScaling(1);
        Run(30);
        Raised("three tabs", "NewTabButton", 1);
        // The window's buttons are wider once the tabs are up. Right where that takes the tabs' room they went up and down
        // without end, and the app hung.
        int up = 0, down = 0;
        for (int wide = 1070; wide >= 1010; wide--)
        {
            window.Width = wide;
            Run(4);
            if (Up()) up++; else down++;
        }
        Say($"in a window that gets too narrow for them they go down and stay there ({up} widths up, {down} down)", up > 0 && down > 0);
        window.Width = 1280;
        Run(30);
        Classic("in a wide window again");
        // The title bar grows with the app as one piece.
        foreach (double size in new[] { 1, 1.25, 1.5, 2 })
        {
            Parts.Run(window, "ApplyAppScale", size, false);
            window.Width = 2120;   // a new app size fits the window to the screen, and three tabs need about 1045 of the bar's own units
            Run(40);
            Picture($"app-{size * 100}");
            Grown(size);
        }
        foreach (string theme in new[] { "Dark", "Light" })
        {
            Theme(theme);
            foreach (double size in new[] { 0.8, 1.25, 1.5, 2 })
            {
                Parts.Run(window, "ApplyAppScale", size, false);
                window.Width = 2080;
                Run(40);
                Picture($"app-{theme}-{size * 100}");
                // Three tabs, their two buttons and the strip to drag by take more than 1040 of the bar's own units.
                Say($"{theme} at {size * 100}% has a bar {29 * size} tall ({bar.Bounds.Height}) with the tabs in it", Math.Abs(bar.Bounds.Height - 29 * size) <= 0.51 && (size == 2 || Up()));
                Inside($"{theme} at {size * 100}%", size);
            }
        }
        // The + at every second app size, in the title bar and in its own row.
        foreach (string theme in new[] { "Dark", "SE98" })
        {
            Theme(theme);
            foreach (bool hidden in new[] { true, false })
            {
                Toolbar(hidden);
                var bad = new List<string>();
                for (int size = 70; size <= 250; size += 2)
                {
                    Parts.Run(window, "ApplyAppScale", size / 100.0, false);
                    window.Width = 2080;
                    Run(4);
                    // The tabs take their place a moment after the bar has grown, and the + with them.
                    for (int i = 0; i < 8 && Plus(size / 100.0) is not null; i++) Run(5);
                    if (Plus(size / 100.0) is { } fault) bad.Add($"{size}%: {fault}");
                }
                Say($"{theme}, toolbar {(hidden ? "hidden" : "showing")}: the + is whole at 91 app sizes ({bad.Count} aren't. {string.Join(", ", bad.Take(3))})", bad.Count == 0);
            }
        }
        Toolbar(hidden: true);
        Theme("SE98");
        Parts.Run(window, "ApplyAppScale", 1.0, false);
        window.Width = 1280;
        Run(40);
        Classic("back at 100%");
        Wait((Task)Parts.Need(Parts.Run(files, "SelectTab", ((System.Collections.IEnumerable)Parts.Get(files, "Tabs")).Cast<object>()
            .First(t => t != Parts.Get(files, "ActiveTab") && (bool)Parts.Get(t, "IsFolder")))));
        Run(20);
        Classic("the first tab open");
        Picture("first");
        Say("the window card's tile for it isn't dimmed", (bool)Parts.Get(Parts.Need(Parts.Run(window, "TabsInTitleTile")), "Enabled"));

        Theme("Dark");
        Say($"Dark's bar keeps its height ({bar.Bounds.Height})", bar.Bounds.Height == 29 && Up());
        Theme("SE98");
        Classic("back from Dark");

        Parts.Run(window, "SetTabsInTitleBar", false);
        Run(30);
        Say($"turned off, they are back in their own row and the bar has its own height ({bar.Bounds.Height})", !Up() && bar.Bounds.Height == plain);
        Parts.Run(window, "SetTabsInTitleBar", true);
        Run(30);
        Classic("turned on again");
        Toolbar(hidden: false);
        Say($"and with the toolbar back too ({bar.Bounds.Height})", !Up() && bar.Bounds.Height == plain);

        // A tab that closes fades out where it is, and the others slide over once it is gone. Whoever waits for the close
        // waits for that too, also when it is asked for twice.
        Theme("Dark");
        var strip = (ItemsControl)Parts.Get(files, "TabStrip");
        object[] three = [.. ((System.Collections.IEnumerable)Parts.Get(files, "Tabs")).Cast<object>()];
        var (goes, stays) = (Parts.Need(strip.ContainerFromItem(three[0])), Parts.Need(strip.ContainerFromItem(three[1])));
        bool There() => ((System.Collections.IEnumerable)Parts.Get(files, "Tabs")).Cast<object>().Contains(three[0]);
        var close = (Task)Parts.Need(Parts.Run(files, "CloseTab", three[0]));
        var again = (Task)Parts.Need(Parts.Run(files, "CloseTab", three[0]));
        double faintest = 1, moved = 0;
        // A frame here can take as long as half the slide, so its start is caught where it is given to the tab.
        stays.LayoutUpdated += (_, _) => moved = Math.Max(moved, Math.Abs(stays.RenderTransform?.Value.M31 ?? 0));
        bool early = false;
        for (int i = 0; i < 80; i++)
        {
            if (There()) { faintest = Math.Min(faintest, goes.Opacity); early |= close.IsCompleted || again.IsCompleted; }
            else moved = Math.Max(moved, Math.Abs(stays.RenderTransform?.Value.M31 ?? 0));
            // The fade, the slide and the wait between them are timers, which run only while the dispatcher does.
            var frame = new DispatcherFrame();
            using var tick = new Timer(_ => Dispatcher.UIThread.Post(() => frame.Continue = false, DispatcherPriority.Background), null, 10, Timeout.Infinite);
            Dispatcher.UIThread.PushFrame(frame);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        Say($"a tab that closes fades out before it goes ({faintest:0.##})", faintest < 0.5);
        Say("and whoever waits for it waits until it is gone", !early && close.IsCompletedSuccessfully && again.IsCompletedSuccessfully && !There());
        Say($"the next tab slides into its place ({moved:0} px) and stays there", moved > 20 && stays.RenderTransform is null);
        Parts.SetStatic(T("KillerShot.Controls.Anim"), "Enabled", false);
        Parts.Run(files, "CloseTab", three[1]);
        Say("without animations it is gone at once", !strip.Items.Contains(three[1]));
        Parts.SetStatic(T("KillerShot.Controls.Anim"), "Enabled", true);
        Theme("SE98");

        // More tabs than fit: the rest are behind an arrow beside the +.
        for (int i = 0; i < 12; i++) Wait((Task)Parts.Need(Parts.Run(files, "NewTab", Directory.CreateDirectory(Path.Combine(home, "More " + i)).FullName)));
        Toolbar(hidden: true);
        Say("with more tabs than fit there is an arrow in the title bar", Up() && Named("TabOverflowButton").IsEffectivelyVisible);
        foreach (double scale in new[] { 1, 1.25, 1.5 })
        {
            window.SetRenderScaling(scale);
            Run(30);
            Raised($"many tabs at {scale * 100}%", "TabOverflowButton", scale);
            Raised($"many tabs at {scale * 100}%", "NewTabButton", scale);
            Picture($"many-{scale * 100}");
        }
        window.SetRenderScaling(1);
        Run(30);

        foreach (string theme in new[] { "Dark", "Light" })
        {
            Theme(theme);
            Picture("marks-" + theme);
            Say($"{theme}'s title bar marks have no colored edges ({MarkColor()})", MarkColor() <= 8);
        }

        // The footer grows and shrinks with the app too: its height, its texts, and the grip, which stays in its corner.
        foreach (string theme in new[] { "SE98", "Dark", "Light" })
        {
            Theme(theme);
            Grid root = (Grid)Parts.Get(window, "RootGrid");
            string[] names = ["CollectionCountText", "VersionLabel", "FooterCopyright", "FooterViewCell"];
            var grip = Named(theme == "SE98" ? "ResizeGripLines" : "ResizeGripDots");
            Rect[] first = [.. names.Select(n => Placed(Named(n)))];
            Rect held = Placed(grip), whole = Placed(root);
            Picture($"footer-{theme}-before");
            foreach (double size in new[] { 0.8, 1.25, 1.5, 1 })
            {
                Parts.Run(window, "ApplyAppScale", size, false);
                Run(40);
                Picture($"footer-{theme}-{size * 100}");
                string when = $"{theme} at {size * 100}%";
                double tall = Named("FooterBar").Bounds.Height;
                Say($"{when} the footer is {24 * size} tall ({tall:0.##})", Math.Abs(tall - 24 * size) <= 0.51);
                Rect[] now = [.. names.Select(n => Placed(Named(n)))];
                Say($"{when} its texts and buttons have grown with it ({string.Join(" ", now.Zip(first).Select(p => $"{p.First.Height:0.##}/{p.Second.Height:0.##}"))})",
                    now.Zip(first).All(p => Math.Abs(p.First.Height - p.Second.Height * size) <= 1.1));
                Rect corner = Placed(grip);
                Say($"{when} the grip has grown and stays in its corner ({corner})", Math.Abs(corner.Width - held.Width * size) <= 0.1
                    && Math.Abs(whole.Right - corner.Right - (whole.Right - held.Right) * size) <= 0.6 && Math.Abs(whole.Bottom - corner.Bottom - (whole.Bottom - held.Bottom) * size) <= 0.6);
                Say($"{when} the copyright ends before the grip ({now[2].Right:0.##}, {corner.Left:0.##})", now[2].Right <= corner.Left);
            }
            Say($"{theme} is back in place at 100%", names.Select(n => Placed(Named(n))).SequenceEqual(first));

            // The shortcuts scroll in the kit's viewer, which fills the card's foot from side to side.
            window.Height = 520;
            Parts.Run(window, "TestShowShortcuts", false);
            Run(60);
            var list = (ScrollViewer)Named("KsListHostScroll");
            list.Offset = new Vector(0, 60);
            Run(20);
            Picture($"scroll-{theme}");
            var card = list.GetVisualAncestors().OfType<Border>().First(b => b.BorderThickness.Bottom > 0);
            foreach (string cue in new[] { "TopCue", "BottomCue" })
            {
                var shadow = list.GetVisualDescendants().OfType<Border>().Single(b => b.Name == cue);
                Rect at = Placed(shadow), inside = Placed(card).Deflate(1);
                Say($"{theme} the list's {cue} shows and reaches both sides of the card ({at} in {inside})", shadow.IsVisible && Math.Abs(at.Left - inside.Left) < 0.6 && Math.Abs(at.Right - inside.Right) < 0.6
                    && (cue == "TopCue" || Math.Abs(at.Bottom - inside.Bottom) < 0.6));
            }
            Parts.Run(window, "TestCloseOverlays");
            window.Height = 720;
            Run(40);
        }

        Directory.Delete(home, true);
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed == 0 ? 0 : 1;

        Control? Shade() => window.GetVisualDescendants().OfType<Control>().SingleOrDefault(c => c.Name == "ContentPaneShade" && c.IsEffectivelyVisible);
        void Even(string where, Rect page)
        {
            using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("nothing was drawn");
            double Beside(double from, int rows) => Enumerable.Range((int)Math.Round(page.Left) - 3, 3).SelectMany(c => Enumerable.Range((int)Math.Round(from), rows).Select(y => (Pixel(frame, c, y) >> 8) & 255)).Average(c => c);
            double top = Beside(page.Top + 8, 6), middle = Beside(page.Top + 60, 60);
            Say($"{where} the page's shadow is as dark at its top corner as further down ({top:0}, {middle:0})", Math.Abs(top - middle) < 7);
        }
        void Theme(string name)
        {
            Parts.RunStatic(T("KillerShot.Services.ThemeManager"), "Apply", Enum.Parse(T("KillerShot.Services.Theme"), name));
            Run(40);
        }
        void Toolbar(bool hidden)
        {
            Parts.Run(window, "TestSetToolbarHidden", hidden);
            Run(40);
        }
        bool Up() => ReferenceEquals(((Control)Parts.Get(files, "TabBand")).Parent, tabHost);

        // The app has grown, and the bar with it: everything in it by the same factor, the tabs on whole pixels.
        void Grown(double size)
        {
            string when = $"in an app at {size * 100}%";
            Say($"{when} the bar is {25 * size} tall ({bar.Bounds.Height}) and the tabs are in it", Math.Abs(bar.Bounds.Height - 25 * size) <= 0.51 && Up());
            Inside(when, size);
            var (open, closed, edge) = Tabs();
            double top = In(bar).Top;
            foreach (var tab in closed.Append(open))
            {
                Rect at = Placed(tab);
                bool first = tab == open;
                Say($"{when} \"{Label(tab).Text}\" stands on whole pixels, {(first ? 2 : 4)} under the bar's top and {(first ? 2 : 0)} over the page, times {size} ({at.Left:0.##}, {at.Right:0.##}, {at.Top - top:0.##}, {at.Bottom - edge:0.##})",
                    new[] { at.Left, at.Right, at.Top, at.Bottom }.All(v => Math.Abs(v - Math.Round(v)) < 0.02)
                    && Math.Abs(at.Top - top - (first ? 2 : 4) * size) < 1.01 && Math.Abs(at.Bottom - edge - (first ? 2 : 0) * size) < 1.01);
                if (tab != open && at.Right > Placed(open).Left && at.Left < Placed(open).Left) continue;   // the open tab stands over the end of the one before it
                using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("nothing was drawn");
                uint[] side = [.. Enumerable.Range((int)Math.Round(at.Right) - 6, 12).Select(x => Pixel(frame, x, (int)(at.Bottom - 8 * size)))];
                int line = Math.Max(1, (int)Math.Round(size));   // as thick as the page's edge lines
                Say($"{when} \"{Label(tab).Text}\" ends in gray and black, {line} px each ({Hex(side)})",
                    string.Join("", side.Select(c => c == 0x808080 ? 'g' : c == 0 ? 'b' : '.')).Contains("." + new string('g', line) + new string('b', line) + "."));
            }
        }
        void Inside(string when, double size)
        {
            var three = new[] { "MinimizeBtn", "MaximizeBtn", "CloseBtn" }.Select(n => Placed(Named(n)).Height).ToArray();
            if (!when.StartsWith("Dark") && !when.StartsWith("Light"))   // their Close stops a row short of the bar's foot
                Say($"{when} the window buttons are equally tall ({string.Join(", ", three.Select(h => h.ToString("0.##")))})", three.Max() - three.Min() < 0.02);
            foreach (string name in new[] { "MinimizeBtn", "MaximizeBtn", "CloseBtn", "LibrarySettingsButton", "SideSwitch", "TitleSearchIcon" })
            {
                var part = Named(name);
                Rect at = Placed(part);
                Say($"{when} {name} has grown with it, inside it ({at.Height:0.##} for {part.Bounds.Height:0.##}, {at.Top:0.##} to {at.Bottom:0.##})",
                    // The bar's height is a whole pixel, and the parts lose or gain half of what that takes on each side.
                    Math.Abs(at.Height - part.Bounds.Height * size) < 0.02 && at.Top >= In(bar).Top - 0.26 && at.Bottom <= In(bar).Bottom + 0.26);
            }
        }
        // Both strokes of the + as long as each other and through the middle, 1 pixel thick below 200% and 2 from there.
        string? Plus(double size)
        {
            var mark = Named("NewTabButton").GetVisualDescendants().OfType<Control>().Single(c => c.GetType().Name is "PlusMark" or "Path");
            Rect at = Placed(mark).Inflate(4);
            var area = new PixelRect((int)at.X, (int)at.Y, (int)at.Width + 1, (int)at.Height + 1);
            using var with = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("nothing was drawn");
            mark.Opacity = 0;
            Run(2);
            using var without = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("nothing was drawn");
            mark.ClearValue(Visual.OpacityProperty);
            var ink = (from y in Enumerable.Range(area.Y, area.Height) from x in Enumerable.Range(area.X, area.Width)
                       where Pixel(with, x, y) != Pixel(without, x, y) select (X: x, Y: y, Color: Pixel(with, x, y))).ToList();
            if (ink.Count == 0) return "nothing is drawn";
            int left = ink.Min(p => p.X), top = ink.Min(p => p.Y), wide = ink.Max(p => p.X) + 1 - left, tall = ink.Max(p => p.Y) + 1 - top;
            int line = Math.Max(1, (int)(size + 0.001)), arm = (wide - line) / 2, colors = ink.Select(p => p.Color).Distinct().Count();
            return wide == tall && Math.Abs(wide - 11 * size) <= 2 && colors == 1 && ink.Count == 2 * wide * line - line * line
                && ink.All(p => p.X - left >= arm && p.X - left < arm + line || p.Y - top >= arm && p.Y - top < arm + line) ? null : $"{wide} by {tall}, {ink.Count} pixels in {colors} colors";
        }
        // Where something is in the window, with what its parents scale it by.
        Rect Placed(Control part) => new(part.TranslatePoint(default, window) ?? default, part.TranslatePoint(new Point(part.Bounds.Width, part.Bounds.Height), window) ?? default);

        (Control Open, Control[] Closed, double Edge) Tabs()
        {
            var tabs = ((Control)Parts.Get(files, "TabBand")).GetVisualDescendants().OfType<Control>().Where(c => c.Name == "tabBd" && c.IsEffectivelyVisible).ToArray();
            var open = tabs.Single(t => (bool)Parts.Get(Parts.Need(t.DataContext), "IsActive"));
            return (open, tabs.Where(t => t != open).ToArray(), In((Control)Parts.Get(Parts.Get(files, "ActiveTab"), "FootEdge")).Top);
        }

        // Where the tabs stand, by the rule: 2 and 4 px under the bar's top, 2 px over the page and at its edge.
        void Classic(string when)
        {
            var (open, closed, edge) = Tabs();
            double top = In(bar).Top;
            Say($"{when}: the page begins where the bar ends ({In(bar).Bottom}, {edge})", In(bar).Bottom == edge);
            Say($"{when}: the open tab stands from 2 px under the bar's top to 2 px over the page ({In(open).Top - top}, {In(open).Bottom - edge})",
                In(open).Top - top == 2 && In(open).Bottom - edge == 2);
            Say($"{when}: the closed ones stand 2 px lower and end at the page ({string.Join(" ", closed.Select(t => $"{In(t).Top - top}, {In(t).Bottom - edge}"))})",
                closed.Length == 2 && closed.All(t => In(t).Top - top == 4 && In(t).Bottom - edge == 0));
            // Windows cuts off what is taller than the room inside the padding, and with it the feet of g and y.
            foreach (var tab in closed.Append(open))
            {
                var padding = (Thickness)Parts.Get(tab, "Padding");
                double text = Label(tab).Bounds.Height, room = tab.Bounds.Height - padding.Top - padding.Bottom;
                Say($"{when}: \"{Label(tab).Text}\" has room for its whole height ({text} in {room})", text <= room);
            }
            Joined(when, open, closed, edge, 1);
        }

        // Down a tab's side into the page: one gray in the open tab, the page's white line under a closed one.
        void Joined(string when, Control open, Control[] closed, double edge, double scale)
        {
            using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("nothing was drawn");
            uint[] Down(Control tab) => [.. Enumerable.Range((int)Math.Round((edge - 3) * scale), (int)Math.Round(7 * scale))
                .Select(y => Pixel(frame, (int)((In(tab).Left + 5) * scale), y))];
            Say($"{when}: no line parts the open tab from its page ({Hex(Down(open))})", Down(open).All(c => c == 0xc0c0c0));
            foreach (var tab in closed)
                Say($"{when}: the page's white line runs under a closed tab ({Hex(Down(tab))})", Down(tab).Contains(0xffffffu));
            var place = In((Control)Parts.Need(open.GetVisualParent()));
            uint[] first = [.. Enumerable.Range((int)Math.Round(place.Left * scale) - 5, 5).Select(x => Pixel(frame, x, (int)((edge - 8) * scale)))];
            Say($"{when}: the open tab starts before its place in white ({Hex(first)})", first.Contains(0xffffffu) && first[^1] == 0xdfdfdf);
            Edges(when, open, scale);
            Edges(when, closed[0], scale);
            Corners(when, open, 2, scale);
        }

        // Windows 98 cuts both top corners of a tab: by two lines in its first line, by one in the next, and not after that.
        void Corners(string when, Control tab, int reach, double scale)
        {
            using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("nothing was drawn");
            var place = In((Control)Parts.Need(tab.GetVisualParent()));
            int line = (int)Math.Max(1, Math.Round(scale)), left = (int)Math.Round(place.Left * scale) - reach * line;
            int right = (int)Math.Round(place.Right * scale) + reach * line, top = (int)Math.Round(In(tab).Top * scale);
            char At(int x, int row) => Pixel(frame, x, top + row * line) switch { 0xffffff => 'W', 0xdfdfdf => 'w', 0x808080 => 'g', 0 => 'b', _ => '.' };
            string drawn = string.Join(", ", Enumerable.Range(0, 3).Select(row => string.Concat(Enumerable.Range(0, 3).Select(i => At(left + i * line, row)))
                + " " + string.Concat(Enumerable.Range(1, 3).Reverse().Select(i => At(right - i * line, row)))));
            Say($"{when}: both top corners of the open tab are cut ({drawn})", drawn == "..W W.., .Ww wb., Ww. .gb");
        }

        // A tab's right side: gray, then black, and nothing between them.
        void Edges(string when, Control tab, double scale)
        {
            using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("nothing was drawn");
            var at = In(tab);
            uint[] side = [.. Enumerable.Range((int)Math.Round(at.Right * scale) - 5, 9).Select(x => Pixel(frame, x, (int)((at.Bottom - 8) * scale)))];
            Say($"{when}: \"{Label(tab).Text}\" ends in gray and black ({Hex(side)})",
                string.Join("", side.Select(c => c == 0x808080 ? 'g' : c == 0 ? 'b' : '.')).Contains("gb"));
        }
        // A button beside the tabs is one of the bar's own raised buttons: as tall as minimize, level with it, the same edges.
        void Raised(string when, string name, double scale)
        {
            var (button, like) = (In(Named(name)), In(Named("MinimizeBtn")));
            Say($"{when}: {name} stands as minimize does ({button.Top}, {button.Height}; {like.Top}, {like.Height})", button.Top == like.Top && button.Height == like.Height);
            var (mine, its) = (Bevel(Named(name), scale), Bevel(Named("MinimizeBtn"), scale));
            Say($"{when}: {name} is raised ({Hex(mine)}; {Hex(its)})", mine.SequenceEqual(its));
        }
        // Three pixels in from each side of a button, a little under its top.
        uint[] Bevel(Control button, double scale)
        {
            using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("nothing was drawn");
            var at = In(button);
            int left = (int)Math.Round(at.Left * scale), right = (int)Math.Round(at.Right * scale), top = (int)Math.Round(at.Top * scale), foot = (int)Math.Round(at.Bottom * scale);
            return [.. Enumerable.Range(0, 3).SelectMany(i => new[]
            {
                Pixel(frame, left + i, top + 4), Pixel(frame, right - 1 - i, top + 4), Pixel(frame, left + 4, top + i), Pixel(frame, left + 4, foot - 1 - i),
            })];
        }
        // How far any pixel of the window buttons is from a gray, beyond the bar behind them. Letters smoothed in color have
        // red and blue edges.
        int MarkColor()
        {
            using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("nothing was drawn");
            // The X is red in Light, so there only green against blue tells: a red has as much of both, a colored edge doesn't.
            int Most(Rect at, bool red)
            {
                int Tint(int x, int y)
                {
                    uint c = Pixel(frame, x, y);
                    int b = (int)(c >> 16) & 255, g = (int)(c >> 8) & 255, r = (int)c & 255;   // the frame has blue first
                    return red ? Math.Abs(g - b) : Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
                }
                int behind = Tint((int)at.Left + 1, (int)at.Center.Y);
                return Enumerable.Range((int)at.Left + 1, (int)at.Width - 2).SelectMany(x => Enumerable.Range((int)at.Top + 1, (int)at.Height - 2).Select(y => Tint(x, y))).Max() - behind;
            }
            return Math.Max(Most(In(Named("MinimizeBtn")).Union(In(Named("MaximizeBtn"))), false), Most(In(Named("CloseBtn")), true));
        }
        // How bright the magnifier is drawn, red, green and blue added up: its pixel that differs most from what is behind it.
        int Ink()
        {
            using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("nothing was drawn");
            var at = In(Named("TitleSearchIcon"));
            static (int R, int G, int B) Split(uint c) => ((int)(c >> 16) & 255, (int)(c >> 8) & 255, (int)c & 255);
            var behind = Split(Pixel(frame, (int)at.Left + 1, (int)at.Center.Y));
            return Enumerable.Range((int)at.Left + 2, (int)at.Width - 4).SelectMany(x => Enumerable.Range((int)at.Top + 1, (int)at.Height - 2).Select(y => Split(Pixel(frame, x, y))))
                .OrderByDescending(c => Math.Abs(c.R - behind.R) + Math.Abs(c.G - behind.G) + Math.Abs(c.B - behind.B)).Select(c => c.R + c.G + c.B).First();
        }
        Control Named(string name) => window.GetVisualDescendants().OfType<Control>().Single(c => c.Name == name);
        static TextBlock Label(Control tab) => tab.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "tabLbl");
        static string Hex(uint[] row) => string.Join(" ", row.Select(c => c.ToString("x6")));
        Rect In(Visual v) => new(v.TranslatePoint(default, window) ?? throw new InvalidOperationException("not in the window"), v.Bounds.Size);
        void Picture(string name) { if (pictures != null) window.CaptureRenderedFrame()?.Save(Path.Combine(pictures, name + ".png"), new PngBitmapEncoderOptions()); }
        static void Wait(Task task) { for (int i = 0; i < 300 && !task.IsCompleted; i++) Run(1); Run(10); }
        static void Run(int times)
        {
            for (int i = 0; i < times; i++)
            {
                // An app that never comes to rest keeps RunJobs busy forever, so that is a failure here too.
                using (new Timer(_ => { Console.WriteLine("FAIL the app hangs"); Environment.Exit(1); }, null, 60_000, Timeout.Infinite))
                    Dispatcher.UIThread.RunJobs();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Thread.Sleep(10);
            }
        }
    }

    private static unsafe uint Pixel(Bitmap picture, int x, int y)
    {
        uint pixel = 0;
        picture.CopyPixels(new PixelRect(x, y, 1, 1), (IntPtr)(&pixel), 4, 4);
        return pixel & 0xffffff;
    }

    private static void Say(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) _failed++;
    }
}
