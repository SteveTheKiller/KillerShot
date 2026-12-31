using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

// The shortcuts every Killer app has in common: what each does, that the keys they replaced do nothing, and that a key somebody
// gave to a capture stays theirs, also after an update from 2.0.x. The window is never shown and no web page is opened.
internal static class SharedKeys
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static Assembly _app = null!;
    private static int _failed;

    private static void Say(string what, bool good, string detail = "")
    {
        Console.WriteLine((good ? "PASS: " : "FAIL: ") + what + (detail.Length > 0 ? ": " + detail : ""));
        if (!good) _failed++;
    }

    private static Type T(string name) => _app.GetTypes().Single(t => t.FullName == "KillerShot." + name);
    private static object? Call(Type type, object? on, string name, params object?[] with) =>
        (type.GetMethods(Any).FirstOrDefault(m => m.Name == name && m.GetParameters().Length == with.Length) ?? throw new InvalidOperationException(type.Name + "." + name + " is gone")).Invoke(on, with);
    private static object? Read(object on, string name) => on.GetType().GetProperty(name, Any) is { } property ? property.GetValue(on)
        : (on.GetType().GetField(name, Any) ?? throw new InvalidOperationException(name + " is gone")).GetValue(on);

    /// <summary>A keyboard with these keys held down.</summary>
    private sealed class Held(ModifierKeys modifiers) : KeyboardDevice(InputManager.Current)
    {
        protected override KeyStates GetKeyStatesFromSystem(Key key) => key switch
        {
            Key.LeftCtrl when modifiers.HasFlag(ModifierKeys.Control) => KeyStates.Down,
            Key.LeftShift when modifiers.HasFlag(ModifierKeys.Shift) => KeyStates.Down,
            Key.LeftAlt when modifiers.HasFlag(ModifierKeys.Alt) => KeyStates.Down,
            _ => KeyStates.None,
        };
    }

    [STAThread]
    private static int Main(string[] args)
    {
        string dll = Path.GetFullPath(args[0]), folder = Path.GetDirectoryName(dll)!;
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
            Path.Combine(folder, new AssemblyName(e.Name).Name + ".dll") is var path && File.Exists(path) ? Assembly.LoadFrom(path) : null;
        _app = Assembly.LoadFrom(dll);
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        string own = Directory.CreateDirectory(args[1]).FullName;
        Type settings = _app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", Any) != null);
        Call(settings, null, "UseFolder", own);
        Call(T("Services.CaptureLibrary"), null, "UseFolder", Path.Combine(own, "library"));
        foreach (var owner in new[] { typeof(Application), typeof(System.Windows.Navigation.BaseUriHelper) })
            owner.GetField("_resourceAssembly", Any)?.SetValue(null, _app);
        // Its state only: QuietApp takes the startup away, so there is no tray, no shortcut of Windows and no window.
        var app = QuietApp.Create(T("App"));
        app.GetType().GetMethod("InitializeComponent")!.Invoke(app, null);
        Call(T("Services.AppTheme"), null, "Configure");
        Call(T("App"), null, "InitializeKit");

        // A web page would open on the desktop somebody is looking at, so the test doesn't go on without this.
        var pages = new List<string>();
        var opener = T("Services.WebLink").GetProperty("Opener", Any);
        if (opener == null) { Say("a test can see which page is opened", false); return Done(); }
        opener.SetValue(null, (Action<string>)pages.Add);

        Type main = T("Shell.MainWindow"), capture = T("Services.CaptureSettings"), actions = T("Capture.ShortcutAction");
        var window = (Window)Activator.CreateInstance(main, Any, null, [null], null)!;
        // Where the keys come from. The window has no handle of its own, so nothing can show it.
        using var source = new HwndSource(new HwndSourceParameters("keys", 0, 0) { WindowStyle = unchecked((int)0x80000000) });
        var theme = (ContextMenu)window.FindName("ThemeMenu");
        var language = (ContextMenu)window.FindName("LangMenu");
        var system = typeof(KeyEventArgs).GetMethod("MarkSystem", Any) ?? throw new InvalidOperationException("WPF's MarkSystem is gone");
        bool Press(Key key, ModifierKeys modifiers)
        {
            var pressed = new KeyEventArgs(new Held(modifiers), source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            // Windows sends a key with Alt as a system key.
            if (modifiers.HasFlag(ModifierKeys.Alt)) system.Invoke(pressed, null);
            window.RaiseEvent(pressed);
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
            return pressed.Handled;
        }
        const ModifierKeys Ctrl = ModifierKeys.Control, CtrlShift = Ctrl | ModifierKeys.Shift, AltShift = ModifierKeys.Alt | ModifierKeys.Shift;
        bool Leaving() => (bool)Read(app, "IsExiting")!;

        // ---- an update from 2.0.x: what it had stays, whether it was stored or not ----
        var before = new Dictionary<string, string>
        {
            ["LastMode"] = "Print Screen", ["Window"] = "Alt+Print Screen", ["Monitor"] = "Ctrl+Print Screen", ["AllMonitors"] = "Shift+Print Screen",
            ["Video"] = "Ctrl+Shift+Print Screen", ["RepeatRegion"] = "Ctrl+Alt+Print Screen", ["Interval"] = "", ["ScenePicture"] = "Pause",
        };
        string Has(string action) => (string)Call(capture, null, "ShortcutText", Enum.Parse(actions, action))!;
        void Give(string action, string keys) => Call(settings, null, "Set", "Shortcut." + action, keys);
        Say("with no capture key stored, the ones of 2.0.2 are there", before.All(b => Has(b.Key) == b.Value), string.Join(", ", before.Keys.Select(Has)));
        foreach (var (action, keys) in before) Give(action, keys);
        Say("the ones of 2.0.2 written in the settings stay", before.All(b => Has(b.Key) == b.Value));

        // ---- what each does ----
        // A menu of a window that isn't there closes at once. Its rows are made as it opens, and they stay.
        bool Opened(ContextMenu menu) { bool made = menu.Items.Count > 0; menu.IsOpen = false; menu.Items.Clear(); return made; }
        Opened(theme); Opened(language);
        Say("Alt+Shift+K opens the theme menu", Press(Key.K, AltShift) && Opened(theme) && !Opened(language));
        Say("Alt+Shift+J opens the language menu", Press(Key.J, AltShift) && Opened(language) && !Opened(theme));
        Say("Shift+F12 opens the release notes", Press(Key.F12, ModifierKeys.Shift) && pages.Count == 1 && pages[0].Contains("releases"), string.Join(", ", pages));
        var about = (UIElement)window.FindName("AboutOverlay");
        Say("and not the About card", about.Visibility != Visibility.Visible);
        Press(Key.F12, ModifierKeys.None);
        Say("F12 opens the About card", about.Visibility == Visibility.Visible);
        Say("Shift+F12 works over it", Press(Key.F12, ModifierKeys.Shift) && pages.Count == 2);
        about.Visibility = Visibility.Collapsed;
        // A tooltip has a window of its own, above the card.
        foreach (var (key, name) in new[] { (Key.F1, "F1"), (Key.F12, "F12") })
        {
            var tip = new ToolTip { Content = "a thumbnail's name", IsOpen = true };
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
            bool there = tip.IsOpen;
            Press(key, ModifierKeys.None);
            Say($"an open tooltip closes when the card of {name} opens", there && !tip.IsOpen);
            tip.IsOpen = false;
            ((UIElement)window.FindName("ShortcutsOverlay")).Visibility = about.Visibility = Visibility.Collapsed;
        }
        var asked = new List<object?>();
        void Watch() => main.GetProperty("TestCaptureStarts", Any)!.SetValue(window, (Action<object?>)asked.Add);
        if (main.GetProperty("TestCaptureStarts", Any) == null) { Say("a test can see which capture starts", false); return Done(); }
        Watch();
        Say("Alt+Shift+Q reads a QR code", Press(Key.Q, AltShift) && asked is [{ } mode] && mode.ToString() == "Qr", string.Join(", ", asked));

        // ---- the keys they replaced ----
        asked.Clear();
        Press(Key.T, AltShift); Press(Key.L, AltShift);
        Say("Alt+Shift+T and Alt+Shift+L open nothing", !Opened(theme) && !Opened(language));
        Press(Key.X, CtrlShift);
        Say("Ctrl+Shift+X doesn't exit", !Leaving());

        // ---- reading text from an area ----
        var picture = System.Windows.Media.Imaging.BitmapSource.Create(40, 30, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, new byte[40 * 30 * 4], 160);
        picture.Freeze();
        object document = Activator.CreateInstance(T("Editor.EditorDocument"), Any, null, [picture, null, null], null)!;
        var open = main.GetField("_doc", Any) ?? throw new InvalidOperationException("_doc is gone");
        open.SetValue(window, document);
        var editor = (UIElement)window.FindName("Editor");
        var library = (UIElement)window.FindName("Library");
        bool Picking() => Read(editor, "_regionPick") != null;
        void Stop() => Call(editor.GetType(), editor, "CancelGesture");
        library.Visibility = Visibility.Collapsed;
        foreach (var key in new[] { Key.I, Key.T })
        {
            Say($"Ctrl+Shift+{key} reads text from an area", Press(key, CtrlShift) && Picking());
            Stop();
        }

        // ---- somebody's own capture keys, while Windows doesn't have them for KillerShot ----
        var mine = new Dictionary<string, string> { ["Window"] = "Ctrl+Q", ["Monitor"] = "Alt+Shift+Q", ["AllMonitors"] = "Alt+Shift+K", ["Video"] = "Shift+Alt+J",
            ["RepeatRegion"] = "Shift+F12", ["Interval"] = "Ctrl+Shift+I" };
        foreach (var (action, keys) in mine) Give(action, keys);
        Call(main, window, "OnKeysChanged");
        pages.Clear(); asked.Clear();
        Press(Key.Q, Ctrl);
        Say("Ctrl+Q as somebody's capture key doesn't exit", !Leaving());
        Press(Key.Q, AltShift); Press(Key.K, AltShift); Press(Key.J, AltShift); Press(Key.F12, ModifierKeys.Shift); Press(Key.I, CtrlShift);
        Say("and the other new keys do nothing either when they are somebody's", asked.Count == 0 && !Opened(theme) && !Opened(language) && pages.Count == 0 && !Picking()
            && about.Visibility != Visibility.Visible);
        Say("Ctrl+Shift+T still reads text from an area", Press(Key.T, CtrlShift) && Picking());
        Stop();
        Say("their keys are stored as they were", mine.All(m => Has(m.Key) == m.Value));
        List<string> Listed(string keys) => ((System.Collections.IEnumerable)Read(window, "KsAll")!).Cast<object>().Where(b => (string)Read(b, "Keys")! == keys).Select(b => (string)Read(b, "LabelKey")!).ToList();
        Say("F1 says what their key does and not what it would have done", string.Join(",", Listed("Ctrl+Q")) == "Str_KS_CaptureWindow" && string.Join(",", Listed("Alt+Shift+K")) == "Str_KS_CaptureAll",
            string.Join(",", Listed("Ctrl+Q")) + " and " + string.Join(",", Listed("Alt+Shift+K")));
        string Tip(string name) => ((FrameworkElement)window.FindName(name)).ToolTip as string ?? "";
        Say("the theme and language buttons name no key then", !Tip("ThemeButton").Contains("Alt+") && !Tip("LangButton").Contains("Alt+") && Tip("ThemeButton").Length > 0, Tip("ThemeButton") + ", " + Tip("LangButton"));

        // ---- and back ----
        foreach (var (action, keys) in before) Give(action, keys);
        Call(main, window, "OnKeysChanged");
        Say("the buttons name their keys", Tip("ThemeButton").Contains("(Alt+Shift+K)") && Tip("LangButton").Contains("(Alt+Shift+J)"), Tip("ThemeButton") + ", " + Tip("LangButton"));
        foreach (string name in new[] { "ThemeButton", "LangButton" })
            Say($"a screen reader hears {name}'s name without its key", System.Windows.Automation.AutomationProperties.GetName((DependencyObject)window.FindName(name)) is { Length: > 0 } said && !said.Contains("Alt"));
        foreach (var (keys, label) in new[] { ("Alt+Shift+K", "Str_TT_Theme"), ("Alt+Shift+J", "Str_TT_Language"), ("Ctrl+Q", "Str_Tray_Exit"), ("Alt+Shift+Q", "Str_Mode_Qr"),
            ("Shift+F12", "Str_KS_ReleaseNotes"), ("Ctrl+Shift+I", "Str_Ocr_Region"), ("Ctrl+Shift+T", "Str_Ocr_Region"), ("Ctrl+Tab", "Str_Key_NextTab"), ("Ctrl+Shift+Tab", "Str_Key_PrevTab") })
            Say($"F1 lists {keys}", string.Join(",", Listed(keys)) == label, string.Join(",", Listed(keys)));
        Say("F1 lists none of the old ones", new[] { "Alt+Shift+T", "Alt+Shift+L", "Ctrl+Shift+X" }.All(k => Listed(k).Count == 0));
        Call(main, window, "BuildCaptureMenu");
        Say("the capture menu names the key for a QR code", Texts((ContextMenu)window.FindName("CaptureMenu")).Contains("Alt+Shift+Q"));

        // ---- the last one ends it ----
        open.SetValue(window, null);
        bool took = Press(Key.Q, Ctrl);
        // It looks at the album's unsaved marks first, on another thread.
        for (long until = Environment.TickCount64 + 10_000; !Leaving() && Environment.TickCount64 < until; Thread.Sleep(10))
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
        Say("Ctrl+Q exits", took && Leaving());
        return Done();
    }

    private static List<string> Texts(DependencyObject from)
    {
        var found = new List<string>();
        void Look(object? one)
        {
            if (one is Button tile) found.Add(System.Windows.Automation.AutomationProperties.GetAcceleratorKey(tile));
            if (one is MenuItem item) Look(item.Header);
            if (one is ItemsControl list) foreach (var entry in list.Items) Look(entry);
            if (one is DependencyObject part) foreach (var child in LogicalTreeHelper.GetChildren(part)) if (child is DependencyObject && child is not ItemsControl) Look(child);
        }
        Look(from);
        return found;
    }

    private static int Done()
    {
        Console.WriteLine(_failed == 0 ? "PASS" : _failed + " FAILED");
        Environment.Exit(_failed);   // the app's own threads would keep it open
        return _failed;
    }
}
