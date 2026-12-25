#!/bin/bash
# Check the killershot packages without installing anything.
#   Linux/Package/test-packages.sh <folder build-packages.sh wrote to> <version>
set -euo pipefail
folder=$(realpath "$1") version=$2
package=$folder/killershot_${version}_amd64.deb
rpmfile=$folder/killershot-${version}-1.x86_64.rpm
tarball=$folder/killershot-${version}-linux-x86_64.tar.gz
appimage=$folder/killershot-${version}-x86_64.AppImage
for f in "$package" "$rpmfile" "$tarball" "$appimage"; do [ -f "$f" ] || { echo "FAIL: $f was not built" >&2; exit 1; }; done
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
fail() { echo "FAIL: $1" >&2; exit 1; }
# The right-click list on the dock or taskbar icon: every action starts this package's program and has an icon and
# its name in each of the app's languages.
languages=$(ls "$(dirname "$0")"/../../Strings/*.xaml | wc -l)
actions() {
    local id block count=0
    for id in $(sed -n 's/^Actions=//p' "$1" | tr ';' ' '); do
        block=$(sed -n "/^\[Desktop Action $id\]$/,/^$/p" "$1")
        grep -qE "^Exec=$2 --from-menu --(capture( monitor| all)?|record)$" <<< "$block" || fail "$3: the action $id does not start $2"
        grep -q '^Icon=.' <<< "$block" || fail "$3: the action $id has no icon"
        [ "$(grep -cE '^Name(\[[a-zA-Z_]+\])?=.' <<< "$block")" = "$languages" ] || fail "$3: the action $id is not named in all $languages languages"
        count=$((count + 1))
    done
    [ "$count" = 4 ] || fail "$3: the dock list has $count actions instead of 4"
}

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
[ "$(readlink "$app/KillerShot.Cli")" = KillerShot ] || fail "KillerShot.Cli, which tells other programs there is a command line, is missing"
[ "$(env -u DISPLAY -u WAYLAND_DISPLAY HOME="$work/clihome" timeout 20 "$app/KillerShot.Cli" version)" = "$version" ] || fail "the packaged command line does not answer"
entry=$root/usr/share/applications/net.thekiller.KillerShot.desktop
[ -f "$entry" ] || fail "the menu entry is not named for the app id the portals check"
program=$(sed -n '/^\[Desktop Action/q; s/^Exec=\([^ ]*\).*/\1/p' "$entry")
[ -x "$root$program" ] || fail "the menu entry starts $program, which is not in the package"
# Panels and menus take the picture of their own size, and one that is missing is shrunk from the next larger one.
for size in 16 22 24 32 48 64 128 256; do
    icon=$root/usr/share/icons/hicolor/${size}x$size/apps/$(sed -n '/^\[Desktop Action/q; s/^Icon=//p' "$entry").png
    # A PNG says its width and height behind sixteen bytes.
    [ -f "$icon" ] && [ "$(od -An -tx1 -N24 "$icon" | tr -d ' \n')" = "89504e470d0a1a0a0000000d49484452$(printf '%08x%08x' "$size" "$size")" ] || fail "the menu entry's icon is missing or is not $size pixels wide"
done
actions "$entry" "$program" "the packages"   # the RPM's copy is compared with this one below
[ -f "$app/libe_sqlcipher.so" ] || fail "SQLCipher is missing, so the capture library cannot open"
[ -s "$root/usr/share/doc/killershot/copyright" ] || fail "the license is missing"
grep -q "END OF TERMS" "$root/usr/share/doc/killershot/LICENSE-SelfieSegmenter.txt" || fail "the license of the model that finds people is missing"
for part in skiasharp harfbuzzsharp ilcompiler; do
    ls "$root/usr/share/doc/killershot" | grep -qi "$part.*notices" || fail "the third-party notices for $part are missing"
done
grep -q "Copyright.*Avalonia" "$root/usr/share/doc/killershot/avalonia-LICENSE.txt" && grep -q "WITHOUT WARRANTY" "$root/usr/share/doc/killershot/avalonia-LICENSE.txt" || fail "Avalonia's license is incomplete"
missing=$(cd "$app" && LD_LIBRARY_PATH="$app" ldd ./KillerShot ./*.so | grep "not found" || true)
[ -z "$missing" ] || fail "libraries the app links to are not on this system: $missing"
echo "PASS: the .deb is complete, belongs to root and runs no scripts."

# The RPM holds the same files as the .deb, runs no scripts, and asks for glibc 2.35 at most and libraries by soname.
# A Debian or Ubuntu builder has no RPM database, so queries use an empty one of their own.
mkdir "$work/rpmdb"
rpm() { command rpm --dbpath "$work/rpmdb" "$@"; }
[ "$(rpm -qp --qf '%{VERSION}' "$rpmfile")" = "$version" ] || fail "the RPM version is not $version"
[ -z "$(rpm -qp --scripts "$rpmfile")" ] || fail "the RPM runs scripts: $(rpm -qp --scripts "$rpmfile")"
rpm -qp --qf '[%{FILEUSERNAME}:%{FILEGROUPNAME} %{FILEMODES:perms} %{FILENAMES}\n]' "$rpmfile" > "$work/rpm-files"
if grep -v '^root:root ' "$work/rpm-files" | grep -q .; then fail "a file in the RPM does not belong to root"; fi
if awk '$2 !~ /^l/ && (substr($2, 6, 1) == "w" || substr($2, 9, 1) == "w")' "$work/rpm-files" | grep -q .; then fail "another account can change a file in the RPM"; fi
(cd "$root" && find opt usr ! -type d | sed 's:^:/:' | sort) > "$work/deb-list"
awk '{ print $3 }' "$work/rpm-files" | grep -vxE '/opt/KillerShot|/usr/share/doc/killershot' | sort > "$work/rpm-list"
diff "$work/deb-list" "$work/rpm-list" > "$work/list-diff" || fail "the RPM and the .deb hold different files: $(cat "$work/list-diff")"
rpm -qp --requires "$rpmfile" > "$work/rpm-requires"
rneeds=$(grep -oP 'GLIBC_\K[0-9.]+' "$work/rpm-requires" | sort -V | tail -1)
dpkg --compare-versions "${rneeds:-9}" le 2.35 || fail "the RPM needs glibc ${rneeds:-of an unknown version}"
grep -q 'libicuuc.so.70' "$work/rpm-requires" && grep -q 'libicuuc.so.78' "$work/rpm-requires" || fail "the RPM does not accept ICU 70 to 78"
if grep -qi 'skiasharp\|harfbuzzsharp\|e_sqlcipher' "$work/rpm-requires"; then fail "the RPM asks for a library it carries itself"; fi
grep -q 'gst-launch-1.0' "$work/rpm-requires" || fail "the RPM does not ask for gst-launch-1.0, which recording needs"
if rpm -qp --provides "$rpmfile" | grep -qi 'skiasharp\|harfbuzzsharp\|e_sqlcipher'; then fail "the RPM offers a library it carries for itself"; fi
mkdir "$work/rpmroot"
(cd "$work/rpmroot" && rpm2cpio "$rpmfile" | cpio -idm --quiet)
for f in $(cat "$work/deb-list"); do
    [ -L "$root$f" ] || cmp -s "$root$f" "$work/rpmroot$f" || fail "$f differs between the RPM and the .deb"
done
echo "PASS: the RPM holds the .deb's files, belongs to root, runs no scripts, and its requirements are portable."

# The tarball is one KillerShot folder owned by root, and its libraries are all found where it is unpacked.
tar -tvzf "$tarball" > "$work/tar-list"
if awk '$2 != "root/root" && $2 != "0/0"' "$work/tar-list" | grep -q .; then fail "a file in the tarball does not belong to root"; fi
if awk '$1 !~ /^l/ && (substr($1, 6, 1) == "w" || substr($1, 9, 1) == "w")' "$work/tar-list" | grep -q .; then fail "another account can change a file in the tarball"; fi
if awk '{ print $6 }' "$work/tar-list" | grep -v '^KillerShot/' | grep -q .; then fail "the tarball has files outside its KillerShot folder"; fi
mkdir "$work/untar"
tar -xzf "$tarball" -C "$work/untar"
for f in KillerShot libe_sqlcipher.so net.thekiller.KillerShot.desktop killershot.png doc/copyright; do [ -e "$work/untar/KillerShot/$f" ] || fail "the tarball has no $f"; done
[ -x "$work/untar/KillerShot/KillerShot" ] || fail "the tarball's KillerShot cannot be started"
cmp -s "$entry" "$work/untar/KillerShot/net.thekiller.KillerShot.desktop" || fail "the tarball's menu entry differs from the .deb's"
untarred=$(cd "$work/untar/KillerShot" && LD_LIBRARY_PATH="$PWD" ldd ./KillerShot ./*.so | grep "not found" || true)
[ -z "$untarred" ] || fail "libraries the unpacked app links to are not on this system: $untarred"
(cd "$work/untar" && find KillerShot ! -type d | sort) | sed -n 's:^KillerShot/::p' | grep -vE '^(doc/|net\.thekiller\.KillerShot\.desktop$|killershot\.png$)' | sort > "$work/tar-app"
(cd "$app" && find . ! -type d | sed 's:^\./::' | sort) | diff - "$work/tar-app" > /dev/null || fail "the tarball's app files differ from the .deb's"
for f in $(cat "$work/tar-app"); do cmp -s "$app/$f" "$work/untar/KillerShot/$f" || fail "$f differs between the tarball and the .deb"; done
echo "PASS: the tarball is one root-owned KillerShot folder with the same files and its libraries found."

# The AppImage holds the .deb's app, starts it through AppRun, and its menu entry runs the program wherever the file is.
[ -x "$appimage" ] || fail "the AppImage was not built or is not executable"
[ "$(head -c 4 "$appimage" | od -An -c | tr -d ' ')" = '177ELF' ] || fail "the AppImage does not start with its starter"
(cd "$work" && "$appimage" --appimage-extract > /dev/null) || fail "the AppImage did not unpack"
squash=$work/squashfs-root
for f in $(cd "$app" && ls); do cmp -s "$app/$f" "$squash/usr/lib/killershot/$f" || fail "$f differs between the AppImage and the .deb"; done
aentry=$squash/net.thekiller.KillerShot.desktop
grep -qx 'Exec=KillerShot --open %f' "$aentry" || fail "the AppImage menu entry starts a fixed path"
actions "$aentry" KillerShot "the AppImage"
grep -qx "X-AppImage-Version=$version" "$aentry" || fail "the AppImage version is not in its menu entry"
[ -f "$squash/killershot.png" ] && [ -L "$squash/.DirIcon" ] || fail "the AppImage has no icon"
[ -s "$squash/usr/share/doc/killershot/copyright" ] && [ -s "$squash/usr/share/doc/killershot/appimage-runtime-LICENSE.txt" ] || fail "the AppImage has no licenses"
[ "$(env -u DISPLAY -u WAYLAND_DISPLAY HOME="$work/clihome" timeout 20 "$squash/AppRun" version)" = "$version" ] || fail "the AppImage command line does not answer"
echo "PASS: the AppImage holds the .deb's app, its menu entry and icon, its licenses, and its command line works."
