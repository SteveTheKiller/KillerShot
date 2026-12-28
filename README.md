<p align="center">
  <a href="https://killershot.net"><picture>
    <source media="(prefers-color-scheme: light)" srcset="docs/banner-light.png">
    <img src="docs/banner.png" height="180" alt="KillerShot: Encrypted Screenshot Album and Virtual Camera for Windows and Linux">
  </picture></a>
</p>

**Encrypted Screenshot Album and Virtual Camera for Windows and Linux.** KillerShot is free and open source. It captures exactly what you select, pixel for pixel, puts the picture on the clipboard and keeps it in an encrypted album you can search. It also puts your screen, webcam, pictures and text together in scenes, and shows them in video calls as a webcam called KillerShot.

[Download KillerShot.exe](https://github.com/SteveTheKiller/KillerShot/releases/latest/download/KillerShot.exe) from the latest release. It runs portable, installs per user or for everyone from its footer badge, or installs machine-wide with `KillerShot.exe /silent` from an elevated prompt.

WinGet:

```powershell
winget install killershot
```

How-tos and every shortcut are on the [help page](https://killershot.net/help.html). The capture and recording pipelines, album encryption, DPI handling and encoder limits are on the [technical page](https://killershot.net/technical.html).

## Features

- **An encrypted album.** Every capture goes into a SQLCipher (AES-256) library that opens with your Windows account or a password you set. On Linux it opens with your desktop's keyring or a password, and with neither, a new album is not encrypted. Browse it as shelves of carousels, a grid or a timeline, by collection or by date, and search window titles, program names, notes and the text inside each picture.
- **Scenes (F10) and a virtual camera.** Put your screen, a window, a region, your webcam, pictures and text together in one live picture, starting from a ready-made layout, and switch scenes with the keys 1 to 9. Blur or remove the background behind you, with or without a green screen. Start camera (Ctrl+K) puts the scene in Teams, Zoom and other apps as a webcam called KillerShot, Take picture (Space or Ctrl+T, and Pause from any program) puts a still of it in your album, with a self timer if you want to be in it, and Record scene (Ctrl+R) saves it as an MP4, scene changes included.
- **Print Screen, taken over.** Print Screen captures a region, Alt+Print Screen the active window, Ctrl+Print Screen the monitor under the pointer and Shift+Print Screen every monitor. Ctrl+Shift+Print Screen starts or stops a recording, and every shortcut can be changed or turned off.
- **A frozen desktop.** Region capture works over a still copy of the whole desktop, so open menus and tooltips stay in the picture and the selection overlay never does. Covered windows come out whole through Windows Graphics Capture.
- **Recordings in the library.** Record a region, window or monitor to MP4 with system sound, the microphone or both, or to an animated GIF. A window is recorded on its own, without the windows covering it. Keep recordings as plain video files or move them into the encrypted album.
- **Files (F6).** Browse folders in tabs with list, icons and details views, the way KillerShell does. Rename, copy, move and recycle files, star your folders, export a listing as CSV or HTML, and open images in the editor.
- **An editor built for screenshots.** It has pen, highlighter, arrow, line, rectangle, ellipse, fill, text, numbered steps, callouts, redaction and crop, with 50 steps of undo. Exports keep the capture's exact pixel size.
- **Redaction that sticks.** Redaction is an opaque block, not a blur. Auto redact finds email addresses, card numbers, phone numbers, US Social Security numbers, IP addresses, keys and passwords, and can cover them on every new capture before it is saved or copied.
- **Text and QR reading.** Copy the text out of a picture or a dragged region with Windows text recognition, and read QR codes with local checks for disguised links. Both run on your own computer.
- **Scrolling capture.** Pick a region, scroll the page yourself, and KillerShot stitches the result, keeping sticky headers once.
- **Linked folders.** Link any local folder, mapped drive or network share as a collection. The pictures stay where they are, and Windows' Screenshots folder shows as a live collection beside your own.
- **Make PDF.** With KillerPDF installed, a folder's or a collection's pictures become one PDF from its right-click card.
- **Clipboard and files.** Every capture goes to the clipboard as PNG and as a standard bitmap, and can save to a folder as PNG or JPEG, named from a pattern.
- **Scripts and agents.** A headless command line with JSON output and dependable exit codes covers capture, recording, the album, text and QR reading. Run `KillerShot.exe --help`, or `killershot --help` on Linux, for the commands. KillerMCP gives connected agents the same tools.
- **Fourteen themes.** Dark with Teal is the default, and Trash Polka puts a tattoo-style ink background behind everything in your accent color. Eight accents, Film Grain on or off, and 28 languages, including Hindi, Indonesian, and Arabic, Hebrew, Persian and Urdu right to left. F1 shows every shortcut as a list or a keyboard map.
- **You decide what you share.** Your captures live in an encrypted album on your own computer, and you choose when one leaves it by pasting, saving or sharing it. KillerShot asks GitHub for the latest release when it starts, and you can turn that off in App Settings (Ctrl+,).

## Requirements

- Windows 11 (build 22000 or later), x64
- The `KillerShot.exe` download needs the .NET 10 Desktop Runtime. The Microsoft Store copy carries its own runtime.

## Install on Linux

KillerShot also runs on Linux, 64-bit only, under Wayland and X11. It has the album, the editor, region and screen captures, scrolling capture, MP4 and GIF recording and Scenes on both, and window capture and recording under X11. The Orca screen reader speaks its messages.

Add the Killer Tools repository once, and KillerShot installs and updates with the rest of your system.

On Ubuntu and Debian, with apt:

```bash
sudo wget -nv -NP /usr/share/keyrings https://packages.killertools.net/killertools.gpg
sudo wget -nv -NP /etc/apt/sources.list.d https://packages.killertools.net/killertools.sources
sudo apt update
sudo apt install killershot
```

On Fedora, with dnf:

```bash
sudo curl -fsSL -o /etc/yum.repos.d/killertools.repo https://packages.killertools.net/killertools.repo
sudo dnf install killershot
```

On openSUSE Leap 16 or Tumbleweed, with zypper:

```bash
sudo zypper addrepo -f https://packages.killertools.net/killertools.repo
sudo zypper --gpg-auto-import-keys refresh killertools
sudo zypper install killershot
```

You can also download a package from the [latest release](https://github.com/SteveTheKiller/KillerShot/releases/latest) and install it from the folder you saved it in. Use the [.deb](https://github.com/SteveTheKiller/KillerShot/releases/latest/download/KillerShot-linux-amd64.deb) on Ubuntu 22.04, Debian 12 and newer with `sudo apt install ./KillerShot-linux-amd64.deb`, or the [.rpm](https://github.com/SteveTheKiller/KillerShot/releases/latest/download/KillerShot-linux-x86_64.rpm) on Fedora with `sudo dnf install ./KillerShot-linux-x86_64.rpm`, or on openSUSE Leap 16 with `sudo zypper install --allow-unsigned-rpm ./KillerShot-linux-x86_64.rpm`. On any other distribution, unpack the [.tar.gz](https://github.com/SteveTheKiller/KillerShot/releases/latest/download/KillerShot-linux-x86_64.tar.gz) and run `KillerShot` from its folder.

To run it without installing anything, download [KillerShot-x86_64.AppImage](https://github.com/SteveTheKiller/KillerShot/releases/latest/download/KillerShot-x86_64.AppImage), make it executable with `chmod +x KillerShot-x86_64.AppImage`, and start it. It's the same app in one file.

The packages install in `/opt/KillerShot`, add the `killershot` command and a menu entry, and need no .NET install. Remove one with `sudo apt remove killershot`, `sudo dnf remove killershot` or `sudo zypper remove killershot`.

Print Screen and the other capture keys work directly under X11. Under Wayland your desktop keeps the keyboard, so its own shortcuts start the captures, and KillerShot's capture settings list the command to bind to a key for each one. A scene's camera appears in video calls through v4l2loopback.

The album's key is kept in your desktop's keyring, such as GNOME Keyring or KWallet, or you can set an album password. With no keyring running and no password, a new album is not encrypted.

KillerShot checks GitHub for a new version as it does on Windows. The AppImage downloads the new one, checks it against the release's signed SHA256SUMS.txt, and swaps itself. A .deb or .rpm shows the one command that upgrades it and adds the repository if it isn't set up yet, after which it updates with the rest of the system. The .tar.gz opens the release page.

## Build from source

```powershell
git clone https://github.com/SteveTheKiller/KillerShot.git
cd KillerShot
dotnet build KillerShot.csproj -c Release
dotnet build KillerShot.Cli\KillerShot.Cli.csproj -c Release
```

Building requires the .NET 10 SDK. `KillerShot.csproj` builds the app, which also runs the command line. `KillerShot.Cli.csproj` builds `KillerShot.Cli.exe`, a console entry point for the same commands, so their output shows in a terminal without redirection.

`brand/` holds the working artwork and is not tracked. Everything the app uses is generated into `Resources/`, which is tracked, so a fresh clone builds without it.

## Command line in scripts

`KillerShot.exe` is a Windows app, so PowerShell and Command Prompt don't wait for it, and `$LASTEXITCODE` doesn't hold its result. Start it and wait for the exit code instead:

```powershell
$run = Start-Process KillerShot.exe -ArgumentList '--cli', 'capture', '--monitor', '1', '--json' -Wait -PassThru -NoNewWindow
$run.ExitCode
```

Exit code `0` means success, `1` a failed command and `2` a usage error. Add `-RedirectStandardOutput` to keep the JSON.

On Linux, `killershot` takes the same commands, waits for them and returns the same exit codes:

```bash
killershot capture --mode all --json
```

Commands that only work with files, settings or the album also run without a desktop, such as over SSH. Under Wayland, commands can't capture a window or use the clipboard, and your desktop may ask which screen to share before the first recording.

## Uninstalling from scripts

Run `KillerShot.exe /uninstall-silent` from the installed folder. Albums and captures are kept.

Exit code `997` means removal is pending and finishes after the app closes. It's an accepted handoff, not a finished removal. The command prints the operation folder that holds `status.json`, which reads `Completed` with exit code `0`, or `Failed` with its error. Deployment manifests that use this command must accept `997` as a success code.

## Translations

UI strings live in `Strings/`, one XAML `ResourceDictionary` per locale. Missing keys fall back to English.

## Changelog

See [CHANGELOG.md](CHANGELOG.md).

## License

GPLv3. See [LICENSE.txt](LICENSE.txt). If you fork, modify or redistribute KillerShot, your version must also be released under GPLv3 with its source available.

The album uses SQLCipher, built from upstream source as `third_party/sqlcipher/e_sqlcipher.dll` (see the README there), under its BSD-style license.

Scenes tell a person from the background with Google's Selfie Segmenter, carried in a format of KillerShot's own as `third_party/selfie-segmenter/person-mask.bin` (see the README there), under the Apache License 2.0 ([license](third_party/selfie-segmenter/LICENSE-SelfieSegmenter.txt)).

Bundled fonts keep their own licenses:

- Killer Sans and Killer Sans UI: SIL OFL 1.1 ([license](Fonts/KillerSans-OFL.txt))
- Lacquer: SIL OFL 1.1 ([license](Fonts/Lacquer-OFL.txt))
- Punktype ([license](Fonts/Punktype-LICENSE.txt))
