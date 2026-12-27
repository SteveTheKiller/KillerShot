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
        var root = (Grid)Parts.Get(window, "RootGrid");
        var bar = window.GetVisualDescendants().OfType<Control>().Single(g => g.Name == "TitleBarGrid");

        // The open tab's shadow falls on both sides of it, at the ends of the strip too. Light has the darkest one.
        Theme("Light");
        foreach (bool hidden in new[] { false, true })
        {
            Toolbar(hidden);
            object[] all = [.. ((System.Collections.IEnumerable)Parts.Get(files, "Tabs")).Cast<object>().Where(t => (bool)Parts.Get(t, "IsStripVisible"))];
            foreach (object tab in all)
            {
                Wait((Task)Parts.Need(Parts.Run(files, "SelectTab", tab)));
                Run(20);
                var at = In(Tabs().Open);
                using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("nothing was drawn");
                // How much darker it is beside the tab above its foot than near its top, where the shadow is gone. The grain is averaged out.
                double Light(double x, int down) => Enumerable.Range((int)Math.Round(x) - 1, 3).SelectMany(c => Enumerable.Range((int)at.Top + down, 5).Select(y => (Pixel(frame, c, y) >> 8) & 255)).Average(c => c);
                double left = Light(at.Left - 2, 4) - Light(at.Left - 2, 15), right = Light(at.Right + 1, 4) - Light(at.Right + 1, 15);
                Say($"{(hidden ? "in the title bar" : "in their own row")}, tab {Array.IndexOf(all, tab) + 1} open: its shadow falls to the left and right ({left:0}, {right:0})", left > 8 && right > 8);
                // The page goes on where the tab ends, and so does the shadow on its side.
                var page = In((Control)Parts.Get(Parts.Get(files, "ActiveTab"), "FootEdge"));
                double Down(double x) => Enumerable.Range((int)Math.Round(x) - 1, 3).SelectMany(c => Enumerable.Range((int)page.Top + 60, 60).Select(y => (Pixel(frame, c, y) >> 8) & 255)).Average(c => c);
                double side = Down(page.Left - 16) - Down(page.Left - 2);
                Say($"{(hidden ? "in the title bar" : "in their own row")}, tab {Array.IndexOf(all, tab) + 1} open: the page's shadow falls to its left ({side:0})", side > 15);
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
        bool Up() => ReferenceEquals(((Control)Parts.Get(files, "TabBand")).Parent, root);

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
            Say($"{when}: the open tab starts before its place in white ({Hex(first)})", first.Contains(0xffffffu) && first[^1] == 0xc0c0c0);
            Edges(when, open, scale);
            Edges(when, closed[0], scale);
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
            var at = In(Named("MinimizeBtn")).Union(In(Named("CloseBtn")));
            int Tint(int x, int y)
            {
                uint c = Pixel(frame, x, y);
                int r = (int)(c >> 16) & 255, g = (int)(c >> 8) & 255, b = (int)c & 255;
                return Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
            }
            int behind = Tint((int)at.Left + 1, (int)at.Center.Y);
            return Enumerable.Range((int)at.Left + 1, (int)at.Width - 2).SelectMany(x => Enumerable.Range((int)at.Top + 1, (int)at.Height - 2).Select(y => Tint(x, y))).Max() - behind;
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
        static void Run(int times) { for (int i = 0; i < times; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Thread.Sleep(10); } }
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
