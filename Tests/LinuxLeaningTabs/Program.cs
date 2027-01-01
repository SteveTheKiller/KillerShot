using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;

// The Files tabs in the title bar while a wide sidebar has pushed the page in under them: the row leans, so that the open tab
// still stands on its page. With the sidebar at its usual width, in 98SE and in their own row they are upright. It starts the
// whole built Linux app without a display and opens no window. Run it on Linux:
//   dotnet LinuxLeaningTabs.dll <folder with KillerShot.dll> [folder for pictures]
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        string? pictures = args.Length > 1 ? Directory.CreateDirectory(args[1]).FullName : null;
        string home = Directory.CreateTempSubdirectory("kst-lean").FullName;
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
        Parts.SetStatic(T("KillerShot.Controls.Anim"), "Enabled", false);   // every place is the last one at once
        var window = (Window)Parts.Get(Parts.Need(Application.Current), "EditorWindow");
        (window.Width, window.Height) = (1280, 720);
        Run(40);

        object library = Parts.Get(window, "Library");
        Parts.Run(library, "SetView", "files");
        Run(30);
        object files = Parts.Get(library, "FilesWorkspace");
        var strip = (ItemsControl)Parts.Get(files, "TabStrip");
        var host = (Control)Parts.Get(window, "TitleTabHost");
        object dock = Parts.Get(window, "NavigationDock");
        MethodInfo getLean = Parts.Need(T("KillerShot.Controls.CutTab").GetMethod("GetLean", All));
        foreach (string name in new[] { "Lodging", "Paying guests" }) New(name);
        Toolbar(hidden: true);

        Side("Left", 220);
        Say("beside a sidebar at its usual width the tabs are in the title bar and upright", Up() && Leans().All(l => l is null));
        foreach (var (side, wide) in new[] { ("Left", 560), ("Right", 340) })
        {
            Side(side, wide);
            string where = $"sidebar {wide} wide on the {side.ToLowerInvariant()}";
            foreach (object tab in Shown())
            {
                Select(tab);
                Stands($"{where}, tab {Shown().IndexOf(tab) + 1} open");
            }
            Picture($"{side}-{wide}");
            Parts.Set(dock, "IsMinimized", true);
            Run(40);
            Say($"{where}, then closed: upright again", Up() && Leans().All(l => l is null));
            Parts.Set(dock, "IsMinimized", false);
            Run(40);
            Stands($"{where}, and opened again");
        }

        // A tab is dropped on another one and takes its place. The row is the same, and the tab that moved has the new place's edges.
        Side("Left", 560);
        object moved = Shown()[0];
        double[] before = Places();
        Parts.Run(files, "MoveTab", moved, 2);
        Run(30);
        Select(moved);
        Say("a tab dropped at the end is the last one", Shown()[2] == moved);
        Stands("the tab that was dropped is open");
        Parts.Run(files, "MoveTab", moved, 0);
        Run(30);
        Select(moved);
        Stands("and dropped at the front again");
        Say($"every tab is back where it was ({string.Join(" ", Places())}, was {string.Join(" ", before)})", before.Length == 3);

        // More tabs than fit: the others are behind the arrow, and only the ones that show lean.
        for (int i = 0; i < 6; i++) New("More " + i);
        foreach (var (side, wide) in new[] { ("Left", 560), ("Right", 340) })
        {
            Side(side, wide);
            string where = $"nine tabs, sidebar {wide} wide on the {side.ToLowerInvariant()}";
            object[] all = [.. Tabs()];
            Select(all[0]);
            Say($"{where}: {Shown().Count} show and there is an arrow", Shown().Count is >= 3 and < 9 && Named("TabOverflowButton").IsEffectivelyVisible);
            Stands($"{where}, the first open");
            Select(all[^1]);
            Say($"{where}: the last one shows once it is open", Shown().Contains(all[^1]) && !Shown().Contains(all[0]));
            Stands($"{where}, the last open");
            Say($"{where}: a hidden tab has no lean", Tabs().Where(t => !Shown().Contains(t)).All(t => Lean(t) is null));
            Picture($"{side}-{wide}-nine");
        }

        // In steps, as on the way of a slide or a drag of the sidebar's edge: whenever they are up the open tab stands on its page.
        var bad = new List<string>();
        int up = 0;
        for (int wide = 220; wide <= 600; wide += 20)
        {
            Side("Left", wide);
            if (!Up()) continue;
            up++;
            if (Fault() is { } fault) bad.Add($"{wide}: {fault}");
        }
        Say($"at {up} widths of the sidebar the open tab stands on its page ({string.Join(", ", bad.Take(3))})", up > 10 && bad.Count == 0);

        Side("Left", 560);
        window.Width = 900;
        Run(40);
        Say("in a window too narrow for them they go to their own row, upright", !Up() && Leans().All(l => l is null));
        window.Width = 1280;
        Run(40);
        Stands("in a wide window again");
        Theme("SE98");
        Say("98SE's tabs never lean", Leans().All(l => l is null));
        Theme("Light");
        Stands("back in Light");
        Picture("Light");
        Parts.Run(window, "ApplyAppScale", 1.25, false);
        window.Width = 1600;
        Run(40);
        Stands("in an app at 125%");
        Parts.Run(window, "ApplyAppScale", 1.0, false);
        window.Width = 1280;
        Run(40);
        Toolbar(hidden: false);
        Say("under a showing toolbar they have their own row, upright", !Up() && Leans().All(l => l is null));

        Directory.Delete(home, true);
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed == 0 ? 0 : 1;

        void New(string name) { Wait((Task)Parts.Need(Parts.Run(files, "NewTab", Directory.CreateDirectory(Path.Combine(home, name)).FullName))); Run(10); }
        List<object> Tabs() => [.. ((System.Collections.IEnumerable)Parts.Get(files, "Tabs")).Cast<object>()];
        List<object> Shown() => [.. Tabs().Where(t => (bool)Parts.Get(t, "IsStripVisible"))];
        Control Holder(object tab) => Parts.Need(strip.ContainerFromItem(tab));
        object? Lean(object tab) => getLean.Invoke(null, [Holder(tab)]);
        IEnumerable<object?> Leans() => Tabs().Select(Lean);
        double[] Places() => [.. Shown().Select(t => Math.Round(X(Holder(t), 0), 1))];
        double X(Visual on, double x) => Parts.Need<object>(on.TranslatePoint(new Point(x, 0), host)) is Point p ? p.X : double.NaN;
        Control Named(string name) => window.GetVisualDescendants().OfType<Control>().Single(c => c.Name == name);
        bool Up() => ReferenceEquals(((Control)Parts.Get(files, "TabBand")).Parent, host);
        void Select(object tab) { Wait((Task)Parts.Need(Parts.Run(files, "SelectTab", tab))); Run(20); }
        void Stands(string when) { string? fault = Fault(); Say($"{when}: the row leans and the open tab stands on its page{(fault is null ? "" : " (" + fault + ")")}", fault is null && Leans().Any(l => l is not null)); }

        // What is wrong with the row, or nothing. Edges run from the foot up, in units of the row.
        string? Fault()
        {
            if (!Up()) return "it is in its own row";
            var page = (Control)Parts.Get(Parts.Get(files, "ActiveTab"), "FootEdge");
            double left = X(page, 0), right = X(page, page.Bounds.Width), lead = X(Named("TitleLead"), Named("TitleLead").Bounds.Width), buttons = X((Control)Parts.Need(Named("CloseBtn").Parent), 0);
            double last = double.NaN;
            foreach (object tab in Shown())
            {
                var holder = Holder(tab);
                double from = X(holder, 0), to = X(holder, holder.Bounds.Width);
                if (!double.IsNaN(last) && Math.Abs(from - last) > 0.6) return $"a gap of {from - last:0.#} before a tab";
                last = to;
                bool open = (bool)Parts.Get(tab, "IsActive");
                double footFrom = from, footTo = to, topFrom = from, topTo = to;
                if (Lean(tab) is { } lean)
                {
                    if ((bool)Parts.Get(lean, "Open") != open) return "the lean is for another open tab";
                    if (Math.Abs(to - from - (double)Parts.Get(lean, "Width")) > 0.6) return $"a tab is {to - from:0.#} wide and its lean {Parts.Get(lean, "Width"):0.#}";
                    var (start, end) = (((double X, double Y)[])Parts.Get(lean, "Start"), ((double X, double Y)[])Parts.Get(lean, "End"));
                    double at = from - (double)Parts.Get(lean, "Left");
                    (footFrom, footTo, topFrom, topTo) = (at + start[0].X, at + end[0].X, at + start.Min(p => p.X), at + end.Max(p => p.X));
                    // The icon, the name and the X are clear of both edges.
                    var inside = holder.GetVisualDescendants().OfType<Control>().Single(c => c.Name == "tabContents");
                    double a = X(inside, 0), b = X(inside, inside.Bounds.Width);
                    if (b - a < 80) return $"only {b - a:0.#} for icon and name";
                    if (a < at + (double)Parts.Get(lean, "NameFrom") - 1 && a < from + 6 || b > to + 1) return $"its name runs over the edge ({a:0.#} to {b:0.#})";
                }
                if (open && (footFrom < left - 1 || footTo > right + 1)) return $"its foot is at {footFrom:0.#} to {footTo:0.#}, the page at {left:0.#} to {right:0.#}";
                if (topFrom < lead || topTo > buttons) return $"it reaches from {topFrom:0.#} to {topTo:0.#}, and the room is {lead:0.#} to {buttons:0.#}";
                last = to;
                if (tab == Shown()[^1] && X(Named("NewTabButton"), 0) < topTo - 1) return "the + lies over the last tab";
            }
            return X(Named("NewTabButton"), Named("NewTabButton").Bounds.Width) > buttons ? "the + lies under the window's buttons" : null;
        }

        void Side(string side, double wide)
        {
            Parts.Set(dock, "PaneWidth", wide);
            Type sides = Parts.Need(dock.GetType().GetProperty("Side")).PropertyType;
            Parts.Run(dock, "DockTo", Enum.Parse(sides, side));
            Parts.Set(dock, "PaneWidth", wide);
            Parts.Run(dock, "RefreshLayout");
            Run(40);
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
        void Picture(string name)
        {
            if (pictures is null) return;
            using var frame = window.CaptureRenderedFrame();
            frame?.Save(Path.Combine(pictures, name + ".png"));
        }
    }

    private static void Say(string what, bool right)
    {
        Console.WriteLine((right ? "PASS: " : "FAIL: ") + what);
        if (!right) _failed++;
    }

    private static void Run(int times)
    {
        for (int i = 0; i < times; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Thread.Sleep(5);
        }
    }

    private static void Wait(Task task)
    {
        for (int i = 0; i < 400 && !task.IsCompleted; i++) Run(1);
        if (!task.IsCompletedSuccessfully) throw new InvalidOperationException("It didn't finish: " + task.Exception);
    }
}
