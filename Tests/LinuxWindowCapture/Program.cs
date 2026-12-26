using System.Diagnostics;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;

// Where KillerShot offers a Window capture on Linux. A Wayland desktop shows no program's windows to another, so
// there it would take the whole screen and is offered nowhere; under X11 it is offered everywhere. It drives the
// built Linux app without a display, saves pictures of what it checked, and opens no window. Run it on Linux:
//   dotnet LinuxWindowCapture.dll <folder with KillerShot.dll> <wayland or x11> <picture folder> [command]
// With "command" it starts the whole app for "--capture window", as a key set up in the desktop's settings does, first
// with KillerShot closed and then, from a second process, with it running. "keys portal.py", under dbus-run-session,
// checks who gets Print on GNOME instead.
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static Assembly _app = null!;
    private static string _session = "", _pictures = "";
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        _session = args[1];
        _pictures = Directory.CreateDirectory(args[2]).FullName;
        bool offered = _session == "x11";
        // Before the app reads them. No session bus either, so no desktop is asked for anything.
        Environment.SetEnvironmentVariable("WAYLAND_DISPLAY", offered ? null : "none");
        Environment.SetEnvironmentVariable("XDG_SESSION_TYPE", _session);
        bool keys = args.Length > 4 && args[3] == "keys";
        if (!keys) Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", "unix:path=/nonexistent");
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
        _app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);

        bool second = args.Length > 3 && args[3] == "second";
        string settings = Directory.CreateTempSubdirectory("kst-window").FullName;
        if (args.Length > 3 && !second)
        {
            // This run's own instance lock and wake socket, which the second process finds too.
            Environment.SetEnvironmentVariable("XDG_DATA_HOME", Directory.CreateDirectory(Path.Combine(settings, "data")).FullName);
            Environment.SetEnvironmentVariable("XDG_RUNTIME_DIR", Directory.CreateDirectory(Path.Combine(settings, "run")).FullName);
        }
        Settings.GetMethod("UseFolder", All)!.Invoke(null, [settings]);
        T("Services.CaptureLibrary").GetMethod("UseFolder", All)!.Invoke(null, [Path.Combine(settings, "library")]);
        var type = T("App");
        var builder = ((AppBuilder)typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0)
            .MakeGenericMethod(type).Invoke(null, null)!).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)_app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", All) != null).GetProperty("Fonts", All)!.GetValue(null)!)
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        if (args.Length > 3 && !keys)
        {
            type.GetField("Args", All)!.SetValue(null, new[] { "--capture", "window" });
            int code = second ? builder.StartWithClassicDesktopLifetime([]) : Command(builder, offered, args);
            Directory.Delete(settings, true);
            return code;
        }
        type.GetField("Args", All)!.SetValue(null, new[] { "--theme", "Dark" });
        // No desktop lifetime here, so the app's own start stops at its last step; the kit is loaded below.
        try { builder.SetupWithoutStarting(); }
        catch (InvalidOperationException) { }
        type.GetMethod("InitializeKit", All)!.Invoke(null, null);
        if (keys)
        {
            PrintScreen(args[4]);
            Directory.Delete(settings, true);
            Console.WriteLine(_failed == 0 ? $"PASS {_session} keys" : $"{_failed} FAILED {_session} keys");
            return _failed;
        }

        // The mode someone used last, under X11 or in 2.0.0.
        var saved = T("Services.CaptureSettings").GetProperty("LastMode", All)!;
        saved.SetValue(null, Mode("Window"));

        CaptureBar(offered);
        if (offered) LiveScreen();
        Requests(offered);
        TrayMenu(offered);
        MainWindow(offered);
        GnomeKeys(offered);
        Words();
        Say("the saved mode is still the one the person used", SavedMode() == "Window");

        Directory.Delete(settings, true);
        Console.WriteLine(_failed == 0 ? $"PASS {_session}" : $"{_failed} FAILED {_session}");
        return _failed;
    }

    // The shade of a capture being picked lies over the screen, and no Linux desktop keeps a window out of a picture. A
    // scene of the screen and a recording show the desktop from before it until it is gone. There is no X server here, so
    // reading the real screen throws, which tells the two apart.
    private static void LiveScreen()
    {
        var pixels = new byte[1920 * 1080 * 4];
        for (int i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 1], pixels[i + 3]) = ((byte)(i / 4 % 1920 / 8), (byte)(i / 4 / 1920 / 8), 255);
        var place = Activator.CreateInstance(T("Native.Win32+RECT"), 800, 400, 1000, 500)!;
        var grabber = Activator.CreateInstance(T("Capture.ScreenGrabber"), All, null, [place, false], null)!;
        var picture = new byte[200 * 100 * 4];
        string Read()
        {
            Array.Clear(picture);
            try { if (!(bool)Parts.Run(grabber, "Grab", picture)!) return "nothing"; }
            catch (TargetInvocationException) { return "the screen itself"; }
            for (int y = 0; y < 100; y++)
                for (int x = 0; x < 200; x++)
                    if (picture[(y * 200 + x) * 4] != (800 + x) / 8 || picture[(y * 200 + x) * 4 + 1] != (400 + y) / 8) return $"something else at {x}, {y}";
            return "the desktop from before";
        }
        string before = Read();
        Say("without a capture, the screen itself is read", before == "the screen itself", before);
        var selector = Activator.CreateInstance(T("Shell.RegionSelector"), All, null, [Frozen(out _, pixels), false, false, Mode("Region"), false], null)!;
        Parts.Run(selector, "RunAsync");
        Pump();
        string during = Read();
        Say("while a capture is picked, the picture is the desktop from before", during == "the desktop from before", during);
        Parts.Run(selector, "Cancel");
        string closing = Read();
        Say("it still is while the desktop takes the shade away", closing == "the desktop from before", closing);
        Say("then the screen itself is read again", Until(() => Read() == "the screen itself"), Read());
    }

    private static object Frozen(out object monitor, byte[]? pixels = null)
    {
        var rectangle = Activator.CreateInstance(T("Native.Win32+RECT"), 0, 0, 1920, 1080)!;
        monitor = Activator.CreateInstance(T("Capture.MonitorBounds"), IntPtr.Zero, rectangle, true)!;
        var monitors = Array.CreateInstance(monitor.GetType(), 1);
        monitors.SetValue(monitor, 0);
        var frozen = T("Capture.FrozenDesktop").GetConstructors(All).First(c => !c.IsStatic);
        object?[] values = [rectangle, pixels ?? new byte[1920 * 1080 * 4], monitors, Array.CreateInstance(T("Capture.WindowBounds"), 0), .. frozen.GetParameters().Skip(4).Select(p => p.DefaultValue)];
        return frozen.Invoke(values);
    }

    // A key set up for "killershot --capture window", from the launch to Escape, with Window as the mode used last.
    private static int Command(AppBuilder builder, bool offered, string[] args)
    {
        foreach (var action in Enum.GetValues(T("Capture.ShortcutAction")))
            T("Services.CaptureSettings").GetMethod("SetShortcutText", All)!.Invoke(null, [action, ""]);   // nothing to grab
        T("Services.CaptureSettings").GetProperty("LastMode", All)!.SetValue(null, Mode("Window"));
        var life = new ClassicDesktopStyleApplicationLifetime();
        builder.SetupWithLifetime(life);
        var capture = Application.Current!.GetType().GetProperty("Capture", All)!.GetValue(Application.Current)!;
        var freeze = capture.GetType().GetProperty("Freeze", All)!;
        freeze.SetValue(capture, Expression.Lambda(freeze.PropertyType, Expression.Constant(Frozen(out _)), Expression.Parameter(typeof(bool))).Compile());

        Asked("with KillerShot closed");
        var start = new ProcessStartInfo(Environment.ProcessPath!);
        foreach (string value in new[] { typeof(Program).Assembly.Location, args[0], args[1], args[2], "second" }) start.ArgumentList.Add(value);
        using var other = Process.Start(start)!;
        Asked("with KillerShot running");
        Say("the second launch hands its command over and ends", Until(() => other.HasExited) && other.ExitCode == 0);
        if (!other.HasExited) other.Kill();
        void Run() => Application.Current!.GetType().GetMethod("TestRunRemoteCommand", All)!.Invoke(Application.Current, ["capture"]);
        Run();
        Asked("with Window used last");
        // A mode the person picks in the bar is kept even after Escape, so the checks above would see one KillerShot wrote.
        Run();
        Asked("with another mode picked", "Monitor");
        Console.WriteLine(_failed == 0 ? $"PASS {_session} command" : $"{_failed} FAILED {_session} command");
        return _failed;

        void Asked(string when, string? pick = null)
        {
            string wanted = offered ? "Window" : "Region";
            Window? Bar() => life.Windows.FirstOrDefault(w => w.GetType().Name == "CaptureBar" && w.IsVisible);
            bool opened = Until(() => Bar() != null);
            Say($"{when}, the capture bar opens", opened);
            if (!opened) return;
            var modes = Bar()!.GetVisualDescendants().OfType<ComboBox>().Single();
            Say($"{when}, the bar is on {wanted}", (modes.SelectedItem as ComboBoxItem)?.Content + "" == wanted);
            if (pick != null) modes.SelectedItem = modes.Items.OfType<ComboBoxItem>().Single(i => i.Content + "" == pick);
            life.Windows.First(w => w.GetType().Name == "RegionOverlay").KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Say($"{when}, Escape closes it", Until(() => Bar() == null && !(bool)capture.GetType().GetProperty("IsBusy", All)!.GetValue(capture)!));
            Say($"{when}, nothing is captured", capture.GetType().GetProperty("Last", All)!.GetValue(capture) == null);
            Say($"{when}, the saved mode is {pick ?? "still Window"}", SavedMode() == (pick ?? "Window"));
        }
    }

    private static string SavedMode() => Settings.GetMethod("Get", All, [typeof(string)])!.Invoke(null, ["LastMode"]) + "";

    private static bool Until(Func<bool> seen)
    {
        for (int i = 0; i < 1000 && !seen(); i++) { Thread.Sleep(20); Pump(); }
        return seen();
    }

    private static void CaptureBar(bool offered)
    {
        var desktop = Frozen(out var monitor);
        var mode = T("Shell.CaptureController").GetMethod("Resolve", All)!.Invoke(null, [Action("LastMode"), null]);
        var selector = Activator.CreateInstance(T("Shell.RegionSelector"), All, null, [desktop, false, true, mode, false], null)!;
        var bar = (Window)Activator.CreateInstance(T("Shell.CaptureBar"), All, null, [selector, monitor], null)!;
        bar.Show();
        Pump();
        var modes = bar.GetVisualDescendants().OfType<ComboBox>().Single();
        Say("the capture bar", offered, modes.Items.OfType<ComboBoxItem>().Any(i => i.Content + "" == "Window"));
        string wanted = offered ? "Window" : "Region";
        Say($"with Window used last, the bar opens on {wanted}", (modes.SelectedItem as ComboBoxItem)?.Content + "" == wanted);
        Picture(bar, "bar");
        // Without a display the open list is drawn inside the bar's own window, so make room for it.
        if (bar.Content is Control row) { row.Height = row.Bounds.Height; row.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top; }
        bar.SizeToContent = SizeToContent.Manual;
        bar.Height = 190;
        Pump();
        modes.IsDropDownOpen = true;
        for (int i = 0; i < 20; i++) { Thread.Sleep(20); Pump(); }
        Picture(bar, "bar-list");
        modes.IsDropDownOpen = false;
        Pump();
    }

    // A key someone set up for the Window command in the desktop's own settings still arrives.
    private static void Requests(bool offered)
    {
        var resolve = T("Shell.CaptureController").GetMethod("Resolve", All)!;
        string wanted = offered ? "Window" : "Region";
        Say($"the Window command starts {wanted}", resolve.Invoke(null, [Action("Window"), null]) + "" == wanted);
        Say($"a request for Window starts {wanted}", resolve.Invoke(null, [null, Mode("Window")]) + "" == wanted);
        Say("Monitor is still Monitor", resolve.Invoke(null, [Action("Monitor"), null]) + "" == "Monitor");
    }

    private static void TrayMenu(bool offered)
    {
        var host = Activator.CreateInstance(T("Shell.TrayHost"), true)!;
        if (!offered)
        {
            // The keys the desktop is asked for. Under X11 the app would grab them itself, which needs a display.
            host.GetType().GetMethod("RegisterShortcuts", All)!.Invoke(host, null);
            string asked = host.GetType().GetField("_portalKeys", All)!.GetValue(host) + "";
            Say("the keys the desktop is asked for", offered, asked.Contains("Window="));
            Say("the other keys are still asked for", asked.Contains("LastMode=") && asked.Contains("Monitor="));
        }
        foreach (var action in Enum.GetValues(T("Capture.ShortcutAction")))
            T("Services.CaptureSettings").GetMethod("SetShortcutText", All)!.Invoke(null, [action, ""]);   // nothing to grab
        host.GetType().GetMethod("Start")!.Invoke(host, null);
        Pump();
        var rows = TrayIcon.GetIcons(Application.Current!)![0].Menu!.Items.OfType<NativeMenuItem>().Select(r => r.Header).ToList();
        Say("the tray menu", offered, rows.Contains("Window"));
        Say("the tray menu has the other captures", new[] { "Capture", "Monitor", "All monitors", "Read QR code" }.All(rows.Contains));
        foreach (var action in Enum.GetValues(T("Capture.ShortcutAction")))
            T("Services.CaptureSettings").GetMethod("SetShortcutText", All)!.Invoke(null, [action,
                ((System.Collections.IDictionary)T("Services.CaptureSettings").GetField("Defaults", All)!.GetValue(null)!)[action]]);
    }

    private static void MainWindow(bool offered)
    {
        var window = (Window)T("Shell.MainWindow").GetConstructors(All).Single(c => c.GetParameters().Length == 1).Invoke([null]);
        window.Width = 1200;
        window.Height = 800;
        window.Show();
        Pump();
        void Call(string name) { window.GetType().GetMethod(name, All, [])!.Invoke(window, null); Pump(); }
        object Field(string name) => window.GetType().GetField(name, All)!.GetValue(window)!;

        window.GetType().GetMethod("CaptureBtn_Click", All)!.Invoke(window, [Field("CaptureBtn"), null]);
        var menu = (ContextMenu)Field("CaptureMenu");
        for (int i = 0; i < 20; i++) { Thread.Sleep(20); Pump(); }
        if (TopLevel.GetTopLevel(menu) is { } card)
        {
            Say("the editor's Capture menu", offered, Texts(card).Contains("Window"));
            Say("it has the other captures", Texts(card).Contains("Monitor") && Texts(card).Contains("Region"));
            Picture(card, "menu");
        }
        else Say("the editor's Capture menu opens", false);
        menu.Close();

        Call("ShowCaptureSettings");
        var rows = (Grid)Field("ShortcutRows");
        Say("the shortcut in Settings", offered, rows.Children.OfType<TextBlock>().Any(t => t.Text == "Window"));
        Say("Settings has the other shortcuts", rows.Children.OfType<TextBlock>().Any(t => t.Text == "Monitor"));
        foreach (string name in new[] { "PickWindowToggle", "WindowDialogsToggle" })
            Say(name + " in Settings", offered, ((Control)Field(name)).IsVisible);
        if (TopLevel.GetTopLevel(rows) is { } settings)
            foreach (string page in new[] { "CsPageShortcuts", "CsPageCapture" })
            {
                window.GetType().GetField("_settingsPage", All)!.SetValue(window, page);
                Call("ShowSettingsPage");
                for (int i = 0; i < 20; i++) { Thread.Sleep(20); Pump(); }
                Picture(settings, page == "CsPageCapture" ? "settings-capture" : "settings-shortcuts");
            }

        Call("ToggleShortcutsOverlay");
        for (int i = 0; i < 20; i++) { Thread.Sleep(20); Pump(); }
        Say("the F1 shortcut list", offered, Texts(window).Contains("Capture the active window"));
        Say("the F1 list has the other captures", Texts(window).Any(t => t.StartsWith("Capture the monitor", StringComparison.Ordinal)));
        Picture(window, "shortcuts");
    }

    // A stand-in for gsettings that keeps each key in a file. "busy" beside them makes it refuse a new value.
    private static string GSettings()
    {
        string folder = Directory.CreateTempSubdirectory("kst-gsettings").FullName, tool = Path.Combine(folder, "gsettings");
        File.WriteAllText(tool, $"#!/bin/sh\ncase $1 in\nget) cat \"{folder}/$3\";;\nset) [ ! -e \"{folder}/busy\" ] && printf %s \"$4\" > \"{folder}/$3\";;\nreset) printf %s default > \"{folder}/$3\";;\nesac\n");
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(tool, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Environment.SetEnvironmentVariable("PATH", folder + ":" + Environment.GetEnvironmentVariable("PATH"));
        return folder;
    }

    // What the shortcuts portal says a key is, in the words of each desktop and language, and what KillerShot shows.
    private static void Words()
    {
        foreach (var (said, shown) in new[]
        {
            ("Press <Control><Alt>Print", "Ctrl+Alt+PrtScn"), ("Press Print", "PrtScn"), ("Press <Super><Shift>s", "Shift+Super+S"),
            ("Appuyer sur <Control>Print", "Ctrl+PrtScn"), ("<Shift>Print drücken", "Shift+PrtScn"), ("Appuyer sur Print", "PrtScn"),
            ("Ctrl+Alt+Print", "Ctrl+Alt+PrtScn"), ("Meta+Print", "Meta+PrtScn"), ("Ctrl+F9", "Ctrl+F9"),
            ("Strg+Druck", "Strg+Druck"), ("Maj+Impr. écran", "Maj+Impr. écran"), ("Ctrl+Page Up", "Ctrl+Page Up"), ("", ""),
        })
        {
            string read = Parts.RunStatic(T("Capture.GlobalShortcutsPortal"), "Readable", said) + "";
            Say($"the desktop's \"{said}\" is shown as \"{shown}\"" + (read == shown ? "" : $", not \"{read}\""), read == shown);
        }
    }

    // "Use KillerShot for Print Screen" in Settings, then the key itself, in a KillerShot that started while GNOME had it.
    private static void PrintScreen(string script)
    {
        Environment.SetEnvironmentVariable("XDG_CURRENT_DESKTOP", "GNOME");
        string folder = GSettings();
        File.WriteAllText(Path.Combine(folder, "show-screenshot-ui"), "['Print']");
        File.WriteAllText(Path.Combine(folder, "screenshot"), "['<Shift>Print']");
        File.WriteAllText(Path.Combine(folder, "screenshot-window"), "['<Alt>Print']");
        File.WriteAllText(Path.Combine(folder, "held"), "SHIFT+Print");   // as Spectacle has it on Plasma
        int Count(string name) => File.Exists(Path.Combine(folder, name)) && int.TryParse(File.ReadAllText(Path.Combine(folder, name)), out int n) ? n : 0;
        using var portal = Process.Start(new ProcessStartInfo("python3") { ArgumentList = { script, folder }, RedirectStandardOutput = true })!;
        portal.StandardOutput.ReadLine();

        int captures = 0;
        var host = Activator.CreateInstance(T("Shell.TrayHost"), true)!;
        var requested = host.GetType().GetEvent("CaptureRequested", All)!;
        var values = requested.EventHandlerType!.GetMethod("Invoke")!.GetParameters().Select(p => Expression.Parameter(p.ParameterType)).ToArray();
        requested.AddEventHandler(host, Expression.Lambda(requested.EventHandlerType, Expression.Invoke(Expression.Constant((Action)(() => captures++))), values).Compile());
        host.GetType().GetMethod("RegisterShortcuts", All)!.Invoke(host, null);
        Until(() => ((System.Collections.ICollection)host.GetType().GetProperty("PortalBound", All)!.GetValue(host)!).Count > 0);
        host.GetType().GetMethod("Start")!.Invoke(host, null);
        Pump();

        var window = (Window)T("Shell.MainWindow").GetConstructors(All).Single(c => c.GetParameters().Length == 1).Invoke([host]);
        window.Show();
        window.GetType().GetMethod("ShowCaptureSettings", All, [])!.Invoke(window, null);
        Pump();
        Say("a key the desktop gave KillerShot shows in Settings", Row("Monitor") is TextBlock { Text: "CTRL+PrtScn" });
        Say("a key another program has shows the command to set up instead", Row("All monitors") is TextBox box && box.Text!.EndsWith("--capture all", StringComparison.Ordinal));
        // Avalonia sends the desktop the key's name, and Print is the one Plasma and GTK know.
        Say("the tray menu shows the key KillerShot has", Gesture("Monitor") is { KeyModifiers: KeyModifiers.Control } shown && shown.Key.ToString() == "Print");
        Say("the tray menu doesn't show the one it doesn't have", Gesture("All monitors") == null);
        Say("the editor's Capture menu shows the key KillerShot has", CaptureMenu().Contains("CTRL+PrtScn"));
        Say("and not the one it doesn't have", !CaptureMenu().Contains("Shift+PrtScn"));
        Say("the F1 list shows the key KillerShot has", ShortcutList().Contains("CTRL+PrtScn"));
        Say("and not the one it doesn't have", !ShortcutList().Contains("Shift+PrtScn"));
        Parts.Run(Parts.Get(window, "Library"), "ShowEmpty", false, null);
        Say("the empty library names no key while GNOME has Print", Hint() == "Capture a region now. Captures go straight to the clipboard.");
        // GNOME's portal lists Print as KillerShot's although GNOME kept it.
        bool Command() => Row("Region") is TextBox own && own.Text!.EndsWith("--capture", StringComparison.Ordinal);
        Say("Settings doesn't show Print as KillerShot's while GNOME has it", Command());
        File.WriteAllText(Path.Combine(folder, "held"), "SHIFT+Print=Ctrl+F9");   // the person gives it another one in the desktop's settings
        Settle();
        Say("a key given to KillerShot later shows in the open Settings", Row("All monitors") is TextBlock { Text: "Ctrl+F9" });
        Say("and in the tray menu", Gesture("All monitors") is { Key: Key.F9, KeyModifiers: KeyModifiers.Control });
        Say("and in the editor's Capture menu", CaptureMenu().Contains("Ctrl+F9"));
        Say("and in the F1 list", ShortcutList().Contains("Ctrl+F9"));
        File.WriteAllText(Path.Combine(folder, "held"), "SHIFT+Print=Meta+Print");
        Settle();
        Say("a key with Meta shows in the tray menu", Gesture("All monitors") is { Key: Key.Print, KeyModifiers: KeyModifiers.Meta });
        foreach (string words in new[] { "Maj+Impr. écran", "Ctrl+1" })
        {
            File.WriteAllText(Path.Combine(folder, "held"), "SHIFT+Print=" + words);
            Settle();
            Say($"\"{words}\", which the desktop's menu can't draw as a key, is behind the row's name", Rows().Contains($"All monitors  ({words})"));
            Say("and it's in the F1 list", ShortcutList().Contains(words));
        }
        File.WriteAllText(Path.Combine(folder, "held"), "SHIFT+Print=Press <Shift>Print");   // GNOME's words, for a key GNOME still has
        Settle();
        Say("the tray menu doesn't show a key GNOME has", Gesture("All monitors") == null);
        Say("Print is GNOME's at first", Shells(() => Press() == 0) == 1);
        Click();
        Settle();
        Say("Print is KillerShot's once GNOME gave it up", Shells(() => Press() == 1) == 0);
        Say("Settings shows it then", Row("Region") is TextBlock { Text: "PrtScn" });
        Say("and the tray menu shows the other one", Gesture("All monitors") is { Key: Key.Print, KeyModifiers: KeyModifiers.Shift });
        Say("and the empty library names it", Hint() == "Press PrtScn anywhere on your desktop, or capture a region now. Captures go straight to the clipboard.");
        Click();
        Settle();
        Say("Print is GNOME's again after giving it back", Shells(() => Press() == 0) == 1);
        Say("and Settings stops showing it", Command());
        Say("and so does the empty library", !Hint().Contains("PrtScn"));
        Say("and so does the tray menu", Gesture("All monitors") == null);
        for (int i = 0; i < 3; i++) Click();   // each asks while the last answer is still on its way
        Settle();
        Say("Print takes one capture after a few quick clicks", Shells(() => Press() == 1) == 0);
        for (int i = 0; i < 3; i++) Click();
        Settle();
        Say("Print is GNOME's after a few more that end with giving it back", Shells(() => Press() == 0) == 1);
        window.Close();
        ((IDisposable)host).Dispose();
        Settle();
        Say("Print is GNOME's with KillerShot closed", Shells(() => Press() == 0) == 1);
        portal.Kill();
        Directory.Delete(folder, true);

        IEnumerable<NativeMenuItem> Tray() => TrayIcon.GetIcons(Parts.Need(Application.Current)) is [{ Menu: { } menu }, ..]
            ? menu.Items.OfType<NativeMenuItem>() : throw new InvalidOperationException("The tray icon has no menu.");
        IEnumerable<string?> Rows() => Tray().Select(r => r.Header);
        KeyGesture? Gesture(string name) => Tray().SingleOrDefault(r => r.Header == name)?.Gesture;
        string Hint() => ((TextBlock)Parts.Get(Parts.Get(window, "Library"), "EmptyHint")).Text + "";
        List<string> CaptureMenu()
        {
            Parts.Run(window, "CaptureBtn_Click", Parts.Get(window, "CaptureBtn"), null);
            var menu = (ContextMenu)Parts.Get(window, "CaptureMenu");
            for (int i = 0; i < 20; i++) { Thread.Sleep(20); Pump(); }
            var texts = TopLevel.GetTopLevel(menu) is { } card ? Texts(card).Select(t => t.Trim('(', ')')).ToList() : [];   // a tile's key is in brackets
            menu.Close();
            Pump();
            return texts;
        }
        List<string> ShortcutList()
        {
            Parts.Run(window, "BuildShortcutsList");
            return ((Control)Parts.Get(window, "KsListHost")).GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? t.Inlines?.Text ?? "").ToList();
        }
        Control Row(string name)
        {
            var rows = (Grid)window.GetType().GetField("ShortcutRows", All)!.GetValue(window)!;
            int row = Grid.GetRow(rows.Children.OfType<TextBlock>().First(t => t.Text == name));
            return rows.Children.Single(c => Grid.GetRow(c) == row && Grid.GetColumn(c) == 1);
        }
        void Click() => window.GetType().GetMethod("PrintScreenOwner_Click", All)!.Invoke(window, [null, null]);
        void Settle() { for (int i = 0; i < 75; i++) { Thread.Sleep(20); Pump(); } }
        int Press()
        {
            int before = captures, pressed = Count("pressed");
            File.WriteAllText(Path.Combine(folder, "press"), "");
            Until(() => Count("pressed") > pressed);
            for (int i = 0; i < 15; i++) { Thread.Sleep(20); Pump(); }
            return captures - before;
        }
        // How many presses opened GNOME's own tool, or -1 when KillerShot didn't do what it should.
        int Shells(Func<bool> press)
        {
            int before = Count("shell");
            return press() ? Count("shell") - before : -1;
        }
    }

    // "Use KillerShot for Print Screen" on GNOME, with a stand-in for gsettings. GNOME keeps its own window screenshot
    // where KillerShot has none to put in its place.
    private static void GnomeKeys(bool offered)
    {
        string folder = GSettings();
        string[] keys = ["show-screenshot-ui", "screenshot", "screenshot-window"];
        string[] own = ["['Print']", "['<Shift>Print']", "['<Super>w']"];
        void Put(params string[] values) { foreach (var (i, key) in keys.Index()) File.WriteAllText(Path.Combine(folder, key), values[i]); }
        bool Are(params string[] values) => keys.Index().All(k => File.ReadAllText(Path.Combine(folder, k.Item)) == values[k.Index]);
        void Call(string name) => T("Services.GnomeScreenshotKeys").GetMethod(name, All)!.Invoke(null, null);
        void Kept(int i, string? value) => Settings.GetMethod("SetRequired", All)!.Invoke(null, ["GnomeScreenshotKeys." + keys[i], value]);
        string taken = offered ? "[]" : own[2];

        Put(own);
        Call("HandOver");
        Say(offered ? "GNOME gives up all three keys" : "GNOME keeps its window screenshot key", Are("[]", "[]", taken));
        Call("GiveBack");
        Say("and gets back what it had", Are(own));

        // 2.0.0 took all three on Wayland too, and an X11 session may follow a Wayland one.
        var host = Activator.CreateInstance(T("Shell.TrayHost"), true)!;
        foreach (var action in Enum.GetValues(T("Capture.ShortcutAction")))
            T("Services.CaptureSettings").GetMethod("SetShortcutText", All)!.Invoke(null, [action, ""]);   // nothing to grab
        foreach (bool all in new[] { true, false })
        {
            Put("[]", "[]", all ? "[]" : own[2]);
            for (int i = 0; i < 3; i++) Kept(i, i < 2 || all ? own[i] : null);
            host.GetType().GetMethod("RegisterShortcuts", All)!.Invoke(host, null);
            Say($"a start after {(all ? "all three were" : "two were")} taken leaves the window key {(offered ? "taken" : "with GNOME")}", Are("[]", "[]", taken));
            Call("GiveBack");
            Say("and giving back still works", Are(own));
        }

        Put("[]", "[]", "[]");
        for (int i = 0; i < 3; i++) Kept(i, own[i]);
        File.WriteAllText(Path.Combine(folder, "busy"), "");
        host.GetType().GetMethod("RegisterShortcuts", All)!.Invoke(host, null);
        File.Delete(Path.Combine(folder, "busy"));
        host.GetType().GetMethod("RegisterShortcuts", All)!.Invoke(host, null);
        Say("a key GNOME didn't take back at one start is still known at the next", Are("[]", "[]", taken));

        // The other way round: an X11 session after a Wayland one asks for the window key, and GNOME refuses it once.
        Call("GiveBack");
        WindowKeyLeft();
        File.WriteAllText(Path.Combine(folder, "busy"), "");
        host.GetType().GetMethod("RegisterShortcuts", All)!.Invoke(host, null);
        File.Delete(Path.Combine(folder, "busy"));
        Say("a window key GNOME didn't give up is still its own", Are("[]", "[]", own[2]));
        host.GetType().GetMethod("RegisterShortcuts", All)!.Invoke(host, null);
        Say($"at the next start it {(offered ? "goes with the rest" : "stays there")}", Are("[]", "[]", taken));
        Call("GiveBack");
        Say("and giving back works after that", Are(own));
        if (offered && Environment.GetEnvironmentVariable("KEYS_DISPLAY") is { Length: > 0 } display && display == Environment.GetEnvironmentVariable("DISPLAY"))
        {
            SlowRelease();
            Button();
        }
        Directory.Delete(folder, true);

        void WindowKeyLeft()
        {
            Put("[]", "[]", own[2]);
            for (int i = 0; i < 3; i++) Kept(i, i < 2 ? own[i] : null);
        }

        // GNOME lets go of the key a moment after the setting changes. KillerShot's own class stands in for GNOME's hold on
        // it, on an X server of the test's own: DISPLAY=:7 KEYS_DISPLAY=:7 with "Xvfb :7" or "Xwayland :7" running.
        void SlowRelease()
        {
            WindowKeyLeft();
            T("Services.CaptureSettings").GetMethod("SetShortcutText", All)!.Invoke(null, [Action("Window"), "Alt+Print Screen"]);
            var gnome = Hold("Alt+Print Screen", out bool has);
            Say("the stand-in for GNOME holds the window key", has);
            var release = Task.Run(() =>
            {
                while (File.ReadAllText(Path.Combine(folder, "screenshot-window")) != "[]") Thread.Sleep(5);
                Thread.Sleep(100);
                gnome.Dispose();
            });
            host.GetType().GetMethod("RegisterShortcuts", All)!.Invoke(host, null);
            release.Wait();
            Say("a window key GNOME is still letting go of isn't reported as another program's",
                Refused(host) == 0);
            ((IDisposable)host).Dispose();
        }

        // The button in Settings, where KillerShot grabs Print itself. GNOME follows its setting a moment later, and tries
        // only once to take a key back.
        void Button()
        {
            Put("['Print']", "['<Shift>Print']", "['<Alt>Print']");
            for (int i = 0; i < 3; i++) Kept(i, null);
            T("Services.CaptureSettings").GetMethod("SetShortcutText", All)!.Invoke(null, [Action("Window"), ""]);
            T("Services.CaptureSettings").GetMethod("SetShortcutText", All)!.Invoke(null, [Action("LastMode"), "Print Screen"]);
            string setting = Path.Combine(folder, "show-screenshot-ui");
            IDisposable? held = Hold("Print Screen", out bool has);
            bool done = false;
            var gnome = Task.Run(() =>
            {
                while (!Volatile.Read(ref done))
                {
                    Thread.Sleep(5);
                    bool wants = File.ReadAllText(setting) is { Length: > 2 };
                    if (wants == (held != null)) continue;
                    Thread.Sleep(100);
                    if (wants) held = Hold("Print Screen", out has);
                    else { held!.Dispose(); held = null; has = false; }
                }
                held?.Dispose();
            });
            var tray = Activator.CreateInstance(T("Shell.TrayHost"), true)!;
            tray.GetType().GetMethod("RegisterShortcuts", All)!.Invoke(tray, null);
            var window = (Window)T("Shell.MainWindow").GetConstructors(All).Single(c => c.GetParameters().Length == 1).Invoke([tray]);
            window.Show();
            window.GetType().GetMethod("ShowCaptureSettings", All, [])!.Invoke(window, null);
            Pump();
            bool InUse() => ((Control)window.GetType().GetField("ShortcutConflictText", All)!.GetValue(window)!).IsVisible;
            void Click() { window.GetType().GetMethod("PrintScreenOwner_Click", All)!.Invoke(window, [null, null]); Pump(); Thread.Sleep(300); }
            Say("under X11, Print is GNOME's at first", has && Refused(tray) == 1 && InUse());
            Click();
            Say("under X11, Print is KillerShot's once GNOME gave it up", !has && Refused(tray) == 0 && !InUse());
            Click();
            Say("under X11, GNOME can take Print back", has && Refused(tray) == 1 && InUse());
            Click();
            Say("under X11, Print can change hands again", !has && Refused(tray) == 0 && !InUse());
            window.Close();
            ((IDisposable)tray).Dispose();
            Volatile.Write(ref done, true);
            gnome.Wait();
        }

        int Refused(object tray) => ((IReadOnlyList<string>)tray.GetType().GetProperty("FailedShortcuts", All)!.GetValue(tray)!).Count;

        IDisposable Hold(string text, out bool has)
        {
            object?[] key = [text, null];
            T("Services.Shortcut").GetMethod("TryParse", All)!.Invoke(null, key);
            var keys = (System.Collections.IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(int), key[1]!.GetType()))!;
            keys.Add(0, key[1]);
            object?[] hold = [keys, (Action<int>)(_ => { }), null];
            var grab = (IDisposable)T("Capture.X11Hotkeys").GetConstructors(All)
                .Single(c => c.GetParameters().ElementAtOrDefault(1)?.ParameterType == typeof(Action<int>)).Invoke(hold);
            has = ((IReadOnlyList<int>)hold[2]!).Count == 0;
            return grab;
        }
    }

    private static List<string> Texts(Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? t.Inlines?.Text ?? "").ToList();

    private static Type T(string name) => _app.GetType("KillerShot." + name, true)!;
    private static Type Settings => _app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", All) != null);
    private static object Mode(string name) => Enum.Parse(T("Capture.CaptureMode"), name);
    private static object Action(string name) => Enum.Parse(T("Capture.ShortcutAction"), name);
    private static void Pump() { for (int i = 0; i < 5; i++) Dispatcher.UIThread.RunJobs(); }

    private static void Picture(TopLevel top, string name)
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(40);
        Pump();
        using var frame = top.CaptureRenderedFrame();
        frame?.Save(Path.Combine(_pictures, $"{name}-{_session}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }

    private static void Say(string where, bool wanted, bool seen) => Say(where + (wanted ? " offers Window" : " leaves Window out"), wanted == seen);
    private static void Say(string what, bool ok, string found = "")
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what + (ok || found.Length == 0 ? "" : ": " + found));
        if (!ok) _failed++;
    }
}
