# KillerShot Changelog

## [2.1.0] - 2027-01-01

KillerShot 2.1.0 has a new look with new icons, speaks Dutch and Thai, and on Linux no longer closes when you pick a collection in the toolbar.

### Fixed
- KillerShot asks about unsaved edits when you sign out or shut down.
- On Linux, picking a collection in the toolbar's list no longer closes KillerShot.
- On Linux, captures that several commands add to the album at the same moment are all kept.
- On Linux, deleting a picture removes the right one when two names differ only in capital letters.
- On Windows, when the graphics driver hangs at the start, KillerShot starts again without the graphics card.
- In 98SE with the toolbar hidden, KillerShot no longer hangs at certain window widths.
- On a Windows screen at 125%, an open picture no longer keeps the processor busy at some window sizes.
- On Linux without a desktop keyring, you can make a new album.
- QR codes with an authenticator sign-in or text encrypted in KillerTools can be read and copied, and a blocked link says why.
- On the command line and in KillerMCP, pause, resume, stop and cancel say when nothing is being recorded. On Windows, a scrolling capture, pause or resume from there no longer brings KillerShot's window into the picture.
- A transparent picture saved as a JPEG is white where it was clear, not black.
- After a start, the password of a locked album can be typed without a click first.
- On Linux, About says when KillerShot was updated while it was open, and how to get to the new version.
- The list of windows you can capture leaves out the hidden windows other programs keep.
- A file name typed with a dot at its end is saved with one dot before its type.
- Color codes, sizes and QR text read in the right order in Arabic, Hebrew, Persian and Urdu.
- A list of files saved as a web page has the window's own background in Decay, Sepulchre and Delirium, not gray.
- In the album's carousel, a picture with a QR code fills its card, and a thumbnail's tooltip closes when the F1 or About card opens over it.
- Long words fit in the color picker and in the toolbar of a narrow window, and on Linux the theme menu's switch says Killer icons, not a whole sentence.
- On Windows, a window that opens maximized shows the Restore button's mark right away.
- Footer text in Chinese, Japanese, Korean, Arabic, Hindi, Thai and similar scripts has its proper size on Windows, and Slovenian names Film Grain correctly.

### Changed
- Shortcuts match the other Killer apps: Ctrl+Q exits and reading a QR code moves to Alt+Shift+Q, Alt+Shift+K opens the theme menu, Alt+Shift+J the language menu and Shift+F12 the release notes, and Ctrl+Shift+I also reads text from an area. A capture key you chose stays yours.
- The icons beside the album come in three sizes, on their right-click card or with Alt+Shift+Plus, Minus and 0. A click in the free space above them opens or closes the sidebar.
- Blood, Greed and Cyanotic are now one theme, Bruised, in eight colors, and Sepulchre, Mourning and Delirium have eight too. Malaise is now Delirium's teal and Ectoplasm its purple. You keep the colors you have until you pick others.
- Each key on the F1 keyboard says in a word or two what it does.
- With a wide sidebar, the Files tabs in the title bar stay there and lean over to their page.
- Right-click cards and menus grow with the app size. The language menu and the list of languages for reading text have up to three columns, so they fit in a low window.
- Buttons, tabs, menus, flags, headings and the columns in Files look cut from paper by hand, corners are square, icons are larger with a silver or white outline, KillerShot's icon and name are one piece with one border, and the window has a thin line around it, in every theme but 98SE. Everything that scrolls fades out where it goes on, instead of having a shadow there.

### Added
- KillerShot speaks Dutch and Thai.
- The edit command, and KillerMCP with it, saves a picture in another format or as a smaller JPEG.
- A new theme, Exposure.

## [2.0.2] - 2026-12-28

KillerShot 2.0.2 blurs or removes the background behind you without a green screen, records a window without the windows covering it, and on Linux saves every setting and sorts and filters files.

### Security
- On Linux, pictures you drag or send from the album to another program no longer go through the shared temp folder, where other accounts on the PC could read them. The ones an earlier version left there are deleted once they're a day old.
- On Linux without a desktop keyring, the album page says that your captures aren't encrypted and has a button to set a password. Only the album manager said so, and recordings were offered "the encrypted library" anyway.
- On Linux, quitting deletes every decrypted copy KillerShot made of your album's pictures and recordings, and only your account can open the folders they're in. They stayed on the disk.

### Fixed
- On Windows, KillerShot no longer crashes when you close Capture Settings or Video Settings with Escape while a tooltip is open.
- On Linux with Wayland, KillerShot still takes clicks and keys after a dialog opens while the mouse is moving. It could stop answering until you ended it.
- The color picker opens in the Ectoplasm, Decay, Sepulchre, Delirium and Malaise themes. It failed with an error there.
- On Windows, KillerShot opens at its old size after you close it while it's minimized or maximized. It opened tiny, or Restore did nothing.
- On Linux, every box and list in Capture Settings and Video Settings saves what you pick. Most of them went back to the old choice when you closed the window.
- On Linux, Files sorts by the column you click and its filter works. Both did nothing. This PC lists your disks, not every mount of the system. Dragging the edge of the Name column, or of the last column shown, makes that column wider instead of a hidden one.
- On Linux, a double-click opens a folder or file in Files and the file picker, and an album in the album list. It did nothing.
- On Linux, the name of the file you select in Files is easy to read in every theme and accent. In the 98SE theme it was black on dark blue.
- Words you select in a text box can be read in every theme. The selection's color hid them in the 98SE theme on Windows and in the dark themes on Linux.
- On Linux, a scene you changed just before quitting is saved, hiding shortcuts in menus lasts after a restart, and starting at sign-in still works after you move the AppImage or its folder and open it once.
- On Linux, TIFF pictures open, scans and faxes included. None of them did. A photo with a wide-gamut color profile opens in its real colors and is saved that way instead of dull.
- Recording a window leaves out whatever covers it, follows the window when you move it, and saves the video when you close it. On Linux this needs X11 and a desktop with a compositor.
- Under X11, a picture of a window leaves out whatever covers it too, has the part past the edge of the screen, and follows the setting for a window's dialogs. A strip of the desktop no longer shows around some windows. A window in a scene is whole in the same way and has the mouse pointer.
- The Capture menu, the F1 shortcuts and the empty library no longer show a key as KillerShot's when another program has it. Under Wayland they show the key your desktop gave KillerShot, and the tray menu shows the Print Screen keys on KDE Plasma.
- In Scenes, a source with nothing to show, such as a screen that's Not found, no longer covers the webcam or anything else in front of it, on the page and in the list of scenes. On Windows, a scene finds its screen again after Windows renumbers your monitors, once you've picked the screen in this version.
- In Scenes, the frame around a source that reaches past the scene no longer lies over the settings beside it, where it could take a click meant for a slider. Its handles wait at the edge of the gray area instead. On Linux, a handle outside the scene couldn't be dragged at all.
- The album shows its pictures when KillerShot opens with the collections folded away. They could stay gray boxes until you clicked one.
- Delete in a scene's menu deletes the scene. It asked, and then did nothing.
- Keep captures in the album manager asks before a new limit deletes captures, and says how many. Save deleted them without a word.
- On Linux, Headline text in a scene has its hand-drawn letters instead of the plain ones, and centered or right-aligned text lines up when it has more than one line. On Windows, Left and Right are no longer swapped for lines of Arabic and Hebrew.
- A screen in a scene, on the camera or in a recording no longer goes dark while you pick what to capture. On Linux it stands still for that moment instead.
- KillerShot no longer keeps running with no window and no tray icon. Without an icon, closing the window quits on Windows as on Linux, and a KillerShot that's out of sight shows its window when the icon goes away or never comes. Closing it also ends the copy that draws the Trash Polka theme's pictures.
- Exit works while you pick what to capture. When the album can't be saved, it asks whether to quit anyway. It did nothing in both cases.
- On Windows, an update as administrator no longer stops when the PC goes offline or a firewall blocks the check for revoked certificates.
- On Windows, uninstalling your account's copy no longer turns off Start with Windows for a copy that stays installed for everyone.
- Print Screen responds faster while KillerShot reads the text in many new pictures for the album's search.
- On Windows, the area that drags the window ends where the title bar does. It ran 8 pixels down into the toolbar and the page, so a click there took hold of the window instead.
- On Linux, a maximized window stays maximized after a capture and when you open it again from the tray icon or the app menu. A tall window keeps its height, and under Wayland the window comes to the front.
- Under Wayland with more than one monitor, a Monitor capture from a key or the tray shows them all, and you click the one you want. It always took the one at the top left.
- On Linux, the Orca screen reader speaks KillerShot's messages, such as a paused recording, names each control as you move to it with the keyboard, and reads a button by its caption instead of its tooltip. The arrow keys walk the language and theme menus from the first press. On Windows too, a capture waiting for review, copied text and the progress of a scrolling capture are announced.
- On Linux, KillerShot tells you in your own language what to install when a recording, a scene or the camera can't start, and what to do when the desktop refuses a capture. On a desktop without notifications, its warnings come in a small window instead of getting lost.
- On Linux, a click on the tray icon stops a running recording, and the icon's tooltip says that one runs. Stop works while the camera waits for your password, and Properties in Files no longer freezes the window.
- On Linux, a password box no longer opens an input method's word list as you type. To use a password with Chinese or other such characters, paste it.
- On Linux, closing App, Capture or Video Settings no longer takes the keyboard from the search box while you type.
- On Linux, the tooltip of a button at the bottom of the screen opens above the pointer. It covered the button and took the click. Under Wayland you can also click a row that a tooltip covers.
- On Linux with Wayland, such as on GNOME, the window has a shadow around it, as on Windows.
- On Linux with X11 and no compositor, menus and dialogs no longer have a white box around them.
- On Linux, a right-click in a text box opens the card with Cut, Copy and Paste. Menu rows such as Resize have their icons, and so do the play mark on a recording and the mark on a picture with a QR code.
- On Linux, a right-click on a collection opens one menu instead of two. In Arabic, Hebrew, Persian and Urdu, menus open at the pointer or beside their button, and a period behind a name or a number no longer jumps to its right.
- On Linux, a notch of the mouse wheel moves lists and pages as far as on Windows, instead of less than half. On Windows, a turn is no longer lost when the row under the pointer has just scrolled out of the list.
- On Windows, the file picker lists your pinned folders and drives as soon as it opens. One slow network drive kept the list empty for 8 seconds and then left most of it out. On Linux, folders bookmarked in KDE are listed too.
- A second click on the theme or language icon, or on the file picker's sort button, closes its menu instead of opening it again. So does a second right-click on the sidebar's icons.
- The keyboard map in the F1 shortcuts lights every key KillerShot uses. It left out those with Shift, Alt+Shift, Ctrl+Alt, and Alt with a number.
- On Windows, closing the F1 shortcuts or About no longer leaves a focus ring over the window when a link in the card had the keyboard.
- No key puts a frame around a whole pane anymore, such as the album, the editor or the list in Files. Buttons, rows and links keep their focus ring.
- The violet shortcut group is lighter in most dark themes, where it was hard to read. The red of delete buttons, errors and a card's X is lighter there too, and darker in Light and 98SE.
- In the 98SE theme, the window's gray border is even on every side. It was missing around the title bar, most of all beside the window buttons. The search's magnifier is white on the blue title bar instead of black, and the window buttons are drawn sharp at every display scale.
- The footer counts the files for as long as Files is open. It could go back to counting captures when KillerShot opened, or after a look at Scenes.
- Every theme's name is translated in all 28 languages, Trash Polka included.
- On Linux, the buttons above a scene fit their words after you make the window wider. The words were cut off.
- On Linux, the row behind the Files tabs keeps the window's color when you change the theme, instead of taking the page's.
- On KDE Plasma, the tray menu's icons stay readable when the desktop switches from dark to light.
- A translation file given with `--lang-file` loads even when it has texts KillerShot no longer uses, and a notice names the ones left out. One such text made it refuse the whole file. On Linux, KillerShot no longer crashes with that option when your account has no file watchers left.
- On Linux, the letters and marks in every window are smoothed in gray, as on Windows. Dialogs, tooltips and the title bar's buttons had colored edges.
- On Windows, the window that installs a portable copy lists what installing does on three lines instead of running it together.

### Changed
- Buttons are easier to tell apart: a dialog's main button is filled with the accent color, one that deletes or discards is red, and the others are a solid gray. Where deleting can't be undone, Enter now answers Cancel.
- On Linux, closing the window keeps KillerShot running in the tray, as on Windows, where the desktop shows tray icons. Turn off Close to system tray in App Settings to quit instead. On a desktop without a tray, closing still quits.
- On Windows and Linux, Files and the file picker show Killer icons for folders, drives and common file types, drawn in pixels in the 98SE theme. A switch in the theme menu brings back your system's own.
- The Light theme's accent colors are highlighter inks. Buttons, switches and selected rows are filled with the ink, headings, the open tab's name and the app's name stand on a marker stroke, and links, icons and small text are dark, so every accent is easy to read. Text boxes and drop-downs are paler than the window around them.
- The app icon is redrawn, a little larger and with a softer shadow. It's sharp in the title bar at 125% and 150% scaling too, and the Linux packages install it in eight sizes, so it's sharp in menus and panels.
- In the 98SE theme, the Files tabs move up into the title bar when the toolbar is hidden, as in the other themes, and the tabs are drawn the Windows 98 way: both top corners are cut, and the open one overlaps its neighbors.
- The title bar, the footer, every dialog, the settings windows and tooltips follow the app size, in every theme. A dialog grows only as far as the screen has room. On Windows, letters are sharp again when you go back to 100%. Thin lines divide the version, Portable and the copyright, and the + for a new Files tab is even at every size.
- In Capture Settings, Video Settings, the album manager and the F1 shortcuts, a scrolled list runs all the way to the edge, and the shadow there lies on its last row from side to side. The scenes, a source's settings and the list in Files fade out where they go on, as in KillerPDF's sidebar.
- Film Grain in the 98SE theme is on every white area, such as the album, the file list and the text boxes. The gray surfaces stay clean.
- In a picture's right-click card, Tools, Arrange, Zoom level and Image open as tiles with icons instead of lists, and so do Collection previews in the sidebar's card. Line width on the toolbar shows a line of each width.
- In Scenes, the keys 1 to 9 switch between scenes, on the number pad too. They're shown in the list of scenes.
- Password boxes look like the other text boxes in every theme.
- Record is a red dot in a ring, in the tray menu and on the toolbars.
- A Files tab fades in when it opens and out when you close it, and the others slide to their new places. The Animations switch turns that off.
- One soft shadow runs around the open Files tab and its page, in the title bar too. It's lighter in the Light theme.
- Under Wayland, Capture Settings no longer offers the mouse pointer, because the desktop leaves it out of a picture. Recordings can still have it.

### Added
- In Scenes, Blur background and Remove background hide the room behind you without a green screen, on a webcam or a picture. KillerShot does it on your own PC, and no picture leaves it.
- A switch in the title bar goes between your album and the virtual camera, and F10 now goes both ways too. It replaces the Scenes icon in the sidebar.
- In Scenes, a film camera's shutter release at the foot of the panel takes a picture of the scene (Space or Ctrl+T) and puts it in your album. The self timer lever beside it counts down 3, 5 or 10 seconds first, so you can be in it yourself. The Pause key takes it from any program, with the count in a small card on your screen, and Capture Settings can change that key.
- In Scenes, a webcam that makes you too bright, or keeps changing, can have a fixed exposure: turn off Automatic exposure and set it yourself. It's there for webcams that allow it, and goes back to automatic when KillerShot closes the webcam.
- In Scenes, text can have any font on your PC, Bold, an outline in your own color and width, and a drop shadow. When a scene's font isn't installed, its text shows in Plain and the panel says so.
- In Scenes, text and the built-in wallpaper have Brightness and Contrast too, like every other source.
- On Windows and Linux, the file picker shows the picture you select beside the list when you open or insert one.
- On Windows and Linux, the sidebar's right-click card has Autohide rail: a collapsed sidebar's icons slide out of the window and come back over the page when the mouse rests at that edge. The card opens anywhere on that strip, not only on the icons.
- App Settings has an Animations switch. With it off, menus, sidebars and dialogs appear at once, whatever Windows or your Linux desktop is set to. With it on, dialogs also fade out as they close, and everything moves at the same speeds as in KillerPDF.
- On Linux, a right-click on the title bar or Alt+Space opens the window menu, where Size and Move also work with the arrow keys, and the mouse's Back and Forward buttons work. Under Wayland, Move needs the mouse.

## [2.0.1] - 2026-12-23

KillerShot 2.0.1 asks about unsaved edits before updating, fixes a freeze on Linux after almost any click, and adds a Linux AppImage and command line.

### Fixed
- Updating from this version on asks about unsaved edits and saves a running recording first, instead of closing KillerShot and losing the edits. About says when the update check fails, and the check still works when your network has used up GitHub's hourly limit.
- On Linux, clicking in the window no longer freezes KillerShot. It also keeps responding when its window hides with a tooltip open under GNOME and Wayland, and when you open the menu of a folder that is on, or links to, a slow or unreachable network share.
- On Linux, an unexpected error no longer closes KillerShot with your unsaved edits. Opening the color picker, choosing 98SE, opening a folder with files that aren't pictures, and the first start after a font is installed no longer crash it.
- On Windows with monitors of different sizes, a maximized window fits the one it is on. On a monitor bigger than the main one it ran past the right edge and hid the minimize, maximize and close buttons.
- On Linux, pictures with marks, redactions or inserted pictures can be saved and copied, and Print and Resize work. The eyedropper works on X11, and on Wayland desktops that have one.
- On Linux, the keyboard shortcuts work, the name in the title bar drags the window and its edges resize it. The window opens where you closed it, and under X11 no longer on a screen you've since unplugged.
- On Linux, Rename, New folder, Cut, Copy, Paste and Delete work in the Files view, and Delete uses the desktop's trash. Dragging files to another disk copies them instead of moving them, and names that differ only in capitals count as two files.
- On Linux under Wayland, recording a display scaled to 150% or 200% gets the area you picked at full size, and stopping from the desktop's own button saves the recording. The recording bar is no longer in the video, so the tray menu has Stop, Pause and Discard.
- On Linux, MP4 recordings show their length and real frame size, and they record without GStreamer's "bad" plugins. When GStreamer can't write one with sound, KillerShot says why instead of freezing.
- On Linux under Wayland, a window in a scene fills its place, the bar with Done and Cancel stays out of scrolling captures, and a recording asks again when you share the wrong screen. Window capture is no longer offered there, because it took the whole screen.
- On Linux, captures reach the clipboard when KillerShot was started in the tray or by a desktop shortcut, and they can open in the programs you pick or in a new email. Make PDF shows when KillerPDF is installed.
- On GNOME, Print Screen works right after you give it to KillerShot, and goes back to GNOME right after you turn that off. Under Wayland, Settings no longer lists a key another program has as KillerShot's.
- On Linux, the language menu lists all 28 languages instead of only English, and menus and messages say file manager and Trash instead of Explorer and Recycle Bin. The slider under the library's carousel moves through the pictures.
- In right-to-left languages, file names keep their beginning, and sizes, dates and shortcuts such as Ctrl+, read in the right order. On Linux, Arabic, Persian, Urdu and Hebrew text no longer goes blank when Segoe UI or Courier New is installed.
- On Windows, a fast spin of the mouse wheel scrolls lists and dialogs the whole way, instead of losing turns while KillerShot is busy.
- In the file picker, long names end in "..." instead of being cut off, pictures are sharp on scaled displays and phone photos are upright. It no longer downloads online-only OneDrive pictures just to show them.
- The 98SE theme shows Chinese text in a Chinese font, and the shortcuts card's title bar no longer covers its buttons. Trash Polka's artwork stays lined up on Windows when a card scrolls, and film grain on Linux has no gaps on displays scaled above 100%.

### Changed
- On Windows, updating from this version on no longer uses PowerShell. If an update fails, the old version reopens and tells you.
- The encrypted album engine is updated to SQLCipher 4.22.0 (SQLite 3.55.0). Existing albums open unchanged.
- On Windows, uninstalling a copy installed just for you removes its empty install folder too.
- The keyboard focus ring is an accent ring with thin black and white edges, and a mouse click hides it. It shows on Linux too.
- Empty checkboxes and option circles are darker, and the shadow in a scrolling list is softer in Light. On Windows, Chinese, Japanese and Korean headings are a little smaller, to match the text around them.

### Added
- A Linux AppImage, KillerShot-x86_64.AppImage, that runs without installing. It updates itself, taking only releases signed with the Killer Tools package key.
- The command line works on Linux as `killershot`, and commands that only use files, settings or the library also run without a desktop, such as over SSH. Under Wayland, commands can't capture a window or use the clipboard.
- On Linux, KillerShot checks for a new release as on Windows. A copy installed from the .deb or .rpm gives the command that updates it, and one unpacked from the .tar.gz opens the release page.
- On Linux, screen readers work under Wayland too. They can go through the captures in the carousel and open one, and read and select the marks on a picture.
- On Linux, right-clicking KillerShot's icon on the dock or taskbar offers Capture, Monitor, All monitors and Record video, even while the app is closed. The AppImage and the .tar.gz have the list once they have been started.
- On Linux, the tray menu has saved regions, repeat and interval captures, Save last, Print last and the captures folder, with an icon on each row.
- Ctrl+Shift+Plus and Ctrl+Shift+Minus make the whole app bigger or smaller, and Ctrl+Shift+0 puts it back to 100%.
- On Linux, KillerShot shows the Black theme while the desktop asks for high contrast, then goes back to your own theme. Alt+drag moves a window from anywhere inside it, and Alt+right-drag sizes it, as on Windows.
- On Linux, the file picker shows the desktop's own file icons and disk names, KillerShot follows the desktop's wheel speed, drag distance and animation settings, and Trash Polka's artwork shows in dialogs and menus.

## [2.0.0] - 2026-12-18

### Fixed
- The library's carousel cards sit on the theme's menu color, so a picture's card and its details no longer blend into the pane behind them in 98SE and other themes.
- In the right-to-left languages, the arrows on submenus, menu tiles, the sidebar, album previews and the toolbar's Back button point the way they go, Alt+Shift+Left and Right move the sidebar to the side you press, the toolbar moves buttons that don't fit into its More menu, and the file dialog resizes from the edge under the pointer.
- Changing the language renames the albums in the sidebar right away, instead of at the next start.
- Window capture skips KillerShell's taskbar and desktop, as it does Windows' own, instead of offering them as windows.
- Under a Windows contrast theme, the delete button in a confirm dialog keeps the contrast theme's colors.
- In the keyboard shortcuts, the Edit heading and the editing keys have their color again instead of black.
- In 98SE, the album manager, App Settings, the toolbar dialog and the name and password prompts have a proper window frame, title and close button, and the list of albums is white.
- The file dialog's icon view shows pictures as thumbnails again, instead of a plain picture icon for every image.

### Changed
- The open library's name and its icon in the title bar are one outlined button that opens the album manager, which is now narrower.
- Pointing at a Files tab that isn't open draws a faded gray line where the open tab's accent line goes.
- In the Black theme, panes are lighter than the window behind them and menus are lighter than the panes, so each one stands out.
- On a right-click menu with five tiles, the last two spread across the card instead of leaving a blank spot, and a menu of one or two tiles is only as wide as they are.

### Added
- The Scenes page (F10) puts your screen, a window, a region, your webcam, pictures and text together in one live picture. Start from a ready-made layout, drag and resize anything in it, give it a border in your color, drop pictures in as a layer or a new scene, and switch scenes with Ctrl+Alt+1 to 9 and a fade, slide or cut. Record scene (Ctrl+R) saves it all as an MP4, scene changes included. Start camera (Ctrl+K) puts the scene in Teams, Zoom and other apps as a webcam called KillerShot.
- KillerShot runs on Linux, under Wayland and X11, with the library, the editor, region, window and screen captures, scrolling capture, MP4 and GIF recording, and Scenes. Print Screen and the other capture keys work directly under X11 and through the desktop's own shortcuts under Wayland, and the scene's camera appears in video calls through v4l2loopback. It installs from a .deb on Ubuntu 22.04, Debian 12 and later, from an .rpm on Fedora and openSUSE Leap 16, or runs from a .tar.gz folder.

## [1.3.1] - 2026-12-10

KillerShot 1.3.1 adds Arabic, Hebrew, Persian and Urdu, with a right-to-left interface, and Hindi and Indonesian.

### Fixed
- A picture the file dialog can't open no longer stays locked, so it can be renamed or deleted right away.
- The file dialog no longer reports a folder as timed out when its listing finished in time.
- Right-click menus open 5px from the pointer, as in the rest of the family, instead of 2px.
- The language menu shows Brazil's flag for Português (Brasil) instead of Portugal's.
- A window snapped to half or a quarter of the screen has square corners and a 1px edge, so it stands out from the window beside it.
- The library's carousels keep each picture's rendered card between frames instead of redrawing every card on every frame, so an idle library window no longer keeps a processor core busy, and Print Screen and scrolling no longer wait behind it.
- At app sizes other than 100%, the Files page's top line is crisp and meets the feet of the tabs on the same row, instead of sitting a row high or blurring across two.
- The collections sidebar scrolls smoothly and stops at its last collection, instead of jumping a card at a time and running on into empty space.
- In the 98SE theme, the title bar meets the window frame with its buttons centered in it and drawn the Windows 98 way, menu names sit level with their check rings, the Files tabs stand on a raised Windows 98 tab page, the Files toolbar has its raised bottom edge, the status bar runs all the way across, and the capture bar's mode dropdown and buttons are tall enough to show their whole text.

### Changed
- The language menu stays open after you pick a language, and a pick that changes the reading direction turns the menu and moves it beside the rail.
- The tray card opens with KillerShot's icon and wordmark, like the rest of the family, instead of a plain title.
- While the toolbar shows, the Files tabs sit in their own row under it instead of at the end of the toolbar row, and the toolbar gets its whole row back. With the toolbar hidden they still move up into the title bar, except under 98SE.

### Added
- Arabic, Hebrew, Persian and Urdu. In these languages the window, menus, dialogs and tooltips read right to left, while captures, the editor canvas, the selection overlay, the print preview and the carousel keep their real orientation, and folder paths and file name patterns stay left to right. The resize grip moves to the bottom-left corner, and the tray menu opens to the left of the pointer.
- Hindi and Indonesian, bringing KillerShot to 28 languages.
- The file dialog lists OneDrive below Pictures, with Explorer's icon, while Explorer shows the account.

## [1.3.0] - 2026-12-01

1.3.0 locks updates to the publisher's own signing key, captures a window together with its open dialogs, and adds an App Settings card and Alt+right-drag resizing.

### Security
- Updates must be signed with the publisher's own signing key, not just a certificate that carries the publisher's name. An elevated update also refuses a downloaded file whose revocation check couldn't reach the certificate authority, instead of accepting it from cache. An all-users install still works without internet, which is how winget tests it, and a tampered or revoked copy is still refused.
- Installs, uninstalls and updates that run as administrator refuse to start while a variable that loads code into .NET (such as `DOTNET_STARTUP_HOOKS`, `DOTNET_ROOT`, `DOTNET_GCPath` or a `COR_PROFILER` setting) is set, and say which one to remove. Startup hooks are turned off entirely, native libraries load only from System32, and the update helper's PowerShell runs with an environment built from Windows instead of the user's.
- A silent install copies the KillerShot that's actually running, read through a handle that blocks changes, instead of whatever file sits at the path it started from. The copy is installed only when it matches byte for byte and is signed with the publisher's key.

### Fixed
- Silent installation works when the installer is first started through an 8.3 short path, as winget can do.
- In Light, text fields have a darker edge, so they stand out from the window.
- A window capture is cut to the window's outline with transparent rounded corners, instead of carrying a margin from the window's invisible resize border or a dialog's shadow.
- A window captured with its dialog open keeps the part of the dialog that hangs past the window's edge, and the window picker's highlight covers it. The dialog is drawn from its own surface, with its rounded corners showing the window behind. The window shortcut pressed on a dialog captures the window it belongs to with the dialog over it, instead of the dialog alone.
- Dialogs sit 8px from the window's sides, under the title bar and above their buttons, instead of up to 24px.
- The keyboard shortcuts card fits its list and keyboard map, instead of stretching to its widest size and leaving them in empty space.
- Enter in the file dialog's list opens a highlighted folder, or accepts the highlighted files like the Open button.
- In the file dialog, F4 or Alt+Down opens the recent locations and the arrow keys walk them. The path box, sort button and file list have screen reader names.
- A tile's flyout opened while another tile's flyout is open stays open, instead of snapping shut.
- Under 98SE, the file dialog's path row sits under the caption band instead of climbing into it, and the theme menu's radio rings sit level with their labels.
- Save and Open in the file dialog turn on as soon as a folder is read, instead of staying grayed out while thousands of files are drawn.
- One mouse wheel notch scrolls 120 pixels at the Windows default in the file dialog's folder tree and the card customize drawer, up from 60 and 40 pixels.
- A tab joins its page without a seam line at app sizes other than 100%.
- With Windows scaling above 100%, such as a 4K monitor at 150%, the Files page's border no longer shows as a line under the active tab.
- A Trash Polka tab keeps its ink after it moves, instead of turning gray.
- The band behind the Files tabs shows the window through it, as in KillerShell, so an inactive tab sits on the window instead of a gray slab. Gradient themes run unbroken behind the tabs, and Trash Polka shows the ink like the toolbar row above it.
- The collections sidebar starts 9px higher, close to the top of the Files tabs, instead of leaving a gap under the toolbar.
- The arrow on a card tile is as bright as its label.
- Under the 98SE Yellow accent, a turned-on card tile shows dark text.
- The file and library names in the title bar draw with ClearType like KillerPDF's file name, on the baseline of "Killer" in the wordmark.
- With the carousel at the bottom, the theme and language menus sit just above it instead of high up the window.
- The close button's red hover stops 1px above the bottom of the title bar, so it no longer touches the page under it.

### Changed
- The window menu (Alt+Space, or a right-click on the title bar) is now a card of two rows of three tiles with Close last. It has a Show toolbar tile, so a hidden toolbar can come back without Alt+M.
- Hiding and showing the toolbar (Alt+M) slides it shut and open, as in KillerPDF.
- The sidebar rail's Strip position button is gone. Right-click the sidebar to put it left or right, or the carousel over a picture to put it at the top or bottom and minimize it, as in KillerPDF and KillerNotes. The side tiles say Left, Right, Top and Bottom with the family's dock icons.
- In Video Settings, each dropdown is as wide as its longest choice and sits beside its label, instead of stretching across a fixed column. The left column is only as wide as its labels, and the card has 16px at its sides.
- Search sits in the title bar as in KillerNotes, with a magnifier, a hint and a match count, instead of a rail button and a flyout. It rests as a magnifier left of the file name and opens when clicked, like KillerPDF's tool search, and Alt+F3 keeps the whole bar showing. Ctrl+F still jumps to it.
- In Capture Settings, the shortcut names take only the width they need, and the shortcut buttons get the rest.
- Right-clicking a collection or folder in the sidebar offers Collection previews (stack, grid, mini or pile) on its own card.
- Right-clicking a text field opens KillerNotes' text card, with Cut, Copy, Paste, Undo, Redo and Select all as tiles, instead of the plain Windows menu.
- F9 hides and shows the collections sidebar, as in KillerPDF. The Files view moves from F9 to F6, so F5 to F8 are the four library views.
- The title bar is 29px, as in KillerPDF, so the wordmark's drips meet the toolbar. The editor pane, the About and settings cards and the What's new notes sit 4px in from the edge instead of 8.
- Confirm dialogs have 16px around their text and buttons instead of 24.
- The Trash Polka Yellow accent is a bright yellow with dark text on selected rows and turned-on tiles, instead of a brownish gold.
- Dialog buttons, card toggles and segment buttons carry less padding at their sides.
- The color picker has the same title bar as the other dialogs, with KillerPDF's color wheel icon and a ColorShot wordmark in the theme's colors.
- The color picker's fields are laid out in even rows, as in KillerPDF. The preview and a larger eyedropper sit side by side, then Hex, R, G and B under small captions, with Replace and Reset as an even pair under the swatches.
- The color picker's hue strip reaches the right edge, and its handle is the theme's slider thumb. The color square sits closer to the title.
- In Blood, Greed and Cyanotic, panes are a shade lighter and their borders brighter, so they stand out from the window background.
- Files tabs take KillerPDF's shape: 165px wide with rounded tops, and the active tab's foot curves out into its page under an accent line. A long folder name fades out and scrolls to its end when you point at the tab.
- The title text's shadow on Light is soft, as in the rest of the family, instead of the dark themes' heavier one.
- The language menu shows a round flag before each language, and a dropdown that opens upward squares the corners where it meets its box.
- Confirmation boxes size to their message, and the file dialog and cards scroll 40px per wheel line, as in the rest of the family.
- The portable copy's PORTABLE link sits in the footer between the version and the copyright, as text instead of a button, and still opens the install dialog.
- The version, PORTABLE and copyright links in the footer brighten under the pointer, without an underline, and dim while clicked. The version opens About from Enter and Space as well as a click, and screen readers announce all three as links they can activate.
- A card flyout of four tiles sits two by two instead of three and a lone one.
- A divider separates every card's header from its tiles, and card dividers and menu separators fade out toward their ends.
- The card for a capture, the picture in the editor or one file shows its thumbnail at the left of the header. A folder or a file without a picture shows its icon there.
- A card header line too long to fit fades out at its end instead of ending in an ellipsis. It scrolls to show the rest once after the card opens, unless Windows' animation effects are off, and again when you point at it, as tab titles do.
- A card tile's caption wraps in full instead of stopping after two lines, and a card widens its tiles when one word, such as a long Russian or German one, is wider than a tile.
- Every button fills with the selection color while pressed, including card segments and toggles, check rows, column headings and the window's caption buttons.
- The horizontal scrollbar floats over scrolling views, as the vertical one does, instead of taking its own strip along the bottom. 98SE keeps its Windows 98 bar row.
- Under 98SE, secondary buttons such as Cancel stand raised like the main button beside them. The main button is Windows 98 gray with black text instead of the accent color, and every button sinks when pressed. Icon-only buttons sit flat like Windows 98 toolbar buttons and raise only under the pointer.
- Under 98SE, the button Enter presses has Windows 98's black frame, and button bevels meet at their inner corners as Windows 98 draws them.
- Under 98SE, the app icon in a dialog's title bar is 19px instead of 16, so it fills the bar.
- Under 98SE, the Files tabs share one Windows 98 bevel with cut top corners, and the selected tab covers its neighbors' facing edges. Theme menu rows have a little more room between them.

### Added
- Capture Settings has a "Capture a window together with the dialogs it has open" box, on by default. Turned off, the window picker picks a dialog or its window on its own, and the window shortcut takes whichever is in front. The command line sets it as `capture.windowDialogs`.
- Swedish and Korean interface languages. Both start as machine translations for native speakers to refine.
- After an update, a What's new card shows that version's changelog once. Its box, also in App Settings, turns it off.
- App Settings opens with Ctrl+, or the new gear at the bottom of the sidebar rail, below Theme. It holds Start with Windows, the startup update check, What's new, close to tray, the Print Screen key, shortcuts in menus and rendering, and About keeps the version, signature and update check. Behavior and Startup sit side by side, and every option lights up under the pointer.
- Capture settings open with Ctrl+Alt+, now, since Ctrl+, opens App Settings. Their rail button shows a camera instead of a gear.
- Alt+right-drag anywhere in a window resizes it from the nearest edge or corner, as on Linux, and the edge stays on the pointer when it crosses onto a monitor with other scaling. Alt+left-drag still moves it.
- The keyboard shortcuts card and the website list Alt+drag and Alt+right-drag.
- The Files tabs move up next to the title, as in KillerScan and KillerNotes: into the title bar while the toolbar is hidden, and onto the right end of the toolbar row while it shows. Tabs in title bar on the window menu (Alt+Space) puts them back in their own row. Under 98SE they keep their own row while the toolbar is hidden.

## [1.2.2] - 2026-11-21

KillerShot 1.2.2 puts the Trash Polka ink behind the album views, takes the gray box off the capture cards, and opens Capture Settings and Video Settings in their own windows.

### Fixed
- In Trash Polka, the album pane behind Shelves, Grid, Timeline and Files carries the ink artwork instead of a flat gray fill.
- Grid and Timeline captures sit straight on the pane in every theme, without a gray box behind each one. A card color you pick still paints the card.
- The capture cards no longer draw a second grain layer over the pane's grain.

### Changed
- Capture Settings and Video Settings open in their own windows. They move anywhere on the desktop instead of getting cut off at the edge of the main window, and the main window stays usable while they are open.

## [1.2.1] - 2026-11-21

KillerShot 1.2.1 runs Scan every capture on command line and KillerMCP captures, lets scripts name a capture by its id, carries Trash Polka into the Files view, adds Make PDF for picked pictures, and lays out the Albums window as tiles.

### Security
- Command line and KillerMCP captures now follow Scan every capture, so found text is boxed before the file, clipboard or album gets the picture. When the scan fails or Windows has no text recognition language, the original is kept and the command says it was not checked.

### Fixed
- Shelves, Grid and Timeline show the edge shadows while more captures lie above or below. The captures also scroll to the pane's edges instead of stopping short of the bottom.
- A window capture of KillerShot keeps its own dialog when one sits over the window, including a dialog opened from another dialog.
- Make PDF shows only for folders that have pictures in them, in the album's folder cards and in the Files view. Network folders always show it, so a slow share never holds up the card.
- Opening KillerShot on the Files view no longer draws the editor's frame around it.
- The `recent` command exports a recording as its clip instead of its poster frame, and says it can't copy one as a picture.
- `recent --note` with empty `--text` clears the note, as the help says, instead of being refused.
- The selected album in the Albums window uses the same solid highlight as every other list, instead of a dim blend of it. The other albums read in the theme's text color instead of black.

### Changed
- Under Trash Polka, the Files pane shows the lighter stretch of the ink behind its rows, the way the editor's card does. The column header wears the toolbar's surface above it.
- Hovering a row or tile in the Files view adds the grain, as menu rows do.
- The Albums window shows its actions as icon tiles in one row under the list and one under the library settings. The Keep captures list is sized to its choices.
- The command line help names the settings scripts follow and the app-only steps they skip. It also says `recent` lists the album only.
- The `record` command follows Copy file to clipboard, the way `capture` follows Copy to clipboard. `--no-clipboard` leaves the clipboard alone.

### Added
- Make PDF shows on the Files view card when every picked item is a picture. The pages follow the order the list shows.
- The `recent` command's actions take `id:<id>` with the id from `--json`. A list position moves when a new capture arrives, but an id always names the same capture.

## [1.2.0] - 2026-11-21

KillerShot 1.2.0 adds the Files view with folder tabs, recordings in the library, auto redact, Make PDF and the Trash Polka theme, fixes updates that could not install, and keeps large libraries responsive.

### Security
- The Print Screen helper is native code and no longer starts the .NET runtime. Another program running as you can no longer use .NET environment variables to load code into its elevated window access.
- Update and uninstall helpers load PowerShell modules only from Windows' own folder, and the elevated update step compiles its code in a folder only administrators can open. Code planted by another program running as you can no longer run inside them as administrator.
- Updates check certificate revocation and the exact release publisher, stream downloads with a size cap and a deadline, and read only the release's own fields, so text quoted in release notes cannot confuse them.
- Setting an album password retires the account key before the album file is swapped, so an album that fails to reopen shows as password protected, never unprotected. The old key is removed once the album opens with its password.

### Fixed
- Updates install again. The updater could not read the release checksum list and refused every release, so KillerShot 1.0.0 to 1.1.1 cannot update themselves and need 1.2.0 downloaded by hand once.
- An all-users installation applies automatic updates again and reopens KillerShot for the signed-in user at normal rights. An update started from an administrator's copy also reopens at normal rights.
- A failed update reopens KillerShot instead of leaving it closed, even when antivirus or a locked-down PowerShell stops the helper. A copy that fails its final check is swapped back for the previous version, and that restore retries busy files.
- A finished update is no longer reported as failed, and one that stalls or cannot close the app says so. The Update button stays off once an update starts, the window no longer freezes during the handoff, and updating no longer removes a relaunch another Killer app scheduled.
- The Microsoft Store copy leaves its updates to the Store. It would otherwise have replaced itself with the GitHub exe, which needs the .NET Desktop Runtime.
- A per-user uninstall finishes when the Print Screen helper is in Program Files and asks once to remove it. A silent uninstall leaves the helper in place and lists the command that removes it.
- Uninstall handles an apostrophe in the install path, retries while a copy is still running, reports the real reason when it fails, and clears leftovers from earlier failed attempts. Install, update and uninstall share one lock, and each one's cleanup follows its install scope.
- An unexpected error no longer closes KillerShot silently. It is written to crash.log in the KillerShot folder under local app data, the tray shows a warning, and the app keeps running when it can.
- With a history limit set, the one-time import of the old Recent folder no longer deletes screenshots older than the limit.
- Ctrl+S on a PNG missing its end chunk saves a copy instead of crashing and losing the edits. An MP4 with sound that fails while saving reports the error instead of crashing.
- Deleting the open capture from the editor closes it, and a capture deleted elsewhere while open can still be saved as a file. The editor used to keep failing to save and refuse to open another picture.
- A damaged album says why it cannot open instead of calling the password wrong, and an album from a newer KillerShot is refused with a translated message to update. A failed rename or an interrupted password change leaves the album as it was, with no leftover copy.
- Damaged settings fall back one value at a time and are backed up once, and one damaged saved region no longer erases the others. Unsaved changes survive later saves, a settings file another program holds for a moment no longer leaves KillerShot on empty settings, and a failed save never overwrites a newer value.
- The shortcut recorder refuses chords Windows owns, such as Alt+F4 and Win key chords. Alt+F4 could be recorded as a capture shortcut and then stopped closing windows in every app.
- Global shortcuts come back when a shortcut recorder is left listening and the window hides to the tray, loses focus or closes its settings.
- Print Screen shows the frozen screen sooner, without waiting for the capture bar. On three monitors the first press went from about 615 ms to 340 ms.
- A frozen desktop capture always gets finished pixels, never a frame GDI is still drawing.
- Recorded sound stays in sync after the microphone or system audio stalls briefly, and a recording stops cleanly when the monitor resolution changes. The recording frame and its bar stay on the recorded area on a second monitor with a different display scale.
- Scrolling capture keeps its place when the region includes the window's scroll bar, and unavailable scrolling-capture keys show a warning. Holding Alt while clicking during a region capture no longer drags the dimmed screen off its monitor.
- Large libraries stay responsive. Collection strips, searches, thumbnails, image decoding and failed recognition jobs no longer hold up the UI thread or other library work, importing a large album no longer stalls the library, and shelf scrolling works normally.
- The command line and KillerMCP work while another KillerShot of the same version with a different SQLCipher engine is running. Every command used to fail.
- `killershot print` prints only the picture it was given, and a picture that fails to open no longer blocks later open requests. A command that times out is withdrawn, so a script that retries it does not get it done twice.
- `killershot edit --out` takes a folder, and the command line refuses an option given as another option's value, an oversized region or an unwritable file type as usage errors. `killershot qr` refuses picture files over 400 MB and has a work limit.
- `killershot regions` prints plain minus signs, recognition languages match in any case, and `capture --editor --no-save` reports success with a warning when only the clipboard got the capture. The headless `--selftest` accepts a hexadecimal `--window` handle.
- Linked folders refresh from file changes, recover from missed events and back off on unavailable network paths. A file saved through a temporary copy no longer vanishes from the list, and deleting a picture that is already gone says so.
- The file picker loads icons and previews in the background, no longer stalls on a disconnected network folder, and reopens on any monitor. It refuses relative or malformed typed paths, filters on a pattern like *.log, and accepts a full typed path even when the shown folder failed to list.
- Capture and recording file names use the Gregorian year on Thai, Arabic and Persian region settings instead of years like 2569. A recording's Save as strips characters a file name cannot carry from the window title.
- Canceling the discard prompt keeps a capture's review bar and Ctrl+Enter, and Escape while dragging a Read a region area cancels the drag instead of cropping. Deleting a capture while its marks save, or changing recognition languages mid-read, no longer causes errors or stale text.
- The theme and language menus line their labels up with their marks, keep 8px between rows and the card edge, and fit inside a short window instead of running past its bottom.
- Dialog title bars match the rest of the dialog in every theme except 98SE, Mourning highlights selections in its original peach again, and 98SE close buttons draw the Windows 98 pixel X.
- The sidebar's right-click card always opens, and About, the shortcuts sheet or a settings panel reopened while fading out stays open. The album manager and toolbar customizer repaint when a contrast theme changes, and Escape closes an open drop-down first.
- The keyboard map shows both actions on keys like Ctrl+M, Del and F2, and the version number no longer runs into the corner grip in a narrow portable window.
- More of the interface follows the app language and has screen reader names, including the color picker, settings fields, the keyboard map, scrollbars and the Magenta accent. Touch presses no longer crash dialogs, and focus cues and error warnings use the theme's colors.

### Changed
- The album has four views: Shelves, Grid, Timeline and Files. The large single carousel is gone, the footer keeps only the view buttons, and with one collection picked Shelves shows a carousel per day.
- Right-click menus, the tray menu and the toolbar menus are family tile cards, most used first, with actions that don't apply dimmed in place. The pencil on the tray, Capture, picture, capture and file cards lets you reorder or hide tiles.
- A capture taken while the window is open goes to the album and folder without replacing what's on screen, unless Open editor after capture is on.
- Albums keep a write-ahead log, so deleting, noting or recognizing captures no longer fails with "database is locked" during long album work. An album folder on a network share is refused, because the log does not work over a network.
- Updated the encrypted album engine to SQLCipher 4.20.0 (SQLite 3.54.1) and SQLite bindings to 11.0.0. Existing albums open unchanged.
- Text fields match the height of the dropdowns beside them, and menus and cards use the full text color with an even 8 px edge. The footer copyright ends 8 px before the corner grip, as in every Killer app.

### Added
- Files (F9) browses folders in list, icons and details views, with file commands, rename, clipboard, drag and drop and thumbnails. Images open in the editor, and Ctrl+wheel steps through the view sizes the way KillerShell zooms.
- Files opens folders in tabs like KillerShell's, kept across restarts, and a linked folder can open as a Files tab. The location row stars folders (Ctrl+D), lists the last 15 folders (Alt+R), exports the listing as CSV or HTML, and docks a details pane (Alt+P).
- Screen recordings show up in the library. After your first one, KillerShot asks once whether to keep them as plain video files or move them into the encrypted album, where they play from a temporary copy deleted when the album closes.
- Auto redact, beside Redact, finds email addresses, card numbers, phone numbers, US Social Security numbers, IP addresses, keys and passwords and covers each with a box you can remove before saving. It can also scan every new capture before it is saved, copied or added to the album.
- Make PDF turns a folder's or a collection's pictures into one new KillerPDF document from its right-click card. It appears only when KillerPDF is installed.
- Trash Polka, a new theme under 98SE, is black with a tattoo-style ink background in your accent color, Blood red by default. The ink is prepared in the background, so the first switch takes under a second at 4K.
- Dragging a capture onto a collection in the sidebar, the library or the toolbar picker moves it there, the same as Move to (Ctrl+M). Dropping it on Unfiled takes it out of its collection.
- Back, first on the toolbar, and Alt+Left return from an open picture to the library. The mouse's back and forward buttons step through the editor, library and Files history.
- Capture remembers the last Region, Window, Monitor or All Monitors choice, even when the selector is canceled.
- The save and folder pickers have a New folder button (Ctrl+Shift+N).

## [1.1.1] - 2026-10-28

KillerShot 1.1.1 catches Print Screen in apps run as administrator and fixes problems found after 1.1.0.

### Added

- "Use KillerShot for the Print Screen key" now works in apps run as administrator too, such as an admin PowerShell window or Registry Editor. Windows hides those keys from ordinary programs, so KillerShot adds a small helper in Program Files that Windows allows to see them. An all-users install includes it; for any other copy, turning the switch on offers to install it with one Windows permission prompt. The helper stops whenever KillerShot closes, so Print Screen goes back to Snipping Tool as before.

### Fixed

- With the sidebar on the right, the theme and language menus open in the bottom-right corner beside the rail, instead of across the window in the bottom-left corner.
- The theme menu's accent colors are drawn whole instead of cut off on the right, and they sit right beside the theme names.
- With "Use KillerShot for the Print Screen key" on, the tray menu shows the Print Screen shortcuts again.
- Alt+Print Screen no longer leaves the captured window's menu bar selected, and a Windows key shortcut on Print Screen no longer opens Start.
- The Print Screen key keeps working after KillerShot is busy for a while. Windows could quietly take the key back if KillerShot's window was slow to respond, until KillerShot was restarted.

### Changed

- Clicking the tray icon opens KillerShot instead of starting a region capture. Print Screen and the tray menu still capture, and a click still stops a recording.
- The footer shows the picture's size with its unit, for example "1920 x 1080 px".

## [1.1.0] - 2026-10-27

KillerShot 1.1.0 is a much smaller download and fixes problems found after the first release.

### Fixed

- Updates keep working after the publisher's code signing certificate is renewed. A release must still carry a valid signature naming the same publisher, but no longer the exact certificate of the installed copy.
- Exit from the tray icon closes the window the normal way, so the prompt for unsaved edits can still cancel it.
- In High Contrast, hovered menu items use the system highlight colors.
- Dragging the carousel quickly through a large folder no longer leaves the pictures it lands on blank. Thumbnails load for the pictures in view first, and ones skipped along the way load when you come back to them.
- A large linked folder fills in as it is scanned instead of showing only a loading spinner until the last file is read.
- Window mode can pick KillerShot's own editor window, so KillerShot can take a picture of itself. Its capture overlays and bar stay out of the picker.
- A right-click menu opens right against the pointer. A tall menu no longer starts about 30 pixels above the click and runs far up the screen, and the tray icon's menu opens from the pointer upward, out of the notification area, as in every Killer app.
- Delete works on pictures in folder collections. It asks first and sends the file to the Recycle Bin, so a mistake can be undone there. In a folder with no Recycle Bin, such as a network share or a USB drive, it says the file is deleted for good before asking.
- A folder that cannot be added as a collection reports the reason in the status line instead of an unstyled message box.
- In a maximized window, each carousel in Multiple carousels reaches both ends of the window when it has enough pictures, instead of filling a column in the middle.
- Dragging the carousel slider moves the carousel as fast as the pointer. A long jump lands at once and glides only the last few pictures, instead of slowly turning past every picture on the way.

### Changed

- The download is about 7 MB instead of 33 MB. Window and screen capture, recording and text recognition now call Windows directly instead of shipping the 25 MB Windows SDK projection.
- Dates and numbers keep the Windows region format whatever the interface language, as in the other Killer apps.
- The album manager opens as its own window in the family dialog frame, with a title bar, a close button and a draggable caption, like the database windows in KillerNotes and Killendar, instead of a dropdown that closed on any outside click. Its album list is the family database list, with the same recessed pane and row selection.
- Right-click menus belong to where you click. The sidebar's menu holds the collection, its previews and which side the sidebar is on; the carousel's menu holds where the carousel sits and its info cards; the album area's menu holds the views. The position options read "Sidebar on the left" and "Carousel at the top" instead of "Dock on the left", and "Reverse icon order" is gone.
- The capture bar is title-bar height, with its buttons and mode list all the same height, instead of buttons that made it taller.
- In About, rendering is a dropdown beside its label instead of three radio rows, and the options sit in two columns of even length. The Print Screen option explains itself in its tooltip, with a note under it only when Windows has taken the key back.
- The mouse wheel steps the carousels the other way: wheel up moves forward and wheel down moves back.
- The footer is a plain status line, as in KillerNotes, Killendar and KillerPDF, without the green light or a standing "Ready".
- Menus show only what can be done right now, instead of greyed-out rows, and a menu with nothing to offer does not open.
- The sidebar slides closed, open and to its other side instead of jumping.
- With Close to system tray on, closing the window hides it and keeps everything in it, so Open from the tray shows it again at once instead of rebuilding it. The tray icon's menu leaves out what cannot be done right now.
- The sidebar's right-click menu no longer offers Library, which opened the album manager a second way and could leave the window not responding. The album manager opens from its button in the title bar.

### Added

- Minimize collections, in the sidebar's right-click menu, shows each collection as one line with its name and count, so many more fit in the sidebar. The preview style comes back when it is turned off.
- The picture's right-click menu in the editor has Delete for an album or folder capture.
- "Use KillerShot for the Print Screen key", in About and as a tick item in the tray icon's menu, gives Print Screen to KillerShot instead of Snipping Tool while KillerShot is running. Closing KillerShot gives the key straight back to Snipping Tool, and Windows' own setting is never changed. Win+Shift+S stays with Snipping Tool.

## [1.0.0] - 2026-10-27

KillerShot combines screenshot and screen recording tools with an encrypted capture album, image editing and local QR reading.

### Data protection and recovery

- Self-update checks the downloaded and staged copies for the publisher's signature inside the helper, keeps every parent folder pinned while it publishes, refuses redirected paths and malformed requests, and offers only stable releases.
- Unreadable album edits open the flattened image safely and preserve recovery data. QR and text recognition follow edits and reject obsolete results; album actions stay bound to their original album.
- Redactions keep hidden pixels covered when resizing inserted pictures, including transparent and fractional layers.
- Albums recover after interrupted password changes or removal, preserving captures and recovery copies when cleanup fails. Failed setup keeps the album closed until the problem is corrected. (#1) (#4)
- Captures waiting in memory remain visible after a failed album write, save on retry and warn before exit. (#2) Waiting captures are capped at 1 GiB; past that, new captures still copy and save but skip the album with a warning, and nothing already waiting is lost.
- Failed album edits stay open for retry or recovery through Save As, and delayed edits cannot cross into another album. Exit and installation restart recheck work changed while saving, including text still being typed.
- Installation and removal serialize changes, preserve newer installations, and restore the previous image, shortcuts and registration when setup fails.
- Unsaved edits require confirmation before another image opens or the app exits, with Save, Discard and Cancel choices. Save As and image-edit dialogs reject a replaced image, and editor output controls are disabled while the album is visible. Retention changes apply only after Save.
- Saving animated PNG, GIF, TIFF, BMP or mismatched image files offers a separate static PNG or JPEG export to preserve the original. Image edits retain transparency, and reopened files show their latest contents.
- Concurrent album edits, search recovery, settings writes and output-file collisions are handled safely. Failed retention preserves search results, missing search entries repair on reopen, and capture IDs remain unique after deletion. OCR failures stay with their own album.
- QR and image-text links are checked locally for hidden destinations, disguised downloads and invisible address characters. Checks do not visit destinations or submit links to a third party. Links never open automatically, and warnings explain each finding.
- Updated the encrypted album engine to SQLCipher 4.19.0 and SQLite bindings to 10.0.13 for upstream security and reliability fixes.

### Capture and recording

- MP4 recordings hold the final frame through Stop, including sparse captures and stopping while paused.
- Print Screen captures a region, Alt+Print Screen the active window, Ctrl+Print Screen the monitor under the pointer, and Shift+Print Screen every monitor. These global shortcuts are configurable, and capture preserves open menus.
- Window capture includes covered areas through Windows Graphics Capture and warns when only visible desktop pixels are available. (#5)
- A movable capture bar selects Photo or Video, capture mode and output folder. Regions capture on release; Escape or right-click cancels without output. Options include capture delay, mouse pointer and camera sound.
- Scrolling capture stitches a long page or a wide one while you scroll it yourself: pick the region, scroll with the wheel, bar or keys, and press Enter. Sticky headers and footers are kept once, nothing is sent to the scrolled program, and a jump too far to follow keeps what matched. Output stays opaque regardless of unused screen-pixel bytes. Failed captures release their windows, shortcuts and capture resources.
- Repeat last region (Ctrl+Alt+Print Screen) captures the same area again without selecting, and asks for a new selection when the monitors changed. Saved regions keep a named place or a fixed size around the pointer, and interval capture takes the last region every few seconds to the album and folder until stopped. The command line adds --repeat, --preset and --interval with --count.
- After-capture choices include copying to the clipboard, saving to a folder, asking where to save and opening the editor, plus copying the saved file's path, opening the capture in up to three chosen programs and starting an email with it attached. Review before copying or saving (off by default) holds each capture in the editor until Copy and save (Ctrl+Enter), so redactions are in place before anything leaves KillerShot. Set a filename pattern, PNG or JPEG format, JPEG quality and notifications. Clipboard captures include both PNG and a standard bitmap.
- Record a region, window or monitor to MP4 with system sound, microphone or both, or to animated GIF. Frame rate and quality are configurable; multichannel audio keeps center and surround content in stereo.
- Start recording with Ctrl+R or the global Ctrl+Shift+Print Screen shortcut. A countdown, capture frame and Pause, Resume, Stop and Discard controls stay out of the recording, with keyboard and tray access while the editor stays hidden. Stop during countdown cancels startup.
- Stop and app exit wait for the recording to finish saving. Capture, encoder or audio device errors stop the recording right away and retain recoverable video; GIFs preserve long static intervals and play at their recorded speed at every frame rate.
- Missing recording frames reuse buffers, recover from brief interruptions and stop with an error when capture does not recover.

### Albums and collections

- Shelves open on their middle picture, so each carousel fills the band from edge to edge.
- The photo strip's carousel keeps every picture's top in view when a wide, short capture is in front.

- Captures are stored in an encrypted SQLCipher album with AES-256 encryption, opened through the Windows account or an optional password. Create, open, rename and switch albums from the title bar; each keeps its own retention and QR settings. External albums open as managed copies.
- Copy text (Ctrl+Shift+C) reads the text in a picture on this computer, copies it with its line breaks and shows it in a card to select from; Read a region reads a selected area. Crop and text regions support Enter to start or apply, arrows to move, Ctrl+arrows to resize, Shift for larger steps and Escape to cancel, with spoken selection details. Choose the recognition language there, and read the album's text again from album settings after adding a language.
- Search window titles, program names, notes and recognized image text. Organize captures into collections, add notes and limit history by count or age. Existing Recent captures import on first start.
- Browse albums as shelves of carousels, one large carousel, a grid or a timeline, grouped by date or collection. Ctrl+L shows the album over an open image.
- Add local or network folders as saved collections, including subfolders, while keeping images in their original locations. Background scans refresh changed images, retry unavailable folders and locked files, and retain accessible images with an availability warning.
- The Windows Screenshots folder appears as a live collection with Open, Copy, Show in File Explorer and Add to the library actions. It can be hidden in album settings and stays under its own heading when grouped by collection. (#6)
- The collection sidebar docks left or right and the photo carousel above or below the picture, each with its own sizing and collapse controls. Over the album's large carousel and shelves views the editor's photo carousel steps aside, so pictures never appear in two carousels at once. Collection filters apply to the album and editor carousel; preview styles include compact photo piles.

### Editing and output

- Marks on album captures stay editable: the encrypted album keeps them beside the untouched original, reopening brings them back, and copying, printing, saving or dragging from the album always gives the flattened result. Select several marks with Ctrl+click or Ctrl+A to move, duplicate (Ctrl+D), reorder (Ctrl+] and Ctrl+[) or delete them together; resize from the selection's grip and edit placed text or callouts with F2 or a double-click.
- Annotate with pen, highlighter, arrows, lines, outlined or filled shapes, text, numbered steps, speech-bubble callouts and opaque redaction that replaces every pixel it touches, at any zoom and after moves or crops. Without a mouse, Enter places the current tool's mark, Tab moves between marks, arrows move and Ctrl+arrows resize them, and screen readers can name, select, move and resize each mark. Crop, rotate, flip, resize, add a margin or trim a plain border from the Image menu or its keys (Ctrl+H and Ctrl+G rotate, Ctrl+Shift+H and Ctrl+Shift+G flip, Ctrl+I resizes, Ctrl+M adds a margin, Ctrl+T trims, Ctrl+Shift+O inserts a picture), with marks following the picture. Select and move annotations, undo and redo, and use Fit or 100% zoom. Exports keep the capture's exact pixel size.
- Print from the editor, album or tray through a themed preview with printer, paper, orientation, scale, color and copies controls. The preview fits smaller and scaled work areas. Over the album, Ctrl+C and Ctrl+P use the capture in focus, and the tray's Save Last keeps the capture it opened with.
- Ctrl+V pastes a copied picture onto the open capture as an object you can move, resize and keep in the album; Ctrl+Shift+V opens it as a new picture, and Insert picture from file places one from disk. Pasting keeps PNG transparency and never watches the clipboard.
- Opened and dropped images appear upright using their camera orientation, convert embedded color profiles to sRGB, and are refused with a clear message above 100 megapixels instead of exhausting memory.
- Album images and inserted pictures use the same size checks before decoding, with a smaller limit for thumbnails.
- Drag images into the album or editor and full-size PNG copies into other apps. Abandoned temporary exports expire after 24 hours while active sessions and locked files remain intact.

### QR reading

- Read QR codes locally from images or a selected region, even with background scanning off. Optional background scanning covers new captures and the existing album and is off by default. Decoded text stays encrypted and searchable, with a QR marker on album cards.
- Code outlines and result cards offer Copy, Open with warning confirmation, and Copy password for Wi-Fi codes. Image-text web links use the same result cards and local checks.

### Command line and integration

- The `killershot` command captures regions, rectangles, windows or monitors; records timed MP4 or GIF video; lists, searches, copies, exports and opens album captures; and reports monitors, windows and settings. JSON output and exit codes support scripts and KillerMCP.
- Repeated command-line captures accept spaced, inline and mixed-case interval options without recursive crashes.
- More keys: Ctrl+Q reads a QR code and Ctrl+Shift+Q turns QR reading on or off, Ctrl+, opens capture settings and Ctrl+Shift+, video settings, Ctrl+Shift+L the library settings, Alt+Shift+T the theme and Alt+Shift+L the language menu, and Ctrl+Delete discards a capture under review. Over the album, Ctrl+Shift+S saves the focused capture elsewhere, Ctrl+M moves it to a collection, F2 edits its note and Ctrl+E shows a Screenshots-folder file in Explorer; Ctrl+Shift+N starts a new collection.
- `killershot edit` trims, rotates, flips, resizes or frames a picture file with the editor's own commands and saves the result beside the original unless `--out` names a file.
- `killershot text` reads the text in a picture file or a selected region on this computer and can copy it; `text --languages` lists the recognition languages. `killershot recent --delete <n> --yes` removes a capture from the album, and `killershot settings --set name=value` changes any capture, recording or text recognition setting it lists. `killershot collections` lists, creates, renames and deletes collections, and `recent --move` and `recent --note` file a capture or set its note. `killershot recording pause|resume|stop|cancel` controls the running app's recording, and `killershot print` opens a picture in its print preview.
- Ctrl+Shift+P starts a scrolling capture, Ctrl+Shift+T reads the text in a dragged part of the open picture, Alt+1 to Alt+9 capture the saved regions in menu order, and Ctrl+Shift+X exits. On the command line, `killershot scroll` starts a scrolling capture, `killershot paste` saves the clipboard's picture with `--out` or opens it in the app, `killershot regions` lists and removes saved regions, `text <image> --rect` reads part of a picture, and `killershot exit` closes the app.
- `killershot qr` reads QR codes with JSON output and link warnings. `killershot --help` lists commands; `--cli` and `KillerShot.Cli.exe` remain supported, and portable copies run from their folder or full path.
- `KillerShot.exe --open` hands images to a running instance. Concurrent requests queue in order, confirm delivery and retain the correct album. Command-line captures refresh the open album, report failed saves and password limits, and cancel when selection closes. Completed recordings survive audio errors and report a warning.

### Desktop, accessibility and localization

- The print preview caption switches between the wordmark and the plain title when the theme changes while it is open, and its wordmark takes the main title bar's spacing so its brush strokes have room. The file picker's recent locations and places lists are named for screen readers.
- File dialogs cancel stale loads, bound large listings and identify incomplete results without blocking the interface.
- Black table headers match the content surface, and softer grain keeps dark surfaces from looking gray.
- About groups settings in two columns and can hide shortcut hints in menus and tooltips without disabling keyboard shortcuts. Hover tooltips clear large pointers while preserving custom placement.
- Every album view keeps the themed content pane, with subtly shaded screenshot cards and restrained photo shadows in carousels.
- Portable stays clear of footer controls and long image readouts in narrow windows.
- In 98SE, menu hover fill follows the selected accent.
- Light is shades of gray with nothing white: the background, sidebar and footer are the darkest gray (#cccccc), menus and bars a step lighter, then panes, then fields.
- Theme changes cross-fade the whole window, app size runs from 70% to 250% with an "App size" readout, and confirmation prompts use the family dialog frame with the 98SE bevel and a translated Cancel.

- The compact toolbar groups capture, recording, editing and output actions, with configurable icons, labels, order and overflow. Alt+M replaces it with a title-bar menu. Context menus provide image, collection and workspace actions.
- Carousels coast and settle after dragging, stop on a new click and open the selected image after motion ends. Photo information and depth are adjustable.
- Screen readers receive control and file names, and can invoke collection headers to manage them. Keyboard users get visible focus, arrow-key navigation in option groups, scrollable menus, and focus that enters and returns from settings, About and shortcut cards.
- The capture bar supports Tab and Shift+Tab navigation. F2, arrow keys and Enter select regions, windows and monitors for screenshots and recording without a mouse, and regions for QR reading. (#3)
- Windows fit the current monitor's work area on small or scaled displays, and the capture bar stays centered across monitors with different scaling. File picking and collection browsing remain responsive during background loading.
- Thirteen family themes, accent colors, Film Grain and Windows contrast themes cover the interface. File pickers use content colors and app icons; 98SE dialogs have full bevels and compact fields that keep long paths clear of the file dialog's recent-locations arrow and search text clear of its magnifier. Buttons and menus use the theme's interface face, radio and check marks center on their labels, and dialog and card titles take the accent color. On gradient themes, the edges of the About, settings, Keyboard Shortcuts and capture bar cards and the shortcut list's top rule follow the gradient. Text contrast, themed menus and photo cards, square 98SE controls with a white, sunken main pane and Windows 11 snap layouts follow the family style.
- Twenty languages, including Slovenian, cover the app and help, with live language changes updating the sidebars and footer. F1 opens the shortcut list and keyboard map; F12 opens About.
- Optional Start with Windows and Close to system tray settings control background use. The tray reports Print Screen conflicts and links to the relevant Windows setting; About offers hardware or software rendering.
- One signed KillerShot.exe runs portable or installs itself. The PORTABLE badge in the footer installs it for you or for everyone, with an optional desktop shortcut, after the same checks as Exit for unsaved edits, recordings and waiting captures. `KillerShot.exe /silent` installs machine-wide with admin rights or for the current user without, Add/Remove Programs and `/uninstall-silent` remove it, and only validly signed builds install. Albums, captures and settings stay after uninstall. A failed uninstall step leaves an uninstall entry that still works, and an all-users uninstall waits for its confirmation and clears its helper and empty program folder at the next restart.
- About checks for a newer release, on startup unless that is turned off, and installs it in one click. The download must match the release checksum, carry a valid signature from the same certificate as the running copy and be a newer KillerShot version before it replaces the running copy, which then reopens.

### Help and website

- The website, Help, Technical and About pages explain the encrypted screenshot album and its protection limits. The website and MCP guide include Slovenian, and navigation labels follow the selected language.
- Website guides and dialogs support keyboard access and adjust to resizing and font changes. Album help points to the current settings location. The website's theme menu can turn Film Grain off (Alt+Shift+G).

### Look and family

- Menus and submenus taller than the screen scroll, so a long collection list reaches its last entry.
- The footer shows the capture count and the family status light beside the status line: green when things are fine, amber while a crop or text region waits on you, red when something failed. The collection dropdown lives in the toolbar only.
- Dialogs, the color picker and print preview are edged in the app border color and follow theme changes.
- Wordmarks and headings are raised with a subtle bevel in their own color, and wordmarks carry a drop shadow. The Dark theme's red accent is the brand red.
- Theme menu hover rows reach the right edge with the same inset as the left.
- Hovered menu and list items show their text in the theme accent, lightened or darkened only as far as needed to stay readable on the hover fill.
- KillerShot shares the family's theme engine, control styles and palettes with KillerShell, KillerScan and the KillerUI template, so its colors, grain and geometry match the rest of the family: outline buttons with an accent outline, title bar buttons that hover in the accent, a gray close button until hovered, family combo boxes, the family 1px window edge and wordmark emboss, and 98SE caption buttons, tabs and scroll bars. Hold Alt and drag anywhere in a window to move it.
- The window caption menu, language menu and control styles come from the KillerUI template.
- The theme and language menus open in the content pane's lower corner beside the sidebar, as in the rest of the family.
- The file picker is the family picker shared with the other Killer apps, with an image preview and shell icons in the icon view. Accept stays off while a folder loads or an accept is running, and a mistyped folder returns to the last folder that worked.
- The footer's Install button runs on the shared KillerUI template code, with exit checks, an all-users choice and a deferred restart.
