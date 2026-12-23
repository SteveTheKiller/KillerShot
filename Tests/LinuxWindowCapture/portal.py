# A stand-in for GNOME's shortcuts portal, on a private session bus. As on GNOME, Print goes to a program only when the
# shell had given it up at the moment the program asked, and nobody is told when that didn't work.
# portal.py FOLDER: the folder of the gsettings stand-in. "press" there is a press of Print; "bound" and "pressed" count.
# "held" there names a key another program has. It is answered as Plasma does, with the shortcut listed and no key for it.
# "KEY=OTHER" there gives the program OTHER instead, and the program is told so in Plasma's words.
import os, sys, gi
gi.require_version("Gio", "2.0")
from gi.repository import Gio, GLib

folder, sessions, counts = sys.argv[1], {}, {"bound": 0, "pressed": 0}
PATH, SHORTCUTS = "/org/freedesktop/portal/desktop", "org.freedesktop.portal.GlobalShortcuts"
XML = """<node><interface name="org.freedesktop.host.portal.Registry">
<method name="Register"><arg type="s" direction="in"/><arg type="a{sv}" direction="in"/></method></interface>
<interface name="org.freedesktop.portal.GlobalShortcuts">
<method name="CreateSession"><arg type="a{sv}" direction="in"/><arg type="o" direction="out"/></method>
<method name="BindShortcuts"><arg type="o" direction="in"/><arg type="a(sa{sv})" direction="in"/><arg type="s" direction="in"/>
<arg type="a{sv}" direction="in"/><arg type="o" direction="out"/></method></interface></node>"""

def free():
    with open(os.path.join(folder, "show-screenshot-ui")) as f: return f.read() == "[]"

def held():
    path = os.path.join(folder, "held")
    if not os.path.exists(path): return ""
    with open(path) as f: return f.read()

def listed(wanted):
    key, _, other = held().partition("=")
    return GLib.Variant("a(sa{sv})", [(i, {"trigger_description": GLib.Variant("s", other if p["preferred_trigger"] == key else "Press " + p["preferred_trigger"])}) for i, p in wanted])

asked, was = {}, held()

def count(name):
    counts[name] += 1
    with open(os.path.join(folder, name), "w") as f: f.write(str(counts[name]))

def call(bus, sender, path, interface, method, args, invocation):
    if method == "Register": invocation.return_value(None); return
    options = args.unpack()[0 if method == "CreateSession" else 3]
    who = sender[1:].replace(".", "_")
    request = f"{PATH}/request/{who}/{options['handle_token']}"
    invocation.return_value(GLib.Variant("(o)", (request,)))
    if method == "CreateSession":
        session = f"{PATH}/session/{who}/{options['session_handle_token']}"
        sessions[session] = (sender, None)
        results = {"session_handle": GLib.Variant("s", session)}
    else:
        session, wanted = args.unpack()[:2]
        sessions[session] = (sender, next((i for i, p in wanted if p.get("preferred_trigger") == "Print"), None) if free() else None)
        asked[session] = (sender, wanted)
        results = {"shortcuts": listed(wanted)}
    def answer():
        bus.emit_signal(sender, request, "org.freedesktop.portal.Request", "Response", GLib.Variant("(ua{sv})", (0, results)))
        if method == "BindShortcuts": count("bound")
    GLib.timeout_add(100, answer)

def gone(bus, sender, path, interface, signal, args):
    name, _, owner = args.unpack()
    if not owner:
        for session in [s for s, (who, _) in sessions.items() if who == name]: del sessions[session]

def press():
    global was
    if was != held():
        was = held()
        for session, (sender, wanted) in asked.items():
            if session in sessions: bus.emit_signal(sender, PATH, SHORTCUTS, "ShortcutsChanged", GLib.Variant.new_tuple(GLib.Variant("o", session), listed(wanted)))
    key = os.path.join(folder, "press")
    if os.path.exists(key):
        os.remove(key)
        for session, (sender, action) in sessions.items():
            if action and free(): bus.emit_signal(sender, PATH, SHORTCUTS, "Activated", GLib.Variant("(osta{sv})", (session, action, 0, {})))
        count("pressed")
    return True

bus = Gio.bus_get_sync(Gio.BusType.SESSION)
for interface in Gio.DBusNodeInfo.new_for_xml(XML).interfaces: bus.register_object(PATH, interface, call, None, None)
bus.signal_subscribe("org.freedesktop.DBus", "org.freedesktop.DBus", "NameOwnerChanged", None, None, Gio.DBusSignalFlags.NONE, gone)
Gio.bus_own_name_on_connection(bus, "org.freedesktop.portal.Desktop", Gio.BusNameOwnerFlags.NONE, lambda *_: print("ready", flush=True), None)
GLib.timeout_add(20, press)
GLib.MainLoop().run()
