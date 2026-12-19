#!/bin/bash
# Click around a built KillerShot and fail when a click leaves its window hanging.
#   Linux/Package/test-clicks.sh <path to the KillerShot program>
# It runs on a screen and a profile of its own, so nothing shows on the desktop and no settings or library are touched.
# Needs Xvfb and xdotool.
set -euo pipefail
program=$(realpath "${1:?Give the path to the KillerShot program.}")
for tool in Xvfb xdotool; do command -v "$tool" > /dev/null || { echo "FAIL: $tool is not installed" >&2; exit 1; }; done
work=$(mktemp -d)
app= screen=
stop() { for p in $app $screen; do kill -9 "$p" 2> /dev/null || true; done; wait 2> /dev/null || true; rm -rf "$work"; }
trap stop EXIT
fail() { echo "FAIL: $1" >&2; exit 1; }

unset WAYLAND_DISPLAY
export XDG_SESSION_TYPE=x11 HOME=$work/home XDG_DATA_HOME=$work/data XDG_CONFIG_HOME=$work/config XDG_CACHE_HOME=$work/cache
mkdir -p "$XDG_DATA_HOME" "$XDG_CONFIG_HOME" "$XDG_CACHE_HOME" "$HOME/Pictures/Screenshots/folder"
# The Files view opens on this folder, and a file that isn't a picture needs an icon for its type.
echo note > "$HOME/Pictures/Screenshots/note.txt"
Xvfb -displayfd 3 -screen 0 1600x900x24 3> "$work/display" 2> /dev/null & screen=$!
for _ in $(seq 40); do [ -s "$work/display" ] && break; sleep 0.25; done
[ -s "$work/display" ] || fail "Xvfb did not start"
export DISPLAY=:$(cat "$work/display")

windows() { xdotool search --onlyvisible --name . 2> /dev/null | sort -u | wc -l; }
# The main thread's processor time, in hundredths of a second.
busy() { awk '{ print $14 + $15 }' "/proc/$app/task/$app/stat"; }

# try <name> <x> <y> [window] [key]: a fresh start, one click, then two seconds that have to be quiet. A negative x or y
# counts from the right or the bottom edge. With a key, that key is pressed after the click. With "window" the click or
# the key also has to open one.
try() {
    "$program" > "$work/app.log" 2>&1 & app=$!
    local main= before from to
    for _ in $(seq 60); do main=$(xdotool search --onlyvisible --name '^KillerShot' 2> /dev/null | head -1 || true); [ -n "$main" ] && break; sleep 0.25; done
    [ -n "$main" ] || fail "KillerShot opened no window: $(tail -3 "$work/app.log")"
    sleep 4
    local X Y WIDTH HEIGHT WINDOW SCREEN
    eval "$(xdotool getwindowgeometry --shell "$main")"
    local x=$(($2 < 0 ? X + WIDTH + $2 : X + $2)) y=$(($3 < 0 ? Y + HEIGHT + $3 : Y + $3))
    before=$(windows)
    xdotool mousemove $((x - 10)) "$y"; sleep 0.2; xdotool mousemove "$x" "$y"; sleep 0.4; xdotool click 1
    # There is no window manager here to hand the window the keyboard.
    [ -z "${5:-}" ] || { sleep 1; xdotool windowfocus "$main"; sleep 0.3; xdotool key "$5"; }
    sleep 4
    kill -0 "$app" 2> /dev/null || fail "a click on $1 closed KillerShot: $(grep -am1 -i exception "$work/app.log")"
    from=$(busy); sleep 2; to=$(busy)
    [ $((to - from)) -lt 120 ] || fail "a click on $1 hangs the window"
    [ "${4:-}" != window ] || [ "$(windows)" -gt "$before" ] || fail "a click on $1 opened no window"
    kill -9 "$app"; wait "$app" 2> /dev/null || true; app=
    echo "ok: $1"
}
try "the empty library" 700 450
try "the title bar" 600 14
try "the search icon" 158 14
try "the album list" 100 152
try "the Files button" -210 -14
try "App Settings" 231 -42 window
try "the empty library, then Ctrl+comma" 700 450 window ctrl+comma
try "the empty library, then F6 for Files" 700 450 "" F6
echo "PASS: no click hung or closed the window, and the keyboard works."
