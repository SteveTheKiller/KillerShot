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

#pragma warning disable CS0067   // raised once the tray menu and shortcuts are in
    public event Action<ShortcutAction?, CaptureMode?, IntPtr>? CaptureRequested;
    public event Action? SaveLastRequested;
    public event Action? OpenEditorRequested;
    public event Action? PrintLastRequested;
    public event Action? RecordRequested;
    public event Action? PauseRecordingRequested;
    public event Action? DiscardRecordingRequested;
    public event Action? PrintScreenKeyChanged;
#pragma warning restore CS0067
    public Func<bool>? RecordingPaused { get; set; }
    public event Action? BalloonClicked;
    public Func<bool>? HasLastCapture { get; set; }
    public Func<Func<ShortcutAction, string>, IReadOnlyList<IReadOnlyList<KillerFamily.Controls.CardTile>>>? RegionItems { get; set; }

    private readonly List<string> _failed = [];
    public IReadOnlyList<string> FailedShortcuts => _failed;
    public bool IsFailed(ShortcutAction action) => false;
    public IntPtr Handle => IntPtr.Zero;

    private KeptTrayIcon? _icon;
    private bool _suspended, _recording, _listening, _markup;
    private uint _shown;
    private Action? _balloonAction;

    public void Start()
    {
        _icon ??= new KeptTrayIcon("KillerShot", new Uri("avares://KillerShot/Resources/app-icon-master.png"),
            () => OpenEditorRequested?.Invoke(), () => Avalonia.Application.Current?.TryGetFeature<Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime>()?.Shutdown());
        Relocalize();
    }

    public void Suspend() => _suspended = true;
    internal bool IsSuspended => _suspended;
    public void Resume() => _suspended = false;

    public void Relocalize() => _icon?.Show(Loc("Str_Tray_Open"), Loc("Str_Tray_Exit"));

    public void RegisterShortcuts() { }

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

    public void Dispose() => _icon?.Remove();
}
