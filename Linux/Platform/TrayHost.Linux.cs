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
#pragma warning disable CS0067   // only the Windows menu has these
    public event Action? SaveLastRequested;
    public event Action? PrintLastRequested;
    public event Action? PrintScreenKeyChanged;
#pragma warning restore CS0067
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

    /// <summary>The keys the desktop bound through the shortcuts portal on Wayland, by action.</summary>
    internal IReadOnlyDictionary<ShortcutAction, string> PortalBound => _portal?.Bound ?? new Dictionary<ShortcutAction, string>();
    private bool _suspended, _recording, _listening, _markup;
    private uint _shown;
    private Action? _balloonAction;

    public void Start()
    {
        // Exit goes through the app's own exit, which asks about unsaved edits first.
        _icon ??= new KeptTrayIcon("KillerShot", new Uri("avares://KillerShot/Resources/app-icon-master.png"),
            () => OpenEditorRequested?.Invoke(), () => App.Instance.RequestExit(),
            [
                (() => Loc(_recording ? "Str_Tray_StopRecording" : "Str_Tray_Record"), RecordOrStop),
                (() => Loc(_recording && RecordingPaused?.Invoke() == true ? "Str_Rec_Resume" : "Str_Rec_Pause"), () => PauseRecordingRequested?.Invoke()),
                (() => Loc("Str_Rec_Cancel"), () => DiscardRecordingRequested?.Invoke()),
            ],
            row => row == 0 || _recording);   // Pause and Discard wait for a recording, as in the Windows menu
        Relocalize();
        RegisterShortcuts();
        if (_failed.Count > 0)
            ShowWarning(Loc("Str_Tray_ShortcutTakenTitle"), string.Format(Loc("Str_Tray_ShortcutTaken"), string.Join(", ", _failed)));
    }

    /// <summary>Runs a shortcut's action as if its keys were pressed, for the command line a Wayland
    /// desktop's own keyboard settings run.</summary>
    internal void RequestShortcut(ShortcutAction action) =>
        CaptureRequested?.Invoke(action, null, DesktopSession.IsWayland ? IntPtr.Zero : X11.ActiveWindow());

    /// <summary>Releases the shortcuts while a recorder in the settings is listening, so the keys reach it.</summary>
    public void Suspend()
    {
        if (_suspended) return;
        _suspended = true;
        _hotkeys?.Dispose();
        _hotkeys = null;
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

    /// <summary>Brings the menu up to date with the language and the recording.</summary>
    public void Relocalize() => _icon?.Show(Loc("Str_Tray_Open"), Loc("Str_Tray_Exit"));

    /// <summary>
    /// Claims the capture shortcuts. On X11 KillerShot grabs the keys itself. Wayland lets no program
    /// read keys outside its own windows, so there the desktop's shortcuts portal binds them after
    /// asking the person, and the command Settings shows (killershot --capture) covers a desktop
    /// without that portal.
    /// </summary>
    public void RegisterShortcuts()
    {
        _hotkeys?.Dispose();
        _hotkeys = null;
        _failed.Clear();
        _failedActions.Clear();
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
        _hotkeys = new X11Hotkeys(wanted, action =>
        {
            // On the shortcut thread: read the window in front now, then capture on the UI thread.
            var front = X11.ActiveWindow();
            Avalonia.Threading.Dispatcher.UIThread.Post(() => CaptureRequested?.Invoke(action, null, front));
        }, out var taken);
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
        foreach (ShortcutAction action in Enum.GetValues<ShortcutAction>())
            if (Shortcut.TryParse(CaptureSettings.ShortcutText(action), out var sc)) wanted[action] = sc;
        string keys = string.Join(";", wanted.Select(p => p.Key + "=" + GlobalShortcutsPortal.Trigger(p.Value)));
        if (keys == _portalKeys) return;
        _portalKeys = keys;
        _portal?.Dispose();
        _portal = null;
        if (wanted.Count == 0) return;
        _ = Task.Run(async () =>
        {
            var portal = await GlobalShortcutsPortal.StartAsync(wanted, action =>
                Avalonia.Threading.Dispatcher.UIThread.Post(() => CaptureRequested?.Invoke(action, null, IntPtr.Zero)));
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                // A later change or exit may have replaced this request while the desktop was asking.
                if (portal == null) return;
                if (_portalKeys != keys || _disposed) { portal.Dispose(); return; }
                _portal = portal;
            });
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
        _ = Send(title, text, "dialog-warning");
    }

    private async Task Send(string title, string text, string icon)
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
                    (Exception? lost, uint id, object? _, object? _) => { if (lost == null && id == _shown) Avalonia.Threading.Dispatcher.UIThread.Post(Clicked); },
                    null, null, false, ObserverFlags.None);
                _markup = (await bus.CallMethodAsync(Capabilities(bus), static (m, _) => m.GetBodyReader().ReadArrayOfString(), null)).Contains("body-markup");
            }
            // Where the body may hold markup, a file name's own < and & are text.
            string body = _markup ? text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;") : text;
            _shown = await bus.CallMethodAsync(Message(bus, title, body, icon), static (m, _) => m.GetBodyReader().ReadUInt32(), null);
        }
        catch { }   // no session bus, or nothing on the desktop shows notifications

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
        _portal?.Dispose();
        _portal = null;
        _icon?.Remove();
    }
}
