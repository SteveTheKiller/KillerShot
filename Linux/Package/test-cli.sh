#!/bin/bash
# Check the Linux command line by running the built app, with a settings folder and library of its own.
#   Linux/Package/test-cli.sh <KillerShot program>
# The first part runs with no desktop. The second needs Xvfb and xclip, and openbox for the window checks;
# recording also needs GStreamer, and reading text needs Tesseract. What is missing is named, not skipped quietly.
# Ends with 0 when everything passed, 1 when something failed and 2 when nothing failed but something was not checked.
set -uo pipefail
app=$(realpath "$1")
work=$(mktemp -d)
export HOME=$work/home XDG_RUNTIME_DIR=$work/run XDG_CONFIG_HOME=$work/home/.config XDG_DATA_HOME=$work/home/.local/share XDG_CACHE_HOME=$work/home/.cache
mkdir -p "$HOME" "$XDG_DATA_HOME" "$XDG_CONFIG_HOME"; mkdir -m 700 "$XDG_RUNTIME_DIR"
unset DISPLAY WAYLAND_DISPLAY XDG_SESSION_TYPE DBUS_SESSION_BUS_ADDRESS
started=()
trap 'for p in "${started[@]}"; do kill "$p" 2>/dev/null; done; pkill -f "^$app --hold-clipboard $work/" 2>/dev/null; rm -rf "$work"' EXIT
failed=0
pass() { echo "PASS: $1"; }
fail() { echo "FAIL: $1" >&2; failed=1; }
skipped=0
missing() { echo "NOT CHECKED: $1"; skipped=1; }
finish() {
    [ $failed -eq 0 ] || exit 1
    [ $skipped -eq 0 ] || { echo "The checks that ran passed. Some were not run; see NOT CHECKED above."; exit 2; }
    echo "All command line checks passed."; exit 0
}
# run <exit code> <text the output must hold> <arguments>: standard output and errors together, 60 seconds at most.
run() {
    local want=$1 text=$2; shift 2
    out=$(timeout 60 "$app" "$@" </dev/null 2>&1); local code=$?
    if [ $code -eq "$want" ] && grep -qF -- "$text" <<< "$out"; then pass "killershot $*"
    else fail "killershot $* gave $code, not $want with \"$text\": $(head -c 400 <<< "$out")"; fi
}
json() { python3 -c "import json,sys; d=json.load(sys.stdin); print($1)" <<< "$out" 2>/dev/null; }
is() { [ "$2" = "$3" ] && pass "$1" || fail "$1: \"$2\", not \"$3\""; }
size() { python3 - "$1" <<'E'
import struct, sys
b = open(sys.argv[1], 'rb').read(24)
print('%dx%d' % struct.unpack('>II', b[16:24]) if b[:8] == b'\x89PNG\r\n\x1a\n' else 'not a PNG')
E
}

# A 60 by 40 picture: a red half and a blue half.
python3 - "$work/shot.png" <<'E'
import struct, sys, zlib
row = b'\0' + b'\xff\0\0' * 30 + b'\0\0\xff' * 30
def part(kind, data): return struct.pack('>I', len(data)) + kind + data + struct.pack('>I', zlib.crc32(kind + data))
open(sys.argv[1], 'wb').write(b'\x89PNG\r\n\x1a\n' + part(b'IHDR', struct.pack('>IIBBBBB', 60, 40, 8, 2, 0, 0, 0)) + part(b'IDAT', zlib.compress(row * 40)) + part(b'IEND', b''))
E

echo "== With no desktop"
run 0 "capture [options]" --help
run 0 "text --languages" help
grep -q '\.exe' <<< "$out" && fail "the Linux help names a Windows program" || pass "the help names no Windows program"
run 0 "." version
run 2 "Unknown command" --cli nonsense
run 0 '"capture"' settings --json
run 0 "capture.jpegQuality = 80" settings --set capture.jpegQuality=80
run 0 "capture.jpegQuality = 80" settings
run 0 "No saved regions" regions
run 0 '"languages"' text --languages --json
run 0 '"total":0' recent --json
run 0 "Work" collections create Work
run 0 '"name":"Work"' collections --json
run 1 "already exists" collections create work
run 2 "add --yes" collections delete Work
run 0 "Work" collections delete Work --yes
run 0 '"width":40,"height":60' edit "$work/shot.png" --rotate right --json
is "the turned picture" "$(size "$work/shot edited.png")" 40x60
run 0 "small.jpg" edit "$work/shot.png" --resize 50% --margin 5 --margin-color '#00FF00' --out "$work/small.jpg"
run 2 "add --overwrite" edit "$work/shot.png" --trim --out "$work/shot.png"
run 0 '"codes":[]' qr "$work/shot.png" --json
run 1 "does not exist" open "$work/none.png"
run 1 "needs a desktop session" open "$work/shot.png"
run 1 "needs a desktop session" capture --mode all --no-clipboard
run 1 "needs a desktop session" recent --copy 1
run 1 "KillerShot is not running" recording stop
run 1 "KillerShot is not running" exit

command -v Xvfb > /dev/null && command -v xclip > /dev/null || { missing "everything that needs a screen: Xvfb or xclip is not installed"; finish; }
echo "== On an X11 desktop"
export DISPLAY=:97
Xvfb :97 -screen 0 800x600x24 > /dev/null 2>&1 & started+=($!)
for _ in $(seq 50); do [ -S /tmp/.X11-unix/X97 ] && break; sleep 0.1; done
run 0 '"width":800,"height":600' monitors --json
run 0 '"width":200,"height":100' capture --rect 10,20,200,100 --no-clipboard --no-shutter --out "$work/rect.png" --json
is "the captured rectangle" "$(size "$work/rect.png")" 200x100
is "the capture is in the library" "$(json "d['libraryId'] > 0")" True
run 1 "already exists" capture --rect 10,20,200,100 --no-clipboard --out "$work/rect.png"
run 0 '"mode":"all"' capture --mode all --no-clipboard --no-shutter --save --no-recent --json
run 1 "outside the desktop" capture --rect 5000,0,10,10 --no-clipboard --no-save
run 1 "No capturable window" capture --mode window --no-clipboard --no-save

timeout 60 "$app" capture --rect 0,0,320,240 --clipboard --no-save --no-shutter > /dev/null 2>&1; is "a capture to the clipboard" $? 0
timeout 10 xclip -selection clipboard -t image/png -o > "$work/pasted.png" 2>/dev/null
is "the clipboard after the command ended" "$(size "$work/pasted.png")" 320x240
run 0 "fromclip.png" paste --out "$work/fromclip.png"
is "the pasted file" "$(size "$work/fromclip.png")" 320x240
[ -z "$(ls -d "$XDG_RUNTIME_DIR"/KillerShot/clipboard-* 2>/dev/null)" ] && pass "no copy of the clipboard is left on disk" || fail "a copy of the clipboard is left on disk"
echo other | xclip -selection clipboard; sleep 4
pgrep -f "^$app --hold-clipboard" > /dev/null && fail "the clipboard's copy of KillerShot is still running" || pass "the clipboard's copy of KillerShot ended"

run 0 '"total":2' recent --json
id=$(json "d['items'][0]['id']")
run 0 "library:" recent --note "id:$id" --text "from a script"
run 0 '"note":"from a script"' recent --search script --json
run 0 "out.png" recent --export "id:$id" --out "$work/out.png"
is "the exported capture" "$(size "$work/out.png")" 320x240
run 0 "library:" recent --copy "id:$id"
run 0 "library:" recent --delete "id:$id" --yes
run 0 '"total":1' recent --json

if command -v openbox > /dev/null && command -v xterm > /dev/null; then
    openbox > /dev/null 2>&1 & started+=($!)
    sleep 2   # openbox never puts a window in front that was already open when it started
    xterm -T "A test window" -geometry 60x12+100+100 & started+=($!)
    sleep 3
    run 0 '"title":"A test window"' windows --json
    run 0 '"title":"A test window"' capture --window "test window" --no-clipboard --no-shutter --no-recent --out "$work/window.png" --json
    run 0 '"title":"A test window"' capture --mode window --no-clipboard --no-shutter --no-recent --out "$work/front.png" --json
else missing "window captures: openbox or xterm is not installed"; fi

run 0 '"format":"gif"' record --rect 0,0,160,120 --seconds 1 --out "$work/clip.gif" --no-clipboard --json
if command -v gst-launch-1.0 > /dev/null && gst-inspect-1.0 mp4mux > /dev/null 2>&1; then
    run 0 '"format":"mp4"' record --rect 0,0,160,120 --seconds 2 --sound none --out "$work/clip.mp4" --no-clipboard --json
    # Ctrl+C reaches every program in the terminal's group, the encoder too, and still leaves a finished file.
    python3 - "$app" "$work/stopped.mp4" <<'E'
import os, signal, subprocess, sys, time
p = subprocess.Popen([sys.argv[1], 'record', '--rect', '0,0,800,600', '--seconds', '60', '--sound', 'none', '--out', sys.argv[2], '--no-clipboard'], start_new_session=True)
time.sleep(5); os.killpg(p.pid, signal.SIGINT)
sys.exit(p.wait(30))
E
    is "Ctrl+C stops a recording early" $? 0
    grep -q moov "$work/stopped.mp4" 2>/dev/null && pass "the stopped recording is a finished MP4" || fail "the stopped recording is not a finished MP4"
else missing "MP4 recording: GStreamer or its MP4 muxer is not installed"; fi

echo "== Beside a running KillerShot"
"$app" --tray > /dev/null 2>&1 & running=$!; started+=($running)
for _ in $(seq 100); do [ -S "$XDG_RUNTIME_DIR/KillerShot/KillerShot-Wake.sock" ] && break; sleep 0.1; done
sleep 2
run 0 "capture [options]" --help
run 0 '"total":1' recent --json
is "no request reached the running copy" "$(find "$work/home" -path '*OpenRequests*' -type f | wc -l)" 0
run 0 "Sent stop" recording stop
before=$(date +%s)
out=$(timeout 60 "$app" open "$work/shot.png" 2>&1); is "open hands the picture over" "$out" "$work/shot.png"
[ $(($(date +%s) - before)) -lt 15 ] && pass "open does not wait for the app" || fail "open waited for the app"
run 0 "Asked KillerShot to exit" exit
for _ in $(seq 100); do kill -0 $running 2>/dev/null || break; sleep 0.1; done
kill -0 $running 2>/dev/null && fail "the running copy did not exit" || pass "the running copy exited"

echo other | xclip -selection clipboard
"$app" --tray > /dev/null 2>&1 & running=$!; started+=($running)
for _ in $(seq 100); do [ -S "$XDG_RUNTIME_DIR/KillerShot/KillerShot-Wake.sock" ] && break; sleep 0.1; done
sleep 2
timeout 20 "$app" --capture all > /dev/null 2>&1; sleep 4
timeout 10 xclip -selection clipboard -t image/png -o > "$work/tray.png" 2>/dev/null
is "a capture by a copy started in the tray is on the clipboard" "$(size "$work/tray.png")" 800x600
kill $running 2>/dev/null

finish
