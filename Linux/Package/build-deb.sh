#!/bin/bash
# Build KillerShot natively and pack it as killershot_<version>_amd64.deb, which installs it in /opt/KillerShot.
#   Linux/Package/build-deb.sh <output folder>
# Run it on 64-bit Linux with the .NET 10 SDK, clang, binutils and python3. The package asks for the newest glibc
# version the app uses. Building on a newer system can raise that; Linux/OlderGlibc.c keeps it at what Ubuntu 22.04
# and Debian 12 have, and test-deb.sh refuses a package that needs more.
# third_party/sqlcipher/libe_sqlcipher.so must be in place first: the encrypted library cannot open without it.
# It runs no scripts on install or removal; dpkg's own triggers pick up the menu entry and icon.
set -euo pipefail
output=$(realpath -m "${1:?Give the folder for the package.}")
source=$(realpath "$(dirname "$0")/../..")
dotnet=$(command -v dotnet || echo "$HOME/.dotnet/dotnet")
version=$(grep -oP '(?<=<Version>)\d+\.\d+\.\d+(?=</Version>)' "$source/Linux/KillerShot.Linux.csproj")
[ -f "$source/third_party/sqlcipher/libe_sqlcipher.so" ] || { echo "third_party/sqlcipher/libe_sqlcipher.so is missing." >&2; exit 1; }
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
ln -s /opt/KillerShot/KillerShot "$root/usr/bin/killershot"
# The screenshot and screen cast portals accept the app only under its id, so the menu entry carries that name.
install -D -m 644 "$source/Linux/Package/KillerShot.desktop" "$root/usr/share/applications/net.thekiller.KillerShot.desktop"
install -D -m 644 "$source/Resources/kst-icon.png" "$root/usr/share/icons/hicolor/256x256/apps/killershot.png"

install -m 644 "$source/LICENSE.txt" "$doc/copyright"
install -m 644 "$source"/Fonts/*OFL.txt "$source"/Fonts/*LICENSE.txt "$source"/third_party/sqlcipher/LICENSE-*.txt "$doc/"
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
Description: Screenshots, screen recording and an image editor
 KillerShot captures a region, a window or the whole screen, records the
 screen to MP4 or GIF, stitches scrolling captures and annotates pictures in
 its editor. Captures go in an encrypted library with collections and search.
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
