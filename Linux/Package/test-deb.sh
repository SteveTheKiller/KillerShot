#!/bin/bash
# Check a killershot package without installing anything.
#   Linux/Package/test-deb.sh <package> <version>
set -euo pipefail
package=$(realpath "$1") version=$2
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
fail() { echo "FAIL: $1" >&2; exit 1; }

dpkg-deb --contents "$package" > "$work/contents"
if awk '$2 != "root/root"' "$work/contents" | grep -q .; then fail "a packaged file does not belong to root"; fi
if awk '$1 !~ /^l/ && (substr($1, 6, 1) == "w" || substr($1, 9, 1) == "w")' "$work/contents" | grep -q .; then fail "another account can change a packaged file"; fi
if grep -qE '\.(dbg|pdb|xml)$' "$work/contents"; then fail "the package carries debug files"; fi
[ "$(dpkg-deb --field "$package" Version)" = "$version" ] || fail "the package version is not $version"
scripts=$(dpkg-deb --ctrl-tarfile "$package" | tar -t | grep -E '/(pre|post)(inst|rm)$' || true)
[ -z "$scripts" ] || fail "the package runs scripts as root: $scripts"
depends=$(dpkg-deb --field "$package" Depends)
# Ubuntu 22.04 has glibc 2.35 and ICU 70, and Debian 12 has glibc 2.36 and ICU 72.
needs=$(sed -n 's/.*libc6 (>= \([0-9.]*\)).*/\1/p' <<< "$depends")
[ -n "$needs" ] && dpkg --compare-versions "$needs" le 2.35 || fail "the app needs glibc ${needs:-of an unknown version}, and Ubuntu 22.04 has 2.35"
for icu in libicu70 libicu72; do grep -q "$icu\b" <<< "$depends" || fail "the package does not accept $icu"; done
grep -q "gstreamer1.0-tools" <<< "$depends" || fail "the package does not ask for gst-launch-1.0, which recording needs"

root=$work/root
dpkg-deb --extract "$package" "$root"
app=$root/opt/KillerShot
[ "$(readlink "$root/usr/bin/killershot")" = /opt/KillerShot/KillerShot ] || fail "killershot is not on the PATH"
entry=$root/usr/share/applications/net.thekiller.KillerShot.desktop
[ -f "$entry" ] || fail "the menu entry is not named for the app id the portals check"
program=$(sed -n 's/^Exec=\([^ ]*\).*/\1/p' "$entry")
[ -x "$root$program" ] || fail "the menu entry starts $program, which is not in the package"
[ -f "$root/usr/share/icons/hicolor/256x256/apps/$(sed -n 's/^Icon=//p' "$entry").png" ] || fail "the menu entry's icon is missing"
[ -f "$app/libe_sqlcipher.so" ] || fail "SQLCipher is missing, so the capture library cannot open"
[ -s "$root/usr/share/doc/killershot/copyright" ] || fail "the license is missing"
for part in skiasharp harfbuzzsharp ilcompiler; do
    ls "$root/usr/share/doc/killershot" | grep -qi "$part.*notices" || fail "the third-party notices for $part are missing"
done
grep -q "Copyright.*Avalonia" "$root/usr/share/doc/killershot/avalonia-LICENSE.txt" && grep -q "WITHOUT WARRANTY" "$root/usr/share/doc/killershot/avalonia-LICENSE.txt" || fail "Avalonia's license is incomplete"
missing=$(cd "$app" && LD_LIBRARY_PATH="$app" ldd ./KillerShot ./*.so | grep "not found" || true)
[ -z "$missing" ] || fail "libraries the app links to are not on this system: $missing"
echo "PASS: the package is complete, belongs to root and runs no scripts."
