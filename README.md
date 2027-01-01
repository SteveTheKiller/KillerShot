<p align="center">
  <a href="https://killershot.net"><picture>
    <source media="(prefers-color-scheme: light)" srcset="docs/banner-light.png">
    <img src="docs/banner.png" height="180" alt="KillerShot: Encrypted Screenshot Album and Virtual Camera for Windows and Linux">
  </picture></a>
</p>

KillerShot is a free, open-source screen capture studio for Windows and Linux. It keeps your captures in an encrypted album you can search, and puts your screen and webcam into video calls as a virtual camera.

## Features

- Capture a region, a window, a monitor, or everything with Print Screen
- Freeze the screen first, so open menus and tooltips stay in the picture
- Capture a covered window whole
- Capture long pages by scrolling, with sticky headers kept once
- Repeat a capture on a timer
- Copy every capture to the clipboard, and save it as PNG or JPEG
- Keep captures in an album encrypted with AES-256
- Search by window title, program, note, or the text in a picture
- Browse the album as carousels, a grid, or a timeline
- Sort captures into collections, and link folders and network shares
- Mark up with pen, highlighter, arrows, lines, shapes, and fill
- Add text, numbered steps, and callouts, and undo any of it
- Crop, trim, rotate, resize, and print pictures
- Redact for good with solid blocks
- Cover emails, card numbers, and passwords before a capture is saved or copied
- Copy the text out of a picture
- Read QR codes and spot disguised links
- Record a region, window, or monitor to MP4 or GIF, with sound in MP4
- Record a window without the windows covering it
- Combine your screen, webcam, pictures, and text in scenes
- Show a scene in Teams, Zoom, and other apps as a webcam
- Blur or remove your background, with or without a green screen
- Start from ready-made layouts, and switch scenes with a key
- Take a picture of a scene with a self timer, or record it
- Manage files in tabs, star folders, and export listings as CSV or HTML
- Turn a folder or collection into one PDF with KillerPDF
- Capture, record, edit, and convert pictures from the command line
- Let AI agents use it through KillerMCP
- Put the sidebar on either side, with icons in three sizes
- Set your own shortcuts, and see them all on a keyboard map
- Hear KillerShot's messages through the Orca screen reader on Linux
- Get told about new versions, and let the AppImage update itself
- 13 themes, 8 accent colors, Film Grain, and 30 languages

## Install

**Windows 11:** get it from [killershot.net](https://killershot.net), the [Microsoft Store](https://apps.microsoft.com/detail/XP8K4LFXRB8PHX), or a terminal:

```powershell
winget install killershot
```

```powershell
choco install killershot
```

`KillerShot.exe` runs portable or installed, and needs the .NET 10 Desktop Runtime. The Microsoft Store copy brings its own.

**Silent install:** run `KillerShot.exe /silent` as administrator to install for everyone. `KillerShot.exe /uninstall-silent` in the installed folder removes it and keeps your albums. Exit code `0` means done, and `997` means the uninstall finishes once the app has closed, so let your deployment tool accept both.

**Linux:** install it with [KillerSetup](https://killertools.net/setup#linux), or download the .deb, .rpm, AppImage, or .tar.gz from the [latest release](https://github.com/SteveTheKiller/KillerShot/releases/latest). Capturing or recording a single window needs X11.

The [user guide](https://killershot.net/help.html) covers everything else. To build KillerShot or help out, start with [CONTRIBUTING.md](CONTRIBUTING.md).

## License

KillerShot is licensed under the [GPLv3](LICENSE.txt). Here's the [source code of this release](https://github.com/SteveTheKiller/KillerShot/releases/download/v2.0.2/KillerShot-2.0.2-src.zip).
