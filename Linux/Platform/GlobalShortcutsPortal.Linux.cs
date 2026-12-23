using KillerShot.Services;
using Tmds.DBus.Protocol;

namespace KillerShot.Capture;

/// <summary>
/// The capture shortcuts on Wayland through the desktop portal (org.freedesktop.portal.GlobalShortcuts).
/// KillerShot proposes its keys; the desktop asks the person once, may assign different keys, and
/// reports each press as an Activated signal. The session lives as long as this object's own bus
/// connection, so it is kept open for the life of the tray and closed on Dispose.
/// </summary>
internal sealed class GlobalShortcutsPortal : IDisposable
{
    private const string Interface = "org.freedesktop.portal.GlobalShortcuts";
    private readonly DBusConnection _bus;
    private readonly string _session;
    private IDisposable? _watch, _changes;

    /// <summary>The keys the desktop shows for each action it gave one, in its own words.</summary>
    public IReadOnlyDictionary<ShortcutAction, string> Bound { get; private set; } = new Dictionary<ShortcutAction, string>();

    private GlobalShortcutsPortal(DBusConnection bus, string session) { _bus = bus; _session = session; }

    /// <summary>Opens a session, binds <paramref name="wanted"/> and calls <paramref name="pressed"/>
    /// on the bus thread for each press, and <paramref name="changed"/> there when <see cref="Bound"/> changes later.
    /// Returns null when the desktop has no GlobalShortcuts portal or the person declines; the Settings commands
    /// still work then. <paramref name="stop"/> ends the session at once, also while the desktop is still answering.</summary>
    public static async Task<GlobalShortcutsPortal?> StartAsync(IReadOnlyDictionary<ShortcutAction, Shortcut> wanted, Action<ShortcutAction> pressed, Action changed, CancellationToken stop)
    {
        DBusConnection? bus = null;
        try
        {
            bus = await Portal.ConnectAsync().ConfigureAwait(false);
            stop.Register(bus.Dispose);
            string token = Portal.Token();
            var created = await Portal.RequestAsync(bus, token, CreateSession(bus, token, Portal.Token()), TimeSpan.FromSeconds(30)).ConfigureAwait(false);
            string session = created.TryGetValue("session_handle", out var handle) ? Portal.Text(handle) ?? "" : "";
            if (session.Length == 0) throw new InvalidOperationException("The desktop opened no shortcut session.");
            var portal = new GlobalShortcutsPortal(bus, session);
            // Watch for presses before binding, so the first one cannot be missed.
            portal._watch = await bus.AddMatchAsync(
                // Only the portal's own presses: without Sender any program on the session bus could fake one.
                new MatchRule { Type = MessageType.Signal, Sender = Portal.Bus, Path = Portal.Path, Interface = Interface, Member = "Activated" },
                static (m, _) => { var r = m.GetBodyReader(); return (r.ReadObjectPathAsString(), r.ReadString()); },
                (Exception? lost, (string Session, string Id) press, object? _, object? _) =>
                {
                    if (lost == null && press.Session == session && Enum.TryParse<ShortcutAction>(press.Id, out var action)) pressed(action);
                }, null, null, false, ObserverFlags.None).ConfigureAwait(false);
            // The person can give KillerShot a key, or take one away, in the desktop's own settings at any time.
            portal._changes = await bus.AddMatchAsync(
                new MatchRule { Type = MessageType.Signal, Sender = Portal.Bus, Path = Portal.Path, Interface = Interface, Member = "ShortcutsChanged" },
                static (m, _) =>
                {
                    var r = m.GetBodyReader();
                    string on = r.ReadObjectPathAsString();
                    var keys = new Dictionary<ShortcutAction, string>();
                    var end = r.ReadArrayStart(DBusType.Struct);
                    while (r.HasNext(end))
                    {
                        r.AlignStruct();
                        string id = r.ReadString();
                        AddBound(keys, id, r.ReadDictionaryOfStringToVariantValue().TryGetValue("trigger_description", out var text) ? Portal.Text(text) : null);
                    }
                    return (on, keys);
                },
                (Exception? lost, (string Session, Dictionary<ShortcutAction, string> Keys) now, object? _, object? _) =>
                {
                    if (lost != null || now.Session != session) return;
                    portal.Bound = now.Keys;
                    changed();
                }, null, null, false, ObserverFlags.None).ConfigureAwait(false);
            token = Portal.Token();
            // The desktop's binding dialog waits on the person, so give it time.
            var bound = await Portal.RequestAsync(bus, token, BindShortcuts(bus, session, token, wanted), TimeSpan.FromMinutes(5)).ConfigureAwait(false);
            portal.Bound = ReadBound(bound);
            bus = null;   // the portal owns it now
            return portal;
        }
        catch (Exception error) when (stop.IsCancellationRequested || error is InvalidOperationException or DBusErrorReplyException or DBusConnectionException or IOException)
        {
            if (!stop.IsCancellationRequested) Console.Error.WriteLine("KillerShot: global shortcuts portal unavailable: " + error.Message);
            return null;
        }
        finally { bus?.Dispose(); }
    }

    private static Dictionary<ShortcutAction, string> ReadBound(Dictionary<string, VariantValue> results)
    {
        var bound = new Dictionary<ShortcutAction, string>();
        if (!results.TryGetValue("shortcuts", out var list) || list.Type != VariantValueType.Array) return bound;
        for (int i = 0; i < list.Count; i++)
        {
            var item = list.GetItem(i);
            if (item.Type != VariantValueType.Struct || item.Count < 2 || item.GetItem(0).Type != VariantValueType.String) continue;
            var props = item.GetItem(1);
            string? shown = null;
            for (int p = 0; p < props.Count; p++)
            {
                var entry = props.GetDictionaryEntry(p);
                if (entry.Key.GetString() == "trigger_description") shown = Portal.Text(entry.Value);
            }
            AddBound(bound, item.GetItem(0).GetString(), shown);
        }
        return bound;
    }

    /// <summary>Plasma also lists a shortcut whose key another program has, with no key for it. That one is left out.</summary>
    private static void AddBound(Dictionary<ShortcutAction, string> bound, string id, string? description)
    {
        if (Enum.TryParse<ShortcutAction>(id, out var action) && Readable(description ?? "") is { Length: > 0 } shown) bound[action] = shown;
    }

    /// <summary>
    /// The desktop's description of a trigger in KillerShot's own words: GNOME says "Press
    /// &lt;Control&gt;&lt;Alt&gt;Print" and Plasma "Ctrl+Alt+Print", Settings shows "Ctrl+Alt+PrtScn".
    /// GNOME's sentence can be in any language, so the key is looked for anywhere in it. Anything it does not
    /// recognize, such as Plasma's own name for a key in another language, is shown as the desktop wrote it.
    /// </summary>
    internal static string Readable(string description)
    {
        string text = description.Trim();
        var match = System.Text.RegularExpressions.Regex.Match(text, @"((?:<\w+>)+)([^<>\s]+)|(?<!\S)()((?:\S+\+)?(?:Print|F\d{1,2}))(?!\S)");
        if (!match.Success) return text;
        string mods = match.Groups[1].Value.ToLowerInvariant();
        var parts = new List<string>();
        if (mods.Contains("<control>") || mods.Contains("<ctrl>") || mods.Contains("<primary>")) parts.Add("Ctrl");
        if (mods.Contains("<alt>")) parts.Add("Alt");
        if (mods.Contains("<shift>")) parts.Add("Shift");
        if (mods.Contains("<super>") || mods.Contains("<meta>")) parts.Add("Super");
        string key = match.Groups[2].Value + match.Groups[4].Value;   // only one of them matched
        parts.Add(key == "Print" || key.EndsWith("+Print", StringComparison.Ordinal) ? key[..^5] + "PrtScn" : key.Length == 1 ? key.ToUpperInvariant() : key);
        return string.Join("+", parts);
    }

    private static MessageBuffer CreateSession(DBusConnection bus, string token, string sessionToken)
    {
        var w = bus.GetMessageWriter();
        try
        {
            w.WriteMethodCallHeader(Portal.Bus, Portal.Path, Interface, "CreateSession", "a{sv}", MessageFlags.None);
            var start = w.WriteDictionaryStart();
            w.WriteDictionaryEntryStart(); w.WriteString("handle_token"); w.WriteVariantString(token);
            w.WriteDictionaryEntryStart(); w.WriteString("session_handle_token"); w.WriteVariantString(sessionToken);
            w.WriteDictionaryEnd(start);
            return w.CreateMessage();
        }
        finally { w.Dispose(); }
    }

    private static MessageBuffer BindShortcuts(DBusConnection bus, string session, string token, IReadOnlyDictionary<ShortcutAction, Shortcut> wanted)
    {
        var w = bus.GetMessageWriter();
        try
        {
            w.WriteMethodCallHeader(Portal.Bus, Portal.Path, Interface, "BindShortcuts", "oa(sa{sv})sa{sv}", MessageFlags.None);
            w.WriteObjectPath(session);
            var list = w.WriteArrayStart(DBusType.Struct);
            foreach (var (action, shortcut) in wanted)
            {
                w.WriteStructureStart();
                w.WriteString(action.ToString());
                var props = w.WriteDictionaryStart();
                w.WriteDictionaryEntryStart(); w.WriteString("description"); w.WriteVariantString(LocaleManager.Loc(LabelKey(action)));
                w.WriteDictionaryEntryStart(); w.WriteString("preferred_trigger"); w.WriteVariantString(Trigger(shortcut));
                w.WriteDictionaryEnd(props);
            }
            w.WriteArrayEnd(list);
            w.WriteString("");   // no parent window to name on Wayland without the foreign toplevel export
            var options = w.WriteDictionaryStart();
            w.WriteDictionaryEntryStart(); w.WriteString("handle_token"); w.WriteVariantString(token);
            w.WriteDictionaryEnd(options);
            return w.CreateMessage();
        }
        finally { w.Dispose(); }
    }

    /// <summary>A shortcut in the freedesktop shortcut syntax, such as CTRL+SHIFT+Print.</summary>
    internal static string Trigger(Shortcut shortcut)
    {
        var parts = new List<string>();
        if ((shortcut.Modifiers & Native.Win32.MOD_CONTROL) != 0) parts.Add("CTRL");
        if ((shortcut.Modifiers & Native.Win32.MOD_ALT) != 0) parts.Add("ALT");
        if ((shortcut.Modifiers & Native.Win32.MOD_SHIFT) != 0) parts.Add("SHIFT");
        if ((shortcut.Modifiers & Native.Win32.MOD_WIN) != 0) parts.Add("LOGO");
        uint key = shortcut.Key;
        parts.Add(key == Native.Win32.VK_SNAPSHOT ? "Print"
            : key is >= 'A' and <= 'Z' ? ((char)(key + 32)).ToString()
            : key is >= '0' and <= '9' ? ((char)key).ToString()
            : key is >= 0x70 and <= 0x87 ? "F" + (key - 0x70 + 1)
            : "Print");
        return string.Join("+", parts);
    }

    private static string LabelKey(ShortcutAction action) => action switch
    {
        ShortcutAction.Window => "Str_Mode_Window",
        ShortcutAction.Monitor => "Str_Mode_Monitor",
        ShortcutAction.AllMonitors => "Str_Mode_AllMonitors",
        ShortcutAction.RepeatRegion => "Str_Region_Repeat",
        ShortcutAction.Interval => "Str_Region_IntervalToggle",
        ShortcutAction.Video => "Str_VS_ShortcutLabel",
        _ => "Str_Mode_Region",
    };

    public void Dispose()
    {
        _watch?.Dispose();
        _changes?.Dispose();
        _watch = _changes = null;
        _bus.Dispose();   // dropping the connection ends the session on the portal's side
    }
}
