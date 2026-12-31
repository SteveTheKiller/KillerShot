using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

// A right-click on a collection that isn't selected opens that collection's menu, and only that one. It starts the whole
// built Linux app without a display, on settings of its own, and opens no window. Run it on Linux:
//   dotnet LinuxCollectionMenu.dll <folder with KillerShot.dll>
internal static class Program
{
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        string home = Directory.CreateTempSubdirectory("kst-menu").FullName;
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

        Parts.RunStatic(app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", (System.Reflection.BindingFlags)60) != null),
            "UseFolder", Directory.CreateDirectory(Path.Combine(home, "settings")).FullName);
        Parts.RunStatic(T("Services.CaptureLibrary"), "UseFolder", Path.Combine(home, "library"));
        foreach (var action in Enum.GetValues(T("Capture.ShortcutAction")))
            Parts.RunStatic(T("Services.CaptureSettings"), "SetShortcutText", action, "");   // nothing to grab
        Parts.SetStatic(T("App"), "Args", new[] { "--theme", "Dark" });
        var builder = ((AppBuilder)typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0)
            .MakeGenericMethod(T("App")).Invoke(null, null)!).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)Parts.GetStatic(app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", (System.Reflection.BindingFlags)60) != null), "Fonts"))
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        builder.SetupWithLifetime(new ClassicDesktopStyleApplicationLifetime());

        var running = Parts.Need(Application.Current);
        var window = (Window)Parts.Get(running, "EditorWindow");
        foreach (bool slow in new[] { false, true })
        {
            // Each round takes a collection that isn't selected, so the press selects it and the album loads its rows again.
            var row = Until(() => window.GetVisualDescendants().OfType<ListBoxItem>().FirstOrDefault(r => !r.IsSelected && r.ContextMenu != null
                && r.FindAncestorOfType<ListBox>()?.GetType().Name == "CollectionBrowser"));
            var at = row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), window) ?? throw new InvalidOperationException("the row has no place");
            object choice = Parts.Need(row.DataContext);
            string collection = (string)Parts.Get(choice, "Name");
            window.MouseMove(at);
            Button("MouseDown", at);
            // The list has changed, as it does when a folder is read for the first time, so all its rows are made again.
            Parts.RunStatic(T("Services.CaptureLibrary"), "CreateCollection", slow ? "Slow" : "Quick", null, null);
            // A quick click lets go before the new rows are there, a slow one once the app is idle again.
            Dispatcher.UIThread.RunJobs(slow ? DispatcherPriority.SystemIdle : DispatcherPriority.Background);
            Button("MouseUp", at);
            for (int i = 0; i < 5; i++) Dispatcher.UIThread.RunJobs();
            var open = ((IEnumerable<ContextMenu>)Parts.GetStatic(app.GetType("KillerFamily.Compat.ContextMenu", true)!, "OpenNow")).ToArray();
            string which = $"a {(slow ? "slow" : "quick")} right-click on {collection}";
            Say($"{which} opens one menu ({open.Length})", open.Length == 1);
            Say("and it is the collection's own", open.Any(menu => menu.Parent?.Parent is ListBoxItem { DataContext: { } on } && Equals(Parts.Get(on, "Name"), collection)
                || menu.PlacementTarget is ListBoxItem { DataContext: { } target } && Equals(Parts.Get(target, "Name"), collection)));
            foreach (var menu in open) menu.Close();
            for (int i = 0; i < 5; i++) Dispatcher.UIThread.RunJobs();
        }

        // Picking a collection in the toolbar's list fills that list again. It must not do so while the click still chooses. A long
        // name makes the list wider, and then the toolbar has to be fitted again.
        Parts.RunStatic(T("Services.CaptureLibrary"), "CreateCollection", "Screenshots for the big newsletter in January", null, null);
        window.Width = 900;
        Wait(1500);
        Exception? thrown = null;
        Dispatcher.UIThread.UnhandledException += (_, e) => { thrown = e.Exception; e.Handled = true; };
        var picker = (ComboBox)Parts.Need(Parts.Need(window.FindControl<ContentControl>("ToolbarCollectionHost")).Content);
        int entries = picker.Items.Count;
        for (int i = 0; i < entries && thrown == null; i++)
        {
            picker.IsDropDownOpen = true;
            Wait(200);
            var entry = (ComboBoxItem)Parts.Need(picker.Items[i]);
            string name = (string)Parts.Need(entry.Content);
            var card = Parts.Need(TopLevel.GetTopLevel(entry));
            var middle = entry.TranslatePoint(new Point(entry.Bounds.Width / 2, entry.Bounds.Height / 2), card) ?? throw new InvalidOperationException("the entry has no place");
            card.MouseMove(middle);
            card.MouseDown(middle, MouseButton.Left);
            card.MouseUp(middle, MouseButton.Left);
            Wait(400);
            string shown = (picker.SelectedItem as ComboBoxItem)?.Content as string ?? "nothing";
            Say($"a click on {name} in the toolbar's list picks it ({shown}, {picker.Items.Count} entries{(thrown == null ? "" : ", " + thrown.GetType().Name)})", thrown == null && shown == name && picker.Items.Count == entries);
            double Left(Control one) => one.TranslatePoint(default, window)?.X ?? throw new InvalidOperationException(one.Name + " has no place");
            double end = Left(picker) + picker.Bounds.Width;
            var after = Parts.Need(window.FindControl<Panel>("RightBar")).Children.Append(Parts.Need(window.FindControl<Control>("MoreBtn"))).Where(c => c.IsEffectivelyVisible).ToArray();
            Say($"and no button is under the list or past the window's edge ({end:0} to {after.Min(Left):0}, {after.Max(c => Left(c) + c.Bounds.Width):0} of {window.Bounds.Width:0})",
                after.Min(Left) >= end && after.All(c => Left(c) + c.Bounds.Width <= window.Bounds.Width));
        }

        Directory.Delete(home, true);
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed;

        // Straight to the window, because the headless helpers run every waiting job before and after a click.
        void Button(string what, Point at)
        {
            var input = Parts.Need(window.PlatformImpl);
            var method = Parts.Need(typeof(HeadlessWindowExtensions).Assembly.GetType("Avalonia.Headless.IHeadlessWindow")?.GetMethod(what));
            method.Invoke(input, [at, MouseButton.Right, what == "MouseDown" ? RawInputModifiers.RightMouseButton : RawInputModifiers.None]);
        }
        void Wait(int ms) => Dispatcher.UIThread.MainLoop(new CancellationTokenSource(ms).Token);
        // The app's own loop, a piece at a time, until something is there.
        X Until<X>(Func<X?> seen) where X : class
        {
            for (int i = 0; i < 200 && seen() == null; i++) Dispatcher.UIThread.MainLoop(new CancellationTokenSource(50).Token);
            return Parts.Need(seen(), "a collection that isn't selected");
        }
    }

    private static void Say(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) _failed++;
    }
}
