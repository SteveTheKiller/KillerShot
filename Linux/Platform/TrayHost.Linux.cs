using KillerFamily.Shell;
using KillerShot.Capture;
using KillerShot.Services;
using Tmds.DBus.Protocol;

namespace KillerShot.Shell;

/// <summary>
/// Linux's tray host: the kit's kept tray icon and the desktop's notifications, through the same
/// org.freedesktop.Notifications service Killendar uses. It raises the events the Windows host does,
/// so the capture and video controllers work unchanged. The capture shortcuts come with the capture
/// slice, in three layers: a direct grab on X11, the GlobalShortcuts portal where the desktop has it,
/// and otherwise a command shown in Settings for the person to bind.
/// </summary>
internal sealed class TrayHost : IDisposable
{
    private const string Service = "org.freedesktop.Notifications", Root = "/org/freedesktop/Notifications";

    public event Action<ShortcutAction?, CaptureMode?, IntPtr>? CaptureRequested;
    public event Action? OpenEditorRequested;
    public event Action? RecordRequested;
    public event Action? PauseRecordingRequested;
    public event Action? DiscardRecordingRequested;
    public event Action? SaveLastRequested;
    public event Action? PrintLastRequested;
    public Func<bool>? RecordingPaused { get; set; }
    public event Action? BalloonClicked;
    public Func<bool>? HasLastCapture { get; set; }
    public Func<Func<ShortcutAction, string>, IReadOnlyList<IReadOnlyList<KillerFamily.Controls.CardTile>>>? RegionItems { get; set; }

    private readonly List<string> _failed = [];
    private readonly HashSet<ShortcutAction> _failedActions = [];
    public IReadOnlyList<string> FailedShortcuts => _failed;
    public bool IsFailed(ShortcutAction action) => _failedActions.Contains(action);
    public IntPtr Handle => IntPtr.Zero;

    private KeptTrayIcon? _icon;
    private X11Hotkeys? _hotkeys;
    private GlobalShortcutsPortal? _portal;
    private string? _portalKeys;   // the shortcut set the portal session was bound with
    private CancellationTokenSource? _portalAsk;   // the latest request for one; a newer one calls it off

    /// <summary>The keys the desktop bound through the shortcuts portal on Wayland, by action.</summary>
    internal IReadOnlyDictionary<ShortcutAction, string> PortalBound { get; private set; } = new Dictionary<ShortcutAction, string>();
    /// <summary>The key that runs an action now, or null when it is off or another program has it. Under Wayland that is the
    /// key the desktop gave, which can be another one than KillerShot asked for. Until the keys are claimed, as in the demo,
    /// it is the one set.</summary>
    internal string? KeyOf(ShortcutAction action) => _claimed && DesktopSession.IsWayland ? PortalBound.GetValueOrDefault(action)
        : _failedActions.Contains(action) ? null : CaptureSettings.ShortKey(action);
    /// <summary>Raised when <see cref="KeyOf"/> can answer differently.</summary>
    internal event Action? KeysChanged;
    private bool _claimed;
    private bool _suspended, _recording, _listening, _markup;
    private uint _shown;
    private Action? _balloonAction;

    public void Start()
    {
        // Exit goes through the app's own exit, which asks about unsaved edits first.
        _rows = MenuRows();
        _icon ??= new KeptTrayIcon("KillerShot", new Uri("avares://KillerShot/Resources/app-icon-master.png"),
            () => OpenEditorRequested?.Invoke(), () => App.Instance.RequestExit(),
            [.. _rows.Select(r => (r.Text, r.Run))], row => _rows[row].Enabled?.Invoke() != false, null, [.. _rows.Select(r => r.Keys)],
            "\uE8A7", "\uE7E8", [.. _rows.Select(r => r.Glyph)],
            () => _recording ? "KillerShot: " + Loc("Str_Tray_Recording") : KeyOf(ShortcutAction.LastMode) is { Length: > 0 } key ? $"KillerShot ({key})" : "KillerShot",
            () => (_recording ? RecordRequested : OpenEditorRequested)?.Invoke());   // a click on the icon stops a recording
        Relocalize();
        RegisterShortcuts();
        WarnIfFailed();
    }

    /// <summary>Runs a shortcut's action as if its keys were pressed, for the command line a Wayland
    /// desktop's own keyboard settings run.</summary>
    internal void RequestShortcut(ShortcutAction action) =>
        CaptureRequested?.Invoke(action, null, DesktopSession.IsWayland ? IntPtr.Zero : X11.ActiveWindow());

    /// <summary>Runs a command from the right-click list on the dock or taskbar icon, as the tray menu's row does.
    /// Record stops a recording that is running, because the desktop's list can't change its name.</summary>
    internal void RequestFromMenu(string command)
    {
        if (command == "record") { RecordOrStop(); return; }
        CaptureMode? mode = command switch
        {
            "capture-window" => CaptureMode.Window,
            "capture-monitor" => CaptureMode.Monitor,
            "capture-all" => CaptureMode.AllMonitors,
            _ => null,
        };
        AfterMenu(() => CaptureRequested?.Invoke(null, mode, IntPtr.Zero));
    }

    /// <summary>Releases the shortcuts while a recorder in the settings is listening, so the keys reach it.</summary>
    public void Suspend()
    {
        if (_suspended) return;
        _suspended = true;
        _hotkeys?.Dispose();
        _hotkeys = null;
    }

    private X11Hotkeys? _escape;

    /// <summary>Takes Escape from whatever program is in front until it is let go again with null. Wayland gives no
    /// program that.</summary>
    internal void HoldEscape(Action? pressed)
    {
        _escape?.Dispose();
        _escape = null;
        if (pressed == null || DesktopSession.IsWayland) return;
        _escape = new X11Hotkeys(new Dictionary<int, Shortcut> { [0] = new(0, 0x1B, "Esc") },
            _ => Avalonia.Threading.Dispatcher.UIThread.Post(pressed), out _);
    }

    internal bool IsSuspended => _suspended;

    public void Resume()
    {
        if (!_suspended) return;
        _suspended = false;
        RegisterShortcuts();
    }

    private async void RecordOrStop()
    {
        // The desktop's menu fades first, so it is not frozen into the region picker.
        if (!_recording) await Task.Delay(250);
        RecordRequested?.Invoke();
    }

    /// <summary>One row between Open and Exit. A row whose tile has a flyout on Windows opens a submenu here.</summary>
    private sealed record Row(Func<string?> Glyph, Func<string> Text, Action Run, Func<bool>? Enabled = null, Func<string?>? Keys = null, string? Region = null);
    private IReadOnlyList<Row> _rows = [];
    private Dictionary<string, KillerFamily.Controls.CardTile> _regions = [];
    private readonly Dictionary<string, string> _submenus = [];   // what each submenu shows now

    /// <summary>The Windows tray card's tiles, in its order. The desktop draws this menu, so it has no drawer: the tiles
    /// that start hidden there show here.</summary>
    private List<Row> MenuRows()
    {
        Row Capture(string glyph, string text, CaptureMode? mode, ShortcutAction? keys = null) =>
            new(() => glyph, () => Loc(text) + Behind(keys), () => AfterMenu(() => CaptureRequested?.Invoke(null, mode, IntPtr.Zero)), null, keys is { } k ? () => Keys(k) : null);
        Row Region(string id, string text, ShortcutAction? keys = null) =>
            new(() => _regions.GetValueOrDefault(id)?.Glyph, () => Loc(text) + Behind(keys), () => _regions.GetValueOrDefault(id)?.Run?.Invoke(), () => _regions.GetValueOrDefault(id)?.Enabled == true,
                keys is { } k ? () => Keys(k) : null, id);
        bool recording() => _recording;
        bool paused() => _recording && RecordingPaused?.Invoke() == true;
        bool last() => HasLastCapture?.Invoke() == true;
        List<Row> rows =
        [
            Capture("\uE722", "Str_Btn_Capture", null),
            .. CaptureChoices.Offered(CaptureMode.Window) ? new[] { Capture("\uF7ED", "Str_Mode_Window", CaptureMode.Window, ShortcutAction.Window) } : [],
            Capture("\uE7F4", "Str_Mode_Monitor", CaptureMode.Monitor, ShortcutAction.Monitor),
            Capture("\uEBC6", "Str_Mode_AllMonitors", CaptureMode.AllMonitors, ShortcutAction.AllMonitors),
            Region("repeat", "Str_Region_Repeat", ShortcutAction.RepeatRegion),
            Region("saved", "Str_Region_Saved"),
            Region("scrolling", "Str_Scroll_Title"),
            Region("interval", "Str_Region_Interval", ShortcutAction.Interval),
            Capture("\uED14", "Str_Mode_Qr", CaptureMode.Qr) with { Keys = () => CaptureSettings.IsCaptureKey("Alt+Shift+Q") ? null : "Alt+Shift+Q" },
            new(() => _recording ? "\uE71A" : KeptTrayIcon.RecordDot, () => Loc(_recording ? "Str_Tray_StopRecording" : "Str_Tray_Record") + Behind(ShortcutAction.Video), RecordOrStop, null, () => Keys(ShortcutAction.Video)),
            new(() => paused() ? "\uE768" : "\uE769", () => Loc(paused() ? "Str_Rec_Resume" : "Str_Rec_Pause"), () => PauseRecordingRequested?.Invoke(), recording, () => "Ctrl+Shift+R"),
            new(() => "\uE711", () => Loc("Str_Rec_Cancel"), () => DiscardRecordingRequested?.Invoke(), recording, () => "Ctrl+Shift+D"),
            new(() => "\uE74E", () => Loc("Str_Tray_SaveLast"), () => SaveLastRequested?.Invoke(), last),
            new(() => "\uE749", () => Loc("Str_Tray_PrintLast"), () => PrintLastRequested?.Invoke(), last),
            new(() => "\uE838", () => Loc("Str_Tray_OpenFolder"), OpenFolder),
        ];
        // Under Wayland the desktop holds the shortcuts, so there is nothing to claim again.
        if (!DesktopSession.IsWayland) rows.Add(new(() => "\uE72C", () => Loc("Str_Tray_Retry"), Retry, () => _failed.Count > 0));
        return rows;
    }

    /// <summary>A shortcut that works now, for the desktop to draw beside its row, or null. Avalonia passes a key on only with
    /// Ctrl, Alt, Shift or the Windows key, and under its own name for it. The desktops know those of the letters and the
    /// F keys, and Print, but not PrintScreen or the D1 it calls the 1 key.</summary>
    private string? Keys(ShortcutAction action) =>
        KeyOf(action)?.Replace("Meta+", "Win+").Replace("Super+", "Win+") is { } text && Shortcut.TryParse(text, out var key) && key.Modifiers != 0
            && key.Key is KillerShot.Native.Win32.VK_SNAPSHOT or (>= 'A' and <= 'Z') or (>= 0x70 and <= 0x87)
            ? text.Replace(" ", "").Replace("PrtScn", "Print") : null;

    /// <summary>What follows a row's name: a shortcut the desktop can't draw, such as one in the words of its language.</summary>
    private string Behind(ShortcutAction? action) =>
        action is { } a && Keys(a) == null && KeyOf(a) is { } key ? $"  ({key.Replace("_", "__")})" : "";

    /// <summary>The desktop's menu fades first, so it is not in the picture.</summary>
    private static async void AfterMenu(Action action)
    {
        await Task.Delay(250);
        action();
    }

    private void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(CaptureSettings.OutputFolder);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(CaptureSettings.OutputFolder) { UseShellExecute = true });
        }
        catch (Exception error) { ShowWarning(Loc("Str_Tray_FailedTitle"), error.Message); }
    }

    private void Retry()
    {
        RegisterShortcuts();
        if (_failed.Count == 0) ShowInfo(Loc("Str_Tray_ShortcutsReadyTitle"), Loc("Str_Tray_ShortcutsReady"));
        else WarnIfFailed();
    }

    private void WarnIfFailed()
    {
        if (_failed.Count > 0)
            ShowWarning(Loc("Str_Tray_ShortcutTakenTitle"), string.Format(Loc("Str_Tray_ShortcutTaken"), string.Join(", ", _failed)));
    }

    /// <summary>Brings the menu up to date with the language, the recording, the last capture, the regions and the shortcuts.
    /// The desktop keeps the menu and closes an open one when it changes, so only what differs is sent.</summary>
    public void Relocalize()
    {
        if (_icon == null || _disposed) return;
        _regions = [];
        foreach (var tile in RegionItems?.Invoke(a => KeyOf(a) ?? "").SelectMany(g => g) ?? [])
            if (tile.Id is { } name) _regions.Add(name, tile);   // the rows find their tile by this name
        if (!_icon.Show(Loc("Str_Tray_Open"), Loc("Str_Tray_Exit"))) return;
        if (Avalonia.Controls.TrayIcon.GetIcons(Avalonia.Application.Current!) is not [{ Menu: { } menu }, ..]) return;
        foreach (var (i, row) in _rows.Index())
        {
            if (row.Region is not { } id || _regions.GetValueOrDefault(id) is not { } tile || Rows(tile) is not { Count: > 0 } flyout
                || menu.Items[i + 1] is not NativeMenuItem item) continue;
            string shows = string.Join("\n", flyout.Select(Describe));
            if (item.Menu != null && _submenus.GetValueOrDefault(id) == shows) continue;
            _submenus[id] = shows;
            item.Menu ??= new NativeMenu();
            item.Menu.Items.Clear();
            foreach (var entry in flyout) item.Menu.Items.Add(Native(entry));
        }
    }

    public void MenuChanged() => Relocalize();

    /// <summary>What a tile opens, as rows: the desktop draws this menu and has no tiles, so those follow the list.</summary>
    private static List<object> Rows(KillerFamily.Controls.CardTile tile)
    {
        var rows = tile.Flyout?.ToList() ?? [];
        foreach (var command in tile.FlyoutTiles?.SelectMany(group => group) ?? [])
        {
            if (rows.Count > 0 && rows.Count == tile.Flyout?.Count) rows.Add(new Separator());
            var row = new MenuItem { Header = command.Caption, IsEnabled = command.Enabled };
            row.Click += (_, _) => command.Run?.Invoke();
            rows.Add(row);
        }
        return rows;
    }

    private static string Describe(object entry) => entry is not MenuItem item ? "-"
        : $"{item.Header}|{item.InputGestureText}|{item.IsEnabled}|{item.IsChecked}({string.Join(",", item.Items.OfType<object>().Select(Describe))})";

    /// <summary>A flyout's row for the desktop to draw. Its click is the flyout row's own.</summary>
    private static NativeMenuItem Native(object entry)
    {
        if (entry is not MenuItem item) return new NativeMenuItemSeparator();
        // The desktop reads one underscore as an access key. It has no place for the gray detail, so that follows the name.
        string text = $"{item.Header}".Replace("_", "__");
        if (item.InputGestureText is { Length: > 0 } detail && detail != text) text += $"  ({detail})";
        var native = new NativeMenuItem(text) { IsEnabled = item.IsEnabled };
        if (item.IsCheckable) { native.ToggleType = MenuItemToggleType.CheckBox; native.IsChecked = item.IsChecked; }
        if (item.HasItems)
        {
            native.Menu = new NativeMenu();
            foreach (var child in item.Items.OfType<object>()) native.Menu.Items.Add(Native(child));
        }
        else native.Click += (_, _) => item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.MenuItem.ClickEvent));
        return native;
    }

    /// <summary>
    /// Claims the capture shortcuts. On X11 KillerShot grabs the keys itself. Wayland lets no program
    /// read keys outside its own windows, so there the desktop's shortcuts portal binds them after
    /// asking the person, and the command Settings shows (killershot --capture) covers a desktop
    /// without that portal.
    /// </summary>
    public void RegisterShortcuts()
    {
        ClaimShortcuts(false);
        ShowKeys();
    }

    /// <summary>The menu and the open window show the keys that work.</summary>
    private void ShowKeys()
    {
        Relocalize();
        KeysChanged?.Invoke();
    }

    /// <summary>Asks for the same keys again after GNOME let go of some. Its portal refuses a key GNOME still holds without
    /// saying so, and never tries that key again by itself.</summary>
    internal void ClaimFreedKeys()
    {
        _portalKeys = null;
        ClaimShortcuts(true);
        ShowKeys();
    }

    /// <summary>Lets go of every key until <see cref="Resume"/>, so GNOME can take its own back. Suspend alone keeps the
    /// portal session.</summary>
    internal void ReleaseKeys()
    {
        Suspend();
        _portalKeys = null;
        EndPortal();
    }

    private void EndPortal()
    {
        _portalAsk?.Cancel();
        _portal?.Dispose();
        _portal = null;
        PortalBound = new Dictionary<ShortcutAction, string>();
    }

    /// <summary>Reads which keys the desktop gave KillerShot. GNOME's portal also lists a key GNOME's own screenshot tool
    /// kept, so those are left out. Not for the UI thread, because it asks gsettings.</summary>
    private void ReadPortalKeys()
    {
        var gnomes = GnomeScreenshotKeys.Held().Select(GlobalShortcutsPortal.Readable).ToHashSet();
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (_portal != null) PortalBound = _portal.Bound.Where(b => !gnomes.Contains(b.Value)).ToDictionary();
            ShowKeys();
        });
    }

    private void ClaimShortcuts(bool freed)
    {
        _claimed = true;
        _hotkeys?.Dispose();
        _hotkeys = null;
        _failed.Clear();
        _failedActions.Clear();
        freed |= GnomeScreenshotKeys.MatchSession();
        if (DesktopSession.IsWayland) { RegisterPortalShortcuts(); return; }
        if (_suspended) return;
        var wanted = new Dictionary<ShortcutAction, Shortcut>();
        foreach (ShortcutAction action in Enum.GetValues<ShortcutAction>())
        {
            var text = CaptureSettings.ShortcutText(action);
            if (string.IsNullOrWhiteSpace(text)) continue;   // turned off
            if (Shortcut.TryParse(text, out var sc)) wanted[action] = sc;
            else { _failed.Add(text); _failedActions.Add(action); }
        }
        if (wanted.Count == 0) return;
        X11Hotkeys Grab(out IReadOnlyList<ShortcutAction> refused) => new(wanted, action =>
        {
            // On the shortcut thread: read the window in front now, then capture on the UI thread.
            var front = X11.ActiveWindow();
            Avalonia.Threading.Dispatcher.UIThread.Post(() => CaptureRequested?.Invoke(action, null, front));
        }, out refused);
        _hotkeys = Grab(out var taken);
        // GNOME lets go of a key a moment after its setting changes.
        for (int tries = 0; freed && tries < 5 && taken.Count > 0; tries++)
        {
            _hotkeys.Dispose();
            Thread.Sleep(50);
            _hotkeys = Grab(out taken);
        }
        foreach (var action in taken)
        {
            _failed.Add(wanted[action].Short);
            _failedActions.Add(action);
        }
    }

    /// <summary>
    /// Binds the shortcuts through the portal once per set of keys. Binding again would ask the person
    /// again, so a recorder pausing the keys or a settings change that leaves them alone keeps the session.
    /// </summary>
    private void RegisterPortalShortcuts()
    {
        var wanted = new Dictionary<ShortcutAction, Shortcut>();
        foreach (ShortcutAction action in Enum.GetValues<ShortcutAction>().Where(CaptureChoices.Offered))
            if (Shortcut.TryParse(CaptureSettings.ShortcutText(action), out var sc)) wanted[action] = sc;
        string keys = string.Join(";", wanted.Select(p => p.Key + "=" + GlobalShortcutsPortal.Trigger(p.Value)));
        if (keys == _portalKeys) return;
        _portalKeys = keys;
        EndPortal();
        if (wanted.Count == 0) return;
        var ask = _portalAsk = new();
        _ = Task.Run(async () =>
        {
            var portal = await GlobalShortcutsPortal.StartAsync(wanted, action =>
                Avalonia.Threading.Dispatcher.UIThread.Post(() => CaptureRequested?.Invoke(action, null, IntPtr.Zero)),
                () => Task.Run(ReadPortalKeys), ask.Token);
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                // A later change or exit may have replaced this request while the desktop was asking.
                if (ask.IsCancellationRequested) portal?.Dispose();
                else _portal = portal;
            });
            ReadPortalKeys();
        });
    }

    /// <summary>On Windows this opens the system's Print Screen setting. The Linux Settings page shows
    /// the command to bind instead, so there is nothing here to open.</summary>
    public static void OpenPrintScreenSetting() { }

    public void SetRecording(bool recording) => _recording = recording;

    public void ShowInfo(string title, string text) => ShowInfo(title, text, null);

    /// <summary>A notification whose click runs <paramref name="onClick"/> instead of opening the editor.</summary>
    public void ShowInfo(string title, string text, Action? onClick)
    {
        _balloonAction = onClick;
        _ = Send(title, text, "dialog-information");
    }

    /// <summary>Test seam: every warning, whether or not the desktop shows it.</summary>
    internal event Action<string, string>? WarningShown;

    public void ShowWarning(string title, string text)
    {
        WarningShown?.Invoke(title, text);
        _balloonAction = null;
        _ = SendWarning();

        // In the background, so an editor that hid for a capture is back before the window looks for it.
        async Task SendWarning()
        {
            if (!await Send(title, text, "dialog-warning"))
                Avalonia.Threading.Dispatcher.UIThread.Post(() => ShowOwn(title, text), Avalonia.Threading.DispatcherPriority.Background);
        }
    }

    private Controls.ConfirmDialog? _own;

    /// <summary>A warning in KillerShot's own window, for a desktop that shows no notifications. Nothing waits for it, because
    /// a warning can come in the middle of a capture, and the next one takes its place as a notification does.</summary>
    private void ShowOwn(string title, string text)
    {
        if (_disposed || App.Instance.IsExiting) return;
        _own?.Close();
        _own = new Controls.ConfirmDialog(title, text, Loc("Str_Btn_OK"), notice: true);
        if (App.Instance.EditorWindow is { IsVisible: true } editor) _own.Show(editor); else _own.Show();
    }

    /// <summary>Whether the desktop took the message.</summary>
    private async Task<bool> Send(string title, string text, string icon)
    {
        try
        {
            var bus = DBusConnection.Session;
            await bus.ConnectAsync();
            if (!_listening)
            {
                _listening = true;
                await bus.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Interface = Service, Path = Root, Member = "ActionInvoked" },
                    static (m, _) => m.GetBodyReader().ReadUInt32(),
                    chosen => { if (chosen.HasValue && chosen.Value == _shown) Avalonia.Threading.Dispatcher.UIThread.Post(Clicked); },
                    emitOnCapturedContext: false);
                _markup = (await bus.CallMethodAsync(Capabilities(bus), static (m, _) => m.GetBodyReader().ReadArrayOfString(), null)).Contains("body-markup");
            }
            // Where the body may hold markup, a file name's own < and & are text.
            string body = _markup ? text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;") : text;
            _shown = await bus.CallMethodAsync(Message(bus, title, body, icon), static (m, _) => m.GetBodyReader().ReadUInt32(), null);
            return true;
        }
        catch { return false; }   // no session bus, or nothing on the desktop shows notifications

        static MessageBuffer Capabilities(DBusConnection bus)
        {
            using var w = bus.GetMessageWriter();
            w.WriteMethodCallHeader(Service, Root, Service, "GetCapabilities", null, MessageFlags.None);
            return w.CreateMessage();
        }
    }

    private void Clicked()
    {
        if (_balloonAction is { } action) action();
        else BalloonClicked?.Invoke();
    }

    private MessageBuffer Message(DBusConnection bus, string title, string body, string icon)
    {
        using var w = bus.GetMessageWriter();
        w.WriteMethodCallHeader(Service, Root, Service, "Notify", "susssasa{sv}i", MessageFlags.None);
        w.WriteString("KillerShot");
        w.WriteUInt32(_shown);
        w.WriteString(icon);
        w.WriteString(title);
        w.WriteString(body);
        w.WriteArray(new[] { "default", Loc("Str_Tray_Open") });
        w.WriteDictionary(new Dictionary<string, VariantValue> { ["desktop-entry"] = "KillerShot" });
        w.WriteInt32(-1);
        return w.CreateMessage();
    }

    private static string Loc(string key) =>
        Avalonia.Application.Current?.TryFindResource(key, out var value) == true && value is string s ? s : key;

    private bool _disposed;

    public void Dispose()
    {
        _disposed = true;
        _hotkeys?.Dispose();
        EndPortal();
        _icon?.Remove();
    }
}
