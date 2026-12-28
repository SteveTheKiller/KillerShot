#!/bin/bash
# Build KillerShot natively and pack the same files four ways:
#   killershot_<version>_amd64.deb      for Debian and Ubuntu, installs in /opt/KillerShot
#   killershot-<version>-1.x86_64.rpm   for Fedora and openSUSE Leap 16, installs in /opt/KillerShot
#   killershot-<version>-linux-x86_64.tar.gz   a KillerShot folder that runs where it is unpacked
#   killershot-<version>-x86_64.AppImage       the same folder as one file that runs where it is saved
#   Linux/Package/build-packages.sh <output folder>
# Run it on 64-bit Linux with the .NET 10 SDK, clang, binutils, python3, dpkg-deb, rpmbuild and mksquashfs. The packages ask
# for the newest glibc version the app uses. Building on a newer system can raise that; Linux/OlderGlibc.c keeps it
# at what Ubuntu 22.04 and Debian 12 have, and test-packages.sh refuses a package that needs more.
# The encrypted library needs libe_sqlcipher.so. third_party/sqlcipher/make-libe_sqlcipher.sh builds it from verified
# source into third_party/sqlcipher first, every time, so no Linux binary is kept in git. That needs curl, tclsh and gcc.
# Neither package runs scripts on install or removal; dpkg's and rpm's own triggers pick up the menu entry and icon.
set -euo pipefail
output=$(realpath -m "${1:?Give the folder for the package.}")
source=$(realpath "$(dirname "$0")/../..")
dotnet=$(command -v dotnet || echo "$HOME/.dotnet/dotnet")
version=$(grep -oP '(?<=<Version>)\d+\.\d+\.\d+(?=</Version>)' "$source/Linux/KillerShot.Linux.csproj")
bash "$source/third_party/sqlcipher/make-libe_sqlcipher.sh" "$source/third_party/sqlcipher/libe_sqlcipher.so" > /dev/null
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
umask 022

python3 "$source/Linux/translate.py" > "$work/translate.log" || { cat "$work/translate.log" >&2; exit 1; }
"$dotnet" publish "$source/Linux/KillerShot.Linux.csproj" -c Release -r linux-x64 -p:KstNative=true -o "$work/published" > "$work/publish.log" 2>&1 \
    || { grep -E 'error|rror\(s\)' "$work/publish.log" >&2 || tail -20 "$work/publish.log" >&2; exit 1; }

root=$work/package
app=$root/opt/KillerShot
doc=$root/usr/share/doc/killershot
mkdir -p "$app" "$doc" "$root/usr/bin" "$root/DEBIAN"
install -m 755 "$work/published/KillerShot" "$app/KillerShot"
install -m 644 "$work"/published/*.so "$app/"
# KillerShot 2.0.0 has no commands and opens its window when asked for help. Other programs look for this name,
# which only a KillerShot with the command line has, so they never start one to find out.
ln -s KillerShot "$app/KillerShot.Cli"
ln -s /opt/KillerShot/KillerShot "$root/usr/bin/killershot"
# The screenshot and screen cast portals accept the app only under its id, so the menu entry carries that name.
install -D -m 644 "$source/Linux/Package/KillerShot.desktop" "$root/usr/share/applications/net.thekiller.KillerShot.desktop"
# The app's icon has a picture for each of these sizes but 22, which only Linux panels use. They are PNGs in there already.
icons=$root/usr/share/icons/hicolor
for size in 16 22 24 32 48 64 128 256; do mkdir -p "$icons/${size}x$size/apps"; done
python3 - "$source/Resources/kst-icon.ico" "$icons" 16 24 32 48 64 128 256 <<'EOF'
import struct, sys
ico = open(sys.argv[1], "rb").read()
entries = [struct.unpack_from("<BBBBHHII", ico, 6 + 16 * i) for i in range(struct.unpack_from("<H", ico, 4)[0])]
pictures = {entry[0] or 256: ico[entry[7]:entry[7] + entry[6]] for entry in entries}
for size in sys.argv[3:]:
    open(f"{sys.argv[2]}/{size}x{size}/apps/killershot.png", "wb").write(pictures[int(size)])
EOF
cp "$source/Linux/Package/killershot-22.png" "$icons/22x22/apps/killershot.png"
chmod 644 "$icons"/*/apps/killershot.png

install -m 644 "$source/LICENSE.txt" "$doc/copyright"
install -m 644 "$source"/Fonts/*OFL.txt "$source"/Fonts/*LICENSE.txt "$source"/third_party/{sqlcipher,selfie-segmenter}/LICENSE-*.txt "$doc/"
packages=${NUGET_PACKAGES:-$HOME/.nuget/packages}
for part in skiasharp.nativeassets.linux harfbuzzsharp.nativeassets.linux runtime.linux-x64.microsoft.dotnet.ilcompiler; do
    used=$(grep -oiP "\"$part/\K[^\"]+(?=\": *\{)" "$source/Linux/obj/project.assets.json" | head -1)
    # The compiler is fetched beside the project's own packages, so its version is not always listed there.
    [ -n "$used" ] || used=$(ls "$packages/$part" | sort -V | tail -1)
    for notice in "$packages/$part/$used"/LICENSE* "$packages/$part/$used"/THIRD-PARTY-NOTICES*; do
        [ ! -f "$notice" ] || install -m 644 "$notice" "$doc/$part-$(basename "$notice")"
    done
done

# Avalonia's packages name the MIT license without carrying its text, so it is written out with their copyright line.
avalonia=$(sed -n 's:.*<copyright>\(.*\)</copyright>.*:\1:p' "$packages"/avalonia/*/avalonia.nuspec | tail -1)
[ -n "$avalonia" ] || { echo "Avalonia's copyright line was not found." >&2; exit 1; }
{ printf 'Avalonia\nThe MIT License (MIT)\n%s\n\n' "$avalonia"; sed -n '/^Permission is hereby granted/,$p' "$doc/skiasharp.nativeassets.linux-LICENSE.txt"; } > "$doc/avalonia-LICENSE.txt"

glibc=$(objdump -T "$app"/KillerShot "$app"/*.so | grep -oP 'GLIBC_\K[0-9.]+' | sort -V | tail -1)
# ICU, OpenSSL, the X11 and Wayland libraries and GStreamer's tools are opened or started by name while it runs, so
# nothing in the files lists them. Recording and Scenes run gst-launch-1.0; the base and good plugins have the
# converters, the MP4 muxer, the webcam and the virtual camera. PipeWire's plugin records under Wayland, the ugly
# or bad plugins have an H.264 encoder, libav has the AAC encoder for sound, and v4l2loopback is the virtual camera.
# Text recognition opens the distribution's libtesseract.so.5 and reads its language files, English at least.
# Starting the camera loads the module through pkexec, which Ubuntu 22.04 has in policykit-1.
cat > "$root/DEBIAN/control" <<EOF
Package: killershot
Version: $version
Architecture: amd64
Maintainer: Steve the Killer <steve@thekiller.net>
Section: graphics
Priority: optional
Homepage: https://killershot.net
Installed-Size: $(du -sk "$root/opt" "$root/usr" | awk '{ total += $1 } END { print total }')
Depends: libc6 (>= $glibc), libgcc-s1, libstdc++6, ca-certificates, libfontconfig1, libicu78 | libicu77 | libicu76 | libicu74 | libicu72 | libicu70, libssl3t64 | libssl3, libx11-6, libice6, libsm6, libxcursor1, libxext6, libxfixes3, libxi6, libxrandr2, libxkbcommon0, libwayland-client0, libwayland-cursor0, gstreamer1.0-tools, gstreamer1.0-plugins-base, gstreamer1.0-plugins-good
Recommends: gstreamer1.0-pipewire, gstreamer1.0-plugins-ugly | gstreamer1.0-plugins-bad, gstreamer1.0-libav, xdg-desktop-portal, libtesseract5, tesseract-ocr-eng, fonts-liberation, xdg-utils
Suggests: v4l2loopback-dkms, v4l2loopback-utils, pkexec | policykit-1
Description: Encrypted screenshot album and virtual camera
 KillerShot captures a region, a window or the whole screen, records the
 screen to MP4 or GIF, stitches scrolling captures and annotates pictures in
 its editor. Captures go in an album with collections and search, encrypted
 with a key in your desktop's keyring or with a password you set. With neither,
 a new album is not encrypted.
 .
 Scenes put screens, windows, webcams, pictures and text together, and the
 scene can be a virtual camera for video calls through v4l2loopback.
EOF
(cd "$root" && find opt usr -type f -print0 | sort -z | xargs -0 md5sum) > "$root/DEBIAN/md5sums"
mkdir -p "$output"
package=killershot_${version}_amd64.deb
dpkg-deb --root-owner-group -Zxz --build "$root" "$work/$package" > /dev/null
cp --no-preserve=all "$work/$package" "$output/$package"
echo "$output/$package"

# The RPM carries the same files. Its libraries are named by soname, which Fedora and openSUSE Leap 16 both provide, and
# rpmbuild adds the glibc and libstdc++ versions it reads from the files themselves. The GStreamer programs and
# plugins have different package names on the two families, so those are written as either name.
rpmtop=$work/rpm
mkdir -p "$rpmtop/SPECS" "$rpmtop/RPMS"
icu=$(for n in 78 77 76 75 74 73 72 71 70; do printf 'libicuuc.so.%s()(64bit) or ' "$n"; done)
cat > "$rpmtop/SPECS/killershot.spec" <<EOF
Name: killershot
Version: $version
Release: 1
Summary: Encrypted screenshot album and virtual camera
License: GPL-3.0-only
URL: https://killershot.net
ExclusiveArch: x86_64
AutoReqProv: yes
%global __provides_exclude_from ^/opt/KillerShot/.*\$
%global __requires_exclude ^lib(SkiaSharp|HarfBuzzSharp|e_sqlcipher)\\\\.so.*\$
%global debug_package %{nil}
%global __strip /bin/true
%global __brp_strip /bin/true
%global __os_install_post %{nil}
Requires: ca-certificates
Requires: (${icu% or })
Requires: libssl.so.3()(64bit), libfontconfig.so.1()(64bit), libX11.so.6()(64bit), libICE.so.6()(64bit), libSM.so.6()(64bit)
Requires: libXcursor.so.1()(64bit), libXext.so.6()(64bit), libXfixes.so.3()(64bit), libXi.so.6()(64bit), libXrandr.so.2()(64bit)
Requires: libxkbcommon.so.0()(64bit), libwayland-client.so.0()(64bit), libwayland-cursor.so.0()(64bit)
Requires: /usr/bin/gst-launch-1.0
Requires: (gstreamer1-plugins-base or gstreamer-plugins-base)
Requires: (gstreamer1-plugins-good or gstreamer-plugins-good)
Recommends: (pipewire-gstreamer or gstreamer-plugins-pipewire)
Recommends: (gstreamer1-plugins-ugly or gstreamer-plugins-ugly or gstreamer1-plugins-bad-free or gstreamer-plugins-bad)
Recommends: (gstreamer1-libav or gstreamer-plugins-libav)
Recommends: xdg-desktop-portal, (tesseract-libs or libtesseract5), (tesseract-langpack-eng or tesseract-ocr-traineddata-english)
Recommends: liberation-fonts, xdg-utils
Suggests: v4l2loopback, polkit

%description
KillerShot captures a region, a window or the whole screen, records the
screen to MP4 or GIF, stitches scrolling captures and annotates pictures in
its editor. Captures go in an album with collections and search, encrypted
with a key in your desktop's keyring or with a password you set. With neither,
a new album is not encrypted.

Scenes put screens, windows, webcams, pictures and text together, and the
scene can be a virtual camera for video calls through v4l2loopback.

%install
cp -a "$root/opt" "$root/usr" %{buildroot}/

%files
%defattr(-,root,root,-)
/opt/KillerShot
/usr/bin/killershot
/usr/share/applications/net.thekiller.KillerShot.desktop
/usr/share/icons/hicolor/*/apps/killershot.png
%doc /usr/share/doc/killershot
EOF
rpmbuild --quiet -bb --define "_topdir $rpmtop" --define "_build_id_links none" --define "_buildhost localhost" "$rpmtop/SPECS/killershot.spec" > "$work/rpm.log" 2>&1 \
    || { cat "$work/rpm.log" >&2; exit 1; }
rpm=killershot-${version}-1.x86_64.rpm
cp --no-preserve=all "$rpmtop/RPMS/x86_64/$rpm" "$output/$rpm"
echo "$output/$rpm"

# The tarball is one KillerShot folder: the app, its libraries, the menu entry, the icon and the notices.
# It needs no installing; ./KillerShot starts it where it was unpacked.
tree=$work/tar/KillerShot
mkdir -p "$tree"
cp -a "$app/." "$tree/"
cp -a "$root/usr/share/applications/net.thekiller.KillerShot.desktop" "$root/usr/share/icons/hicolor/256x256/apps/killershot.png" "$tree/"
cp -a "$doc" "$tree/doc"
tarball=killershot-${version}-linux-x86_64.tar.gz
tar --owner=0 --group=0 --numeric-owner --sort=name -C "$work/tar" -czf "$work/$tarball" KillerShot
cp --no-preserve=all "$work/$tarball" "$output/$tarball"
echo "$output/$tarball"

# The AppImage is one file that runs where it is saved: the AppImage starter, then a compressed AppDir holding the same
# app, libraries, menu entry, icon and notices as the packages. The starter is downloaded like the other Linux binaries
# and refused unless it is the one third_party/AppImage/VENDORING.md names.
command -v mksquashfs > /dev/null || { echo "mksquashfs is missing. Install the squashfs-tools package." >&2; exit 1; }
id=net.thekiller.KillerShot
starter=$work/runtime-x86_64
curl -fsSL -o "$starter" https://github.com/AppImage/type2-runtime/releases/download/20251108/runtime-x86_64
echo "2fca8b443c92510f1483a883f60061ad09b46b978b2631c807cd873a47ec260d  $starter" | sha256sum -c --quiet - \
    || { echo "The AppImage starter is not the one third_party/AppImage/VENDORING.md names." >&2; exit 1; }
appdir=$work/AppDir
mkdir -p "$appdir/usr/lib/killershot" "$appdir/usr/share"
cp -a "$app/." "$appdir/usr/lib/killershot/"
cp -a "$root/usr/share/applications" "$root/usr/share/icons" "$root/usr/share/doc" "$appdir/usr/share/"
install -m 644 "$source/third_party/AppImage/LICENSE.txt" "$appdir/usr/share/doc/killershot/appimage-runtime-LICENSE.txt"
# An AppImage has no fixed path, so its menu entry names the program, and the desktop's AppImage tools put the path in.
sed -e 's|^Exec=/opt/KillerShot/KillerShot|Exec=KillerShot|' -e '/^\[Desktop Entry\]$/a X-AppImage-Version='"$version" \
    "$root/usr/share/applications/$id.desktop" > "$appdir/$id.desktop"
cp -a "$appdir/$id.desktop" "$appdir/usr/share/applications/$id.desktop"
cp -a "$root/usr/share/icons/hicolor/256x256/apps/killershot.png" "$appdir/killershot.png"
ln -s killershot.png "$appdir/.DirIcon"
tr -d '\r' < "$source/Linux/Package/AppRun" > "$appdir/AppRun"
chmod 755 "$appdir/AppRun"
# A build that lost any of these would start, or show, nothing.
for part in AppRun "$id.desktop" killershot.png usr/lib/killershot/KillerShot usr/lib/killershot/libe_sqlcipher.so \
    usr/lib/killershot/libSkiaSharp.so usr/lib/killershot/libHarfBuzzSharp.so \
    usr/share/doc/killershot/copyright usr/share/doc/killershot/appimage-runtime-LICENSE.txt; do
    [ -e "$appdir/$part" ] || { echo "The AppImage would be missing $part." >&2; exit 1; }
done
grep -q '^Exec=/opt' "$appdir/$id.desktop" && { echo "The AppImage menu entry still starts /opt/KillerShot." >&2; exit 1; }
mksquashfs "$appdir" "$work/files" -root-owned -noappend -comp zstd -Xcompression-level 19 -b 1M -no-progress -quiet
appimage=killershot-${version}-x86_64.AppImage
cat "$starter" "$work/files" > "$work/$appimage"
cp --no-preserve=all "$work/$appimage" "$output/$appimage"
chmod 755 "$output/$appimage"
echo "$output/$appimage"
