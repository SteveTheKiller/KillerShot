using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;   // the keycap hover lift
using System.Windows.Shapes;            // the accent bar under each bound key
using KillerShot.Services;
using Shortcut = KillerShot.Services.Shortcut;

// ============================================================
// The keyboard shortcuts overlay: F1, with a LIST view and a MAP view the user toggles between.
//
// ONE binding table drives both views and nothing else restates it. KillerPDF - where this
// pattern comes from - keeps its table twice, once in ShortcutsOverlay.cs for the list and again
// in KeyboardMapOverlay.cs for the map, and the two can drift. KillerShot has ~30 bindings, so a
// single table is easy and the drift is designed out instead of managed.
//
// This is a MainWindow partial in Shell/ rather than a Features/ controller on purpose: it reads
// no store, owns no state worth testing headlessly, and every method here needs the window's own
// named elements. It sits beside Shortcuts.cs, which owns the key handling it documents.
// ============================================================
namespace KillerShot.Shell
{
    public partial class MainWindow
    {
        /// <summary>What a binding belongs to. Drives the color of the bar under a key on the
        /// map and the group it lands in on the list. The names match the KsCat theme brushes:
        /// View is zoom, Nav is the tools, Edit is editing, File is files and capture. Every name
        /// here needs its brush in every theme, or the group is drawn in black.</summary>
        private enum KsCat { View, Nav, Edit, File, Help }
        private enum KsLayer { Base, Ctrl, CtrlShift, Shift, Alt, AltShift, CtrlAlt }

        /// <summary>
        /// One binding. <paramref name="Caps"/> are the map key ids it should light (the ids in
        /// KbRows), so a single action can own several keys - M and 1 are both Month view.
        /// LabelKey is a Str_* resource key so the overlay follows the active locale.
        /// </summary>
        private readonly struct KsBinding(string keys, string labelKey, MainWindow.KsCat cat, bool ctrl, params string[] caps)
        {
            public readonly string Keys = keys;        // how it reads on the list, e.g. "M or 1"
            public readonly string LabelKey = labelKey;    // Str_* resource key
            public readonly KsCat Cat = cat;
            public KsLayer Layer => Keys.StartsWith("Ctrl+Shift+") ? KsLayer.CtrlShift
                : Keys.StartsWith("Ctrl+Alt+") ? KsLayer.CtrlAlt : Keys.StartsWith("Alt+Shift+") ? KsLayer.AltShift
                : Keys.StartsWith("Alt+") ? KsLayer.Alt : Keys.StartsWith("Shift+") ? KsLayer.Shift
                : ctrl ? KsLayer.Ctrl : KsLayer.Base;
            public readonly string[] Caps = caps;      // map key ids to light
        }

        // ---- THE table. Mirrors Shell/Shortcuts.cs; if a key changes there, change it here and
        //      in shot-landing/help.html, which lists the same set. The global capture
        //      shortcuts are read from the settings, because the user can change them. ----
        private static readonly KsBinding[] KsFixed =
        [
            new("Ctrl+0",   "Str_KS_Fit",        KsCat.View, true,  "D0"),
            new("Ctrl+1",   "Str_KS_ActualSize", KsCat.View, true,  "D1"),
            new("Ctrl+=",   "Str_KS_ZoomIn",     KsCat.View, true,  "Equals"),
            new("Ctrl+-",   "Str_KS_ZoomOut",    KsCat.View, true,  "Minus"),
            new("Ctrl+Shift+Plus / Minus / 0", "Str_KS_AppSize", KsCat.View, true, "Equals", "Minus", "D0"),
            new(RailSizes.Keys, "Str_KS_RailSize", KsCat.View, false, "Equals", "Minus", "D0"),
            new("Ctrl+Shift+1-6","Str_KS_ToolbarStyle", KsCat.View, true, "D1", "D2", "D3", "D4", "D5", "D6"),
            new("Alt+M",    "Str_Toolbar_Hide",  KsCat.View, false, "M"),
            new("Alt+Shift+G", "Str_Theme_FilmGrain", KsCat.View, false, "G"),
            new("Alt+Shift+Arrows", "Str_KS_DockStrip", KsCat.View, false, "Left", "Up", "Right", "Down"),
            // Controls/AltDrag.cs: every window, mouse gestures, so no keycap to light.
            new("Alt+drag", "Str_KS_MoveWindow", KsCat.View, false),
            new("Alt+right-drag", "Str_KS_ResizeWindow", KsCat.View, false),
            new("F5",       "Str_Lib_ViewShelves",  KsCat.View, false, "F5"),
            new("F6",       "Str_Lib_ViewFiles",    KsCat.View, false, "F6"),
            new("F7",       "Str_Lib_ViewGrid",     KsCat.View, false, "F7"),
            new("F8",       "Str_Lib_ViewTimeline", KsCat.View, false, "F8"),
            new("F9",       "Str_Sidebar_Title",    KsCat.View, false, "F9"),
            new("F10",      "Str_KS_Sides",         KsCat.View, false, "F10"),
            new("1-9",      "Str_KS_Scene",         KsCat.View, false, "D1", "D2", "D3", "D4", "D5", "D6", "D7", "D8", "D9"),
            new("Ctrl+K",   "Str_KS_Camera",        KsCat.View, true, "K"),
            new("Space",    "Str_Scene_TakePicture", KsCat.View, false, "Space"),
            // The first binding of a key gives it its color and, where only one fits, its name.
            new("Ctrl+T",   "Str_TT_NewTab", KsCat.File, true, "T"),
            new("Ctrl+T",   "Str_Scene_TakePicture", KsCat.View, true, "T"),
            new("Ctrl+W",   "Str_TT_CloseTab", KsCat.File, true, "W"),
            new("Ctrl+Tab", "Str_Key_NextTab", KsCat.File, true, "Tab"),
            new("Ctrl+Shift+Tab", "Str_Key_PrevTab", KsCat.File, true, "Tab"),

            new("V",        "Str_Tool_Select",      KsCat.Nav, false, "V"),
            new("P",        "Str_Tool_Pen",         KsCat.Nav, false, "P"),
            new("H",        "Str_Tool_Highlighter", KsCat.Nav, false, "H"),
            new("A",        "Str_Tool_Arrow",       KsCat.Nav, false, "A"),
            new("L",        "Str_Tool_Line",        KsCat.Nav, false, "L"),
            new("R",        "Str_Tool_Rectangle",   KsCat.Nav, false, "R"),
            new("E",        "Str_Tool_Ellipse",     KsCat.Nav, false, "E"),
            new("F",        "Str_Btn_Fill",         KsCat.Nav, false, "F"),
            new("T",        "Str_Tool_Text",        KsCat.Nav, false, "T"),
            new("N",        "Str_Tool_Step",        KsCat.Nav, false, "N"),
            new("B",        "Str_Tool_Callout",     KsCat.Nav, false, "B"),
            new("X",        "Str_Tool_Redact",      KsCat.Nav, false, "X"),
            new("C",        "Str_Tool_Crop",        KsCat.Nav, false, "C"),

            new("Ctrl+Z",   "Str_KS_Undo",      KsCat.Edit, true,  "Z"),
            new("Ctrl+Y",   "Str_KS_Redo",      KsCat.Edit, true,  "Y"),
            new("Ctrl+Shift+Z", "Str_KS_Redo",  KsCat.Edit, true,  "Z"),
            new("Ctrl+C",   "Str_KS_Copy",      KsCat.Edit, true,  "C"),
            new("Ctrl+V",   "Str_Img_Paste",    KsCat.Edit, true,  "V"),
            new("Ctrl+Shift+C", "Str_Btn_CopyText", KsCat.Edit, true, "C"),
            new("Ctrl+Shift+V", "Str_Img_PasteNew", KsCat.File, true, "V"),
            new("Del or Backspace", "Str_KS_Delete", KsCat.Edit, false, "Del", "Back"),
            new("Ctrl+A",   "Str_KS_SelectAllMarks", KsCat.Edit, true, "A"),
            new("Ctrl+click", "Str_KS_AddToSelection", KsCat.Edit, true),
            new("Ctrl+D",   "Str_KS_Duplicate",  KsCat.Edit, true, "D"),
            new("Ctrl+] or Ctrl+[", "Str_KS_Layer", KsCat.Edit, true, "RBr", "LBr"),
            new("F2",       "Str_KS_EditText",   KsCat.Edit, false, "F2"),
            new("Arrows",   "Str_KS_Nudge",     KsCat.Edit, false, "Left", "Up", "Right", "Down"),
            new("Ctrl+Arrows", "Str_KS_ResizeMark", KsCat.Edit, true, "Left", "Up", "Right", "Down"),
            new("Tab or Shift+Tab", "Str_KS_NextMark", KsCat.Edit, false, "Tab"),
            new("Enter",    "Str_KS_PlaceMark", KsCat.Edit, false, "Enter"),
            new("Shift+Enter", "Str_KS_NewLine", KsCat.Edit, false, "Enter"),
            new("Ctrl+H",   "Str_Img_RotateRight", KsCat.Edit, true, "H"),
            new("Ctrl+G",   "Str_Img_RotateLeft",  KsCat.Edit, true, "G"),
            new("Ctrl+Shift+H", "Str_Img_FlipH",   KsCat.Edit, true, "H"),
            new("Ctrl+Shift+G", "Str_Img_FlipV",   KsCat.Edit, true, "G"),
            new("Ctrl+I",   "Str_Img_Resize",      KsCat.Edit, true, "I"),
            new("Ctrl+M",   "Str_Img_Margin",      KsCat.Edit, true, "M"),
            new("Ctrl+T",   "Str_Img_AutoCrop",    KsCat.Edit, true, "T"),
            new("Ctrl+Shift+O", "Str_Img_InsertFile", KsCat.Edit, true, "O"),

            new("Ctrl+N",   "Str_KS_NewCapture", KsCat.File, true, "N"),
            new("Ctrl+Enter", "Str_Review_Accept", KsCat.File, true, "Enter"),
            new("Ctrl+L",   "Str_KS_Library",    KsCat.File, true, "L"),
            new("Ctrl+F",   "Str_KS_LibrarySearch", KsCat.File, true, "F"),
            new("Alt+F3",   "Str_Search_ShowBar", KsCat.View, false, "F3"),
            new("Ctrl+R",   "Str_KS_Record",     KsCat.File, true, "R"),
            new("Ctrl+Shift+R", "Str_Rec_Pause", KsCat.File, true, "R"),
            new("Ctrl+Shift+D", "Str_Rec_Cancel", KsCat.File, true, "D"),
            new("Ctrl+O",   "Str_KS_Open",       KsCat.File, true, "O"),
            new("Ctrl+S",   "Str_KS_Save",       KsCat.File, true, "S"),
            new("Ctrl+Shift+S", "Str_KS_SaveAs", KsCat.File, true, "S"),
            new("Ctrl+P",   "Str_KS_Print",      KsCat.File, true, "P"),
            new("Alt+Shift+Q", "Str_Mode_Qr",    KsCat.File, false, "Q"),
            new("Ctrl+Shift+Q", "Str_TT_QrReading", KsCat.File, true, "Q"),
            new("Ctrl+Shift+P", "Str_Scroll_Title", KsCat.File, true, "P"),
            new("Ctrl+Shift+T", "Str_Ocr_Region", KsCat.File, true, "T"),
            new("Ctrl+Shift+I", "Str_Ocr_Region", KsCat.File, true, "I"),
            new("Alt+1…9", "Str_Region_Saved", KsCat.File, false, "D1", "D2", "D3", "D4", "D5", "D6", "D7", "D8", "D9"),
            new("Ctrl+Q",   "Str_Tray_Exit",     KsCat.File, true, "Q"),
            new("Ctrl+Delete", "Str_Review_Discard", KsCat.File, true, "Del"),
            new("Ctrl+Alt+,", "Str_TT_CaptureSettings", KsCat.View, false, "Comma"),
            new("Ctrl+Shift+,", "Str_TT_VideoSettings", KsCat.View, true, "Comma"),
            new("Ctrl+Shift+L", "Str_Btn_Library", KsCat.View, true, "L"),
            new("Ctrl+Shift+N", "Str_Lib_NewCollection", KsCat.File, true, "N"),
            new("Ctrl+M",   "Str_Lib_MoveTo",     KsCat.File, true, "M"),
            new("F2",       "Str_Lib_Note",       KsCat.File, false, "F2"),
            new("Ctrl+E",   "Str_Lib_ShowInExplorer", KsCat.File, true, "E"),
            new("Del",      "Str_KS_DeleteCapture", KsCat.File, false, "Del"),
            new("Alt+Shift+K", "Str_TT_Theme",    KsCat.View, false, "K"),
            new("Alt+Shift+J", "Str_TT_Language", KsCat.View, false, "J"),

            new("F1",       "Str_KS_ThisList", KsCat.Help, false, "F1"),
            new("F12",      "Str_KS_About",    KsCat.Help, false, "F12"),
            new("Shift+F12", "Str_KS_ReleaseNotes", KsCat.Help, false, "F12"),
            new("Ctrl+,",   "Str_Settings_Title", KsCat.Help, true, "Comma"),
            new("Esc",      "Str_KS_Close",    KsCat.Help, false, "Esc"),
        ];

        /// <summary>The keys that stay a capture's where somebody chose one for it (Shortcuts.cs).</summary>
        private static readonly HashSet<string> KsStepAside = ["Alt+Shift+K", "Alt+Shift+J", "Alt+Shift+Q", "Ctrl+Q", "Shift+F12", "Ctrl+Shift+I"];

        /// <summary>The fixed bindings plus the global capture shortcuts that work now.
        /// A shortcut the map cannot show (Win, all three modifiers, or another key) still appears on the list.</summary>
        private IEnumerable<KsBinding> KsAll
        {
            get
            {
                foreach (var b in KsFixed)
                    if (!KsStepAside.Contains(b.Keys) || SharedKeys(b.Keys) != null) yield return b;
                foreach (var (action, key) in new[]
                {
                    (KillerShot.Capture.ShortcutAction.LastMode, "Str_Mode_Region"),
                    (KillerShot.Capture.ShortcutAction.Window, "Str_KS_CaptureWindow"),
                    (KillerShot.Capture.ShortcutAction.Monitor, "Str_KS_CaptureMonitor"),
                    (KillerShot.Capture.ShortcutAction.AllMonitors, "Str_KS_CaptureAll"),
                    (KillerShot.Capture.ShortcutAction.Video, "Str_KS_Record"),
                    (KillerShot.Capture.ShortcutAction.RepeatRegion, "Str_Region_Repeat"),
                    (KillerShot.Capture.ShortcutAction.Interval, "Str_Region_IntervalToggle"),
                    (KillerShot.Capture.ShortcutAction.ScenePicture, "Str_KS_ScenePicture"),
                })
                {
                    if (!KillerShot.Capture.CaptureChoices.Offered(action)) continue;
                    if (KeyOf(action) is not { } text) continue;
                    // A Wayland desktop names its key in its own words, which the map can't always place.
                    if (!Shortcut.TryParse(text, out var sc)) { yield return new KsBinding(text, key, KsCat.File, false); continue; }
                    var mods = sc.Modifiers & ~KillerShot.Native.Win32.MOD_NOREPEAT;
                    if (sc.Key == Shortcut.VkPause && mods == 0) { yield return new KsBinding(sc.Short, key, KsCat.File, false, "Pause"); continue; }
                    bool mappable = sc.Key == KillerShot.Native.Win32.VK_SNAPSHOT &&
                        mods is 0 or KillerShot.Native.Win32.MOD_CONTROL or KillerShot.Native.Win32.MOD_ALT or KillerShot.Native.Win32.MOD_SHIFT
                            or (KillerShot.Native.Win32.MOD_CONTROL | KillerShot.Native.Win32.MOD_SHIFT)
                            or (KillerShot.Native.Win32.MOD_ALT | KillerShot.Native.Win32.MOD_SHIFT)
                            or (KillerShot.Native.Win32.MOD_CONTROL | KillerShot.Native.Win32.MOD_ALT);
                    yield return mappable
                        ? new KsBinding(sc.Short, key, KsCat.File, (mods & KillerShot.Native.Win32.MOD_CONTROL) != 0, "PrtSc")
                        : new KsBinding(sc.Short, key, KsCat.File, false);
                }
            }
        }

        // Category colors are the KsCat* THEME BRUSHES in Themes/*.xaml - "KsCat" + the enum name.
        // They are not listed here any more: a hardcoded table cannot be retuned per theme, and the
        // neon set that is right on Dark is close to invisible on Light. Same mechanism, same
        // values and same per-theme retune as KillerPDF and KillerShell. (2026-07-30)

        private static readonly (KsCat Cat, string TitleKey)[] KsGroups =
        [
            (KsCat.View, "Str_KS_GrpView"), (KsCat.Nav,  "Str_KS_GrpTools"),
            (KsCat.Help, "Str_KS_GrpHelp"), (KsCat.Edit, "Str_KS_GrpEdit"),
            (KsCat.File, "Str_KS_GrpFile"),
        ];

        // Arrow and hamburger key caps, built from codepoints rather than typed literally. This
        // file is BOM-less UTF-8 and must stay 0 non-ASCII bytes - the same rule About.cs and the
        // rail chevrons follow, for the same reason: a literal glyph does not survive tooling.
        // These MUST be declared before KbRows, because static field initializers run in
        // declaration order and KbRows reads them.
        private static readonly string CapLeft  = ((char)0x2190).ToString();   // left arrow
        private static readonly string CapUp    = ((char)0x2191).ToString();   // up arrow
        private static readonly string CapRight = ((char)0x2192).ToString();   // right arrow
        private static readonly string CapDown  = ((char)0x2193).ToString();   // down arrow
        private static readonly string CapBack  = ((char)0x232B).ToString();   // erase to the left
        private static readonly string CapMenu  = ((char)0x2630).ToString();   // trigram, the menu key

        // Keyboard rows for the map: (id, cap, width units). An empty id is a gap.
        private static readonly (string Id, string Cap, double W)[][] KbRows =
        [
            [("Esc","Esc",1), ("","",0.8), ("F1","F1",1), ("F2","F2",1), ("F3","F3",1), ("F4","F4",1), ("","",0.6),
             ("F5","F5",1), ("F6","F6",1), ("F7","F7",1), ("F8","F8",1), ("","",0.6),
             ("F9","F9",1), ("F10","F10",1), ("F11","F11",1), ("F12","F12",1), ("","",0.6), ("PrtSc","PrtSc",1), ("ScrLk","ScrLk",1), ("Pause","Pause",1)],
            [("Grave","`",1), ("D1","1",1), ("D2","2",1), ("D3","3",1), ("D4","4",1), ("D5","5",1), ("D6","6",1),
             ("D7","7",1), ("D8","8",1), ("D9","9",1), ("D0","0",1), ("Minus","-",1), ("Equals","=",1), ("Back",CapBack,2),
             ("","",0.6), ("Ins","Ins",1), ("Home","Home",1), ("PgUp","PgUp",1)],
            [("Tab","Tab",1.5), ("Q","Q",1), ("W","W",1), ("E","E",1), ("R","R",1), ("T","T",1), ("Y","Y",1),
             ("U","U",1), ("I","I",1), ("O","O",1), ("P","P",1), ("LBr","[",1), ("RBr","]",1), ("BSl","\\",1.5),
             ("","",0.6), ("Del","Del",1), ("End","End",1), ("PgDn","PgDn",1)],
            [("Caps","Caps",1.8), ("A","A",1), ("S","S",1), ("D","D",1), ("F","F",1), ("G","G",1), ("H","H",1),
             ("J","J",1), ("K","K",1), ("L","L",1), ("Semi",";",1), ("Quote","'",1), ("Enter","Enter",2.2)],
            [("Shift","Shift",2.3), ("Z","Z",1), ("X","X",1), ("C","C",1), ("V","V",1), ("B","B",1), ("N","N",1),
             ("M","M",1), ("Comma",",",1), ("Period",".",1), ("Slash","/",1), ("RShift","Shift",2.7),
             ("","",1.6), ("Up",CapUp,1)],
            [("Ctrl","Ctrl",1.5), ("Win","Win",1.2), ("Alt","Alt",1.5), ("Space","",6.8), ("RAlt","Alt",1.5),
             ("Menu",CapMenu,1), ("RCtrl","Ctrl",1.5), ("","",0.6),
             ("Left",CapLeft,1), ("Down",CapDown,1), ("Right",CapRight,1)],
        ];

        // 46, matching KillerPDF's U. Killendar was drawing at 42, so the same keyboard came out
        // ~9% smaller than the reference for no reason. (2026-07-30)
        private const double KbUnit = 46;
        private bool _ksMapView;

        // Loc() is NOT redeclared here: Shell/Language.cs already defines it on MainWindow, and a
        // second one with the same signature in another partial is CS0111.

        // ---- Show / hide ----

        private void ToggleShortcutsOverlay()
        {
            if (ShortcutsOverlay.Visibility == Visibility.Visible) { FadeOverlayOut(ShortcutsOverlay); return; }
            // Only one overlay at a time - About and this one would otherwise stack.
            if (AboutOverlay.Visibility == Visibility.Visible) AboutOverlay.Visibility = Visibility.Collapsed;
            if (!_ksWatching)
            {
                // Paper keys and strokes have the colors of the theme they were made in.
                _ksWatching = true;
                void Again() { if (ShortcutsOverlay.Visibility == Visibility.Visible) ApplyShortcutView(_ksMapView); }
                ThemeManager.ThemeChanged += Again;
#if NET48 || WINDOWS
                // A contrast theme of Windows that is turned on or off changes no theme of the app.
                KillerFamily.Accessibility.HighContrastResources.SystemColorsRefreshed += Again;
#endif
            }
            ApplyShortcutView(read: true);
            FadeOverlayIn(ShortcutsOverlay);
        }

        private bool _ksWatching;
        private Controls.SlideSwitch? _ksSwitch;        // list or keyboard, where the theme cuts its pieces from paper
        private RadioButton? _ksListChoice, _ksMapChoice;

        // Every theme but 98SE and a Windows contrast theme has keys and headings of cut paper (Controls/PaperKey.cs).
        private bool KsCut => Controls.PaperKey.Cut(this);

        private void ShortcutsButton_Click(object sender, RoutedEventArgs e) => ToggleShortcutsOverlay();
        private void ShortcutsOverlay_Click(object sender, MouseButtonEventArgs e) => FadeOverlayOut(ShortcutsOverlay);
        private void ShortcutsCard_Click(object sender, MouseButtonEventArgs e) => e.Handled = true;
        private void ShortcutsClose_Click(object sender, RoutedEventArgs e) => FadeOverlayOut(ShortcutsOverlay);

        private void KsViewList_Click(object sender, RoutedEventArgs e)     => ApplyShortcutView(false, persist: true);
        private void KsViewKeyboard_Click(object sender, RoutedEventArgs e) => ApplyShortcutView(true,  persist: true);

        /// <summary>Switches the overlay between the list and the map. The choice persists, so the
        /// one you prefer is the one that opens next time.</summary>
        private void ApplyShortcutView(bool keyboard = false, bool persist = false, bool read = false)
        {
            if (read) keyboard = Settings.Get("ShortcutsMapView") == "1";
            _ksMapView = keyboard;
            if (persist) Settings.Set("ShortcutsMapView", keyboard ? "1" : "0");

            // Toggle the ScrollViewer, not the StackPanel inside it: collapsing the inner panel
            // leaves the scroller in the tree still holding its MaxHeight.
            KsListHostScroll.Visibility = keyboard ? Visibility.Collapsed : Visibility.Visible;
            KsMapHost.Visibility        = keyboard ? Visibility.Visible   : Visibility.Collapsed;
            KsViewList.Tag     = keyboard ? null : "on";
            KsViewKeyboard.Tag = keyboard ? "on" : null;

            // The card is sized per VIEW, as KillerPDF does it (ApplyShortcutView: 1080 keyboard,
            // 640 list). A keyboard needs the room; a list of shortcut rows at 1080 is a wall of
            // whitespace with the keys on one edge and the descriptions on the other. Paper keys
            // are a little larger than plain ones.
            ShortcutCardGrid.MaxWidth = keyboard ? KsCut ? 1180 : 1080 : KsCut ? 720 : 640;
            ShowKsSwitch(keyboard);

            if (keyboard) BuildKeyboardMap(); else BuildShortcutsList();
        }

        /// <summary>List or keyboard is one sliding switch where the theme cuts its pieces from paper. It stands where the two
        /// buttons are, which 98SE and a contrast theme keep.</summary>
        private void ShowKsSwitch(bool keyboard)
        {
            bool cut = KsCut;
            if (_ksSwitch == null)
            {
                if (!cut || KsViewList.Parent is not Panel buttons) return;
                RadioButton Choice(string words, bool map)
                {
                    var choice = new RadioButton { GroupName = "KsView" };
                    choice.SetResourceReference(ContentControl.ContentProperty, words);
                    // A screen reader picks it without a click.
                    choice.Checked += (_, _2) => { if (_ksMapView != map) ApplyShortcutView(map, persist: true); };
                    return choice;
                }
                _ksListChoice = Choice("Str_KS_ViewList", false);
                _ksMapChoice = Choice("Str_KS_ViewMap", true);
                _ksSwitch = new Controls.SlideSwitch
                {
                    Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _ksListChoice, _ksMapChoice } },
                };
                buttons.Children.Insert(0, _ksSwitch);
            }
            (keyboard ? _ksMapChoice : _ksListChoice)!.IsChecked = true;
            _ksSwitch.Visibility = cut ? Visibility.Visible : Visibility.Collapsed;
            KsViewList.Visibility = KsViewKeyboard.Visibility = cut ? Visibility.Collapsed : Visibility.Visible;
        }

        // ---- LIST view ----

        private void BuildShortcutsList()
        {
            KsListHost.Children.Clear();

            // The map needs one binding per physical key, but the readable list should not repeat
            // an action merely because it has a compatibility alias. In particular N and Ctrl+N
            // become one row here while remaining separate keys on the two map layers.
            var display = KsAll
                .GroupBy(x => (x.Cat, x.LabelKey))
                .ToDictionary(g => g.Key, g => (Keys: string.Join(" / ", g.Select(x => x.Keys)), Binding: g.First()));

            var columns = new Grid();
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var left = new StackPanel();
            var right = new StackPanel();
            Grid.SetColumn(left, 0);
            Grid.SetColumn(right, 2);
            columns.Children.Add(left);
            columns.Children.Add(right);

            static TextBlock KeyText(string keys) => new()
            {
                Text = keys, FontSize = 11.5, Margin = new Thickness(0, 0, 10, 0), TextWrapping = TextWrapping.Wrap,
            };
            bool cut = KsCut;
            int place = 0;
            // Between two paper keys that do the same stands a slash, whatever the table has there.
            static string Pieces(string keys) => keys.Replace(" or ", " / ");
            double keyWidth = cut ? Controls.PaperKey.KeysWidth(this, display.Values.Select(x => Pieces(x.Keys)), least: 128)
                : KeyColumn.Width(KsListHost, KeyText(""), display.Values.Select(x => x.Keys), least: 128);

            for (int groupIndex = 0; groupIndex < KsGroups.Length; groupIndex++)
            {
                var (cat, titleKey) = KsGroups[groupIndex];
                // View, tools and help on the left; editing and files, which carry the long
                // Ctrl+Shift chords and the capture shortcuts, on the right. Groups stay intact.
                var host = cat is KsCat.View or KsCat.Nav or KsCat.Help ? left : right;
                var header = new TextBlock
                {
                    Text = Loc(titleKey),
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, host.Children.Count == 0 ? 0 : 14, 0, 6),
                };
                // Theme brush, like the map - the LIST's section headings are the same category
                // colors, which is what ties the two views together.
                if (cut)
                {
                    var stroke = Controls.PaperKey.Stroke(this, Loc(titleKey), "KsCat" + cat);
                    stroke.Margin = new Thickness(0, host.Children.Count == 0 ? 0 : 12, 0, 7);
                    host.Children.Add(stroke);
                }
                else
                {
                    header.SetResourceReference(TextBlock.ForegroundProperty, "KsCat" + cat);
                    host.Children.Add(header);
                }

                foreach (var (shortcutKeys, binding) in display.Where(x => x.Key.Cat == cat).Select(x => x.Value))
                {
                    var grid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(keyWidth) });
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    if (cut)
                    {
                        grid.Margin = new Thickness(0, 0, 0, 3);
                        grid.Children.Add(Controls.PaperKey.Keys(this, Pieces(shortcutKeys), place));
                        place += 5;
                    }
                    else
                    {
                        var keys = KeyText(shortcutKeys);
                        keys.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryBrush");
                        grid.Children.Add(keys);
                    }

                    var label = new TextBlock
                    {
                        Text = Loc(binding.LabelKey), FontSize = 11.5,
                        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(cut ? 6 : 0, cut ? 3 : 1, 0, 0)
                    };
                    label.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
                    Grid.SetColumn(label, 1);
                    grid.Children.Add(label);

                    host.Children.Add(grid);
                }
            }
            KsListHost.Children.Add(columns);
        }

        // ---- MAP view ----

        private void BuildKeyboardMap()
        {
            KsMapRows.Children.Clear();
            // Which cap ids are lit, and with what, on the layer being shown.
            // A key can do one thing in the editor and another in the album (Ctrl+M, Del, F2), so a
            // cap keeps every binding and shows their actions together.
            var lit = new Dictionary<string, List<KsBinding>>();
            foreach (var b in KsAll.Where(x => x.Layer == _ksLayer))
                foreach (var cap in b.Caps)
                {
                    if (!lit.TryGetValue(cap, out var list)) lit[cap] = list = [];
                    list.Add(b);
                }

            bool cut = KsCut;
            ShowKsGroups(cut);
            // A keyboard has its Esc on the left in every language. The plain one stays as it was.
            if (cut) KsMapRows.FlowDirection = FlowDirection.LeftToRight; else KsMapRows.ClearValue(FlowDirectionProperty);
            int place = 0;
            foreach (var row in KbRows)
            {
                var panel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
                foreach (var (id, cap, w) in row)
                {
                    if (id.Length == 0)
                    {
                        panel.Children.Add(new Border { Width = (cut ? Controls.PaperKey.Unit : KbUnit) * w });
                        continue;
                    }
                    place++;
                    lit.TryGetValue(id, out var bound);
                    if (cut) { panel.Children.Add(PaperCap(id, cap, w, place, bound)); continue; }
                    panel.Children.Add(bound != null
                        ? BuildKeyCap(cap, w, bound[0], string.Join(" / ", bound.Select(x => Loc(x.LabelKey)).Distinct()), Spoken(bound))
                        : BuildKeyCap(cap, w, null));
                }
                KsMapRows.Children.Add(panel);
            }

            // The detail line under the board - KillerPDF's _kbDetail. The hovered key's shortcut
            // and full action, at a size you can actually read, so a caption that had to be
            // ellipsized on a narrow cap is still recoverable.
            _kbDetail = new TextBlock
            {
                Text = " ", FontSize = 12.5,
                Margin = new Thickness(2, 10, 0, 0), Height = 18,
            };
            _kbDetail.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryBrush");
            KsMapRows.Children.Add(_kbDetail);

            KsLayerBase.Tag = _ksLayer == KsLayer.Base ? "on" : null;
            KsLayerCtrl.Tag = _ksLayer == KsLayer.Ctrl ? "on" : null;
            KsLayerAlt.Tag = _ksLayer == KsLayer.Alt ? "on" : null;
            KsLayerCtrlShift.Tag = _ksLayer == KsLayer.CtrlShift ? "on" : null;
            KsLayerShift.Tag = _ksLayer == KsLayer.Shift ? "on" : null;
            KsLayerAltShift.Tag = _ksLayer == KsLayer.AltShift ? "on" : null;
            KsLayerCtrlAlt.Tag = _ksLayer == KsLayer.CtrlAlt ? "on" : null;
        }

        // Everything a key does, with its shortcuts and in full.
        private string Spoken(List<KsBinding> bound) => string.Join("   ", bound.Select(x => x.Keys + "   " + Loc(x.LabelKey)).Distinct());

        /// <summary>The smallest words on a paper key, in the size the board has before a small window shrinks it.</summary>
        private const double KsSmallestWords = 9;

        /// <summary>A paper key of the map. One that is held for the keys that are shown has the selection's color. Where no name is
        /// short enough, the key has only the stroke in its group's color, and the line below the board says what it does.</summary>
        private Controls.PaperKey PaperCap(string id, string cap, double w, int place, List<KsBinding>? bound)
        {
            if (bound == null) return Controls.PaperKey.Key(this, cap, w, place, held: Held(id));
            string spoken = Spoken(bound), ink = "KsCat" + bound[0].Cat;
            var key = KsKeyWords(bound, id).Select(words => Controls.PaperKey.Key(this, cap, w, place, words, ink, spoken: spoken))
                .FirstOrDefault(one => one.WordSize >= KsSmallestWords) ?? Controls.PaperKey.Key(this, cap, w, place, " ", ink, spoken: spoken);
            ReadOut(key, spoken);
            return key;
        }

        // Whether a Ctrl, Shift or Alt key is down on the layer that is shown.
        private bool Held(string id) => id switch
        {
            "Ctrl" or "RCtrl" => _ksLayer is KsLayer.Ctrl or KsLayer.CtrlShift or KsLayer.CtrlAlt,
            "Shift" or "RShift" => _ksLayer is KsLayer.Shift or KsLayer.CtrlShift or KsLayer.AltShift,
            "Alt" or "RAlt" => _ksLayer is KsLayer.Alt or KsLayer.AltShift or KsLayer.CtrlAlt,
            _ => false,
        };

        private void ShowKsGroups(bool cut)
        {
            KsGroupsHost.Visibility = cut ? Visibility.Visible : Visibility.Collapsed;
            KsGroupsHost.Child = cut ? Controls.PaperKey.Groups(this, KsGroups.Select(g => (Loc(g.TitleKey), "KsCat" + g.Cat))) : null;
        }

        /// <summary>A key with a shortcut is a stop for the keyboard. The line below the board says what it does, under the pointer and
        /// with the keyboard on it, and a screen reader reads the same line as the key's name.</summary>
        private void ReadOut(Border key, string spoken)
        {
            key.Focusable = true;
#if NET48 || WINDOWS
            // Only a Control gets the family's focus ring by itself. The Linux window draws its own over any of them.
            key.FocusVisualStyle = KillerFamily.Accessibility.AccessibleControls.FocusStyleFor(key);
#endif
            AutomationProperties.SetName(key, spoken);
            key.GotKeyboardFocus += (_, _2) => _kbDetail?.Text = spoken;
            key.LostKeyboardFocus += (_, _2) => _kbDetail?.Text = " ";
            key.MouseEnter += (_, _2) => _kbDetail?.Text = spoken;
            key.MouseLeave += (_, _2) => _kbDetail?.Text = " ";
        }

        /// <summary>Reads out the hovered key. Rebuilt with the board, so it is re-created on every
        /// layer switch rather than held across one.</summary>
        private TextBlock? _kbDetail;

        private KsLayer _ksLayer;

        /// <summary>Every text on the keyboard map's caps, and everything a screen reader says of them, after a click on the layer
        /// button that reads <paramref name="layer"/>, for self-tests. Nothing when there is no such button.</summary>
        internal IReadOnlyList<string> TestMapTexts(string layer)
        {
            var texts = new List<string>();
            if ((KsLayerBase.Parent as Panel)?.Children.OfType<Button>().FirstOrDefault(b => Equals(b.Content, layer)) is not { } tab) return texts;
            tab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, tab));
            void Walk(DependencyObject node)
            {
                if (node is TextBlock { Text: { Length: > 0 } t }) texts.Add(t);
                if (node is Border key && AutomationProperties.GetName(key) is { Length: > 0 } said) texts.Add(said);
                foreach (object child in LogicalTreeHelper.GetChildren(node)) if (child is DependencyObject d) Walk(d);
            }
            Walk(KsMapRows);
            return texts;
        }

        private void KsLayerBase_Click(object sender, RoutedEventArgs e) { _ksLayer = KsLayer.Base; BuildKeyboardMap(); }
        private void KsLayerCtrl_Click(object sender, RoutedEventArgs e) { _ksLayer = KsLayer.Ctrl; BuildKeyboardMap(); }
        private void KsLayerAlt_Click(object sender, RoutedEventArgs e) { _ksLayer = KsLayer.Alt; BuildKeyboardMap(); }
        private void KsLayerCtrlShift_Click(object sender, RoutedEventArgs e) { _ksLayer = KsLayer.CtrlShift; BuildKeyboardMap(); }
        private void KsLayerShift_Click(object sender, RoutedEventArgs e) { _ksLayer = KsLayer.Shift; BuildKeyboardMap(); }
        private void KsLayerAltShift_Click(object sender, RoutedEventArgs e) { _ksLayer = KsLayer.AltShift; BuildKeyboardMap(); }
        private void KsLayerCtrlAlt_Click(object sender, RoutedEventArgs e) { _ksLayer = KsLayer.CtrlAlt; BuildKeyboardMap(); }

        /// <summary>
        /// One keycap, built to KillerPDF's geometry exactly - KeyboardMapOverlay.cs BuildKeyboardView
        /// is the source of truth for this map and Killendar had drifted from it:
        ///
        ///   * a Grid, not a StackPanel. The cap letter is pinned TOP and the action caption pinned
        ///     BOTTOM, so both sit at the same height on every key whatever the caption's length.
        ///     Stacked, they centered as a group and the letters wandered up and down the row.
        ///   * the action caption lives in a ClipToBounds Border so a long one can marquee on hover
        ///     instead of being silently ellipsized - that caption is the whole point of the map.
        ///   * hover lifts the cap 3px, the same lift the killertools.net cards use.
        ///
        /// The one deliberate difference is color: KillerPDF has a single Accent, Killendar tints
        /// each key by its category (the neon set shared with the website map).
        /// </summary>
        private Border BuildKeyCap(string cap, double w, KsBinding? bound, string? label = null, string? detail = null)
        {
            var capText = new TextBlock
            {
                Text = cap, FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 5, 0, 0),
            };
            capText.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

            var act = new TextBlock
            {
                FontSize = 8.5, HorizontalAlignment = HorizontalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Visibility = Visibility.Collapsed,
                RenderTransform = new TranslateTransform(),
            };
            var actHost = new Border
            {
                ClipToBounds = true, VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(2, 0, 2, 5), Child = act,
            };
            var bar = new Rectangle
            {
                Height = 3, VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(3, 0, 3, 0), Visibility = Visibility.Collapsed,
            };

            var inner = new Grid();
            inner.Children.Add(capText);
            inner.Children.Add(actHost);
            inner.Children.Add(bar);

            var key = new KeyCap
            {
                Width = KbUnit * w - 4, Height = 44,
                BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 4, 0),
                Child = inner,
            };
            key.SetResourceReference(Border.CornerRadiusProperty, "ControlCornerRadius");
            // KeyCapBrush, not SurfaceBrush directly: the cap tracks SurfaceBrush on every theme
            // that does not declare it, but 98SE paints its caps white so the map does not read as
            // a slab of button-face gray. Same key in KillerScan and KillerShell.
            key.SetResourceReference(Border.BackgroundProperty, "KeyCapBrush");

            if (bound is KsBinding b)
            {
                // THEME BRUSHES, via SetResourceReference - "KsCat" + the category name, exactly as
                // KillerPDF and KillerShell do it. These used to be hardcoded hex in KsColors,
                // which meant the neon set was painted on the Light theme too, where it is close to
                // invisible, and a live theme switch left the board on the old palette.
                // (2026-07-30)
                string catKey = "KsCat" + b.Cat;
                key.SetResourceReference(Border.BorderBrushProperty, catKey);
                act.Text = label ?? Loc(b.LabelKey);
                act.SetResourceReference(TextBlock.ForegroundProperty, catKey);
                act.Visibility = Visibility.Visible;
                bar.SetResourceReference(Shape.FillProperty, catKey);
                bar.Visibility = Visibility.Visible;

                // Only a bound key lifts - dummies staying put is what makes the lit ones read as
                // the interactive set.
                // A bound key is a keyboard stop too: focus shows the same detail line as the
                // pointer, and a screen reader reads that line as the key's name.
                ReadOut(key, detail ?? b.Keys + "   " + Loc(b.LabelKey));

                var lift = new TranslateTransform();
                key.RenderTransform = lift;
                key.MouseEnter += (_, _2) => lift.BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(-3, Controls.Anim.Length(Controls.Anim.LiftMs)));
                key.MouseLeave += (_, _2) => lift.BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(0, Controls.Anim.Length(Controls.Anim.LowerMs)));
            }
            else
            {
                key.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
                capText.SetResourceReference(TextBlock.ForegroundProperty, "DimTextBrush");
            }
            return key;
        }

        /// <summary>A keycap on the map. A plain Border has no automation peer, so a bound key
        /// would never reach a screen reader.</summary>
        private sealed class KeyCap : Border
        {
#if WINDOWS
            protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() =>
                new System.Windows.Automation.Peers.FrameworkElementAutomationPeer(this);
#else
            protected override Avalonia.Automation.Peers.AutomationPeer OnCreateAutomationPeer() =>
                new Avalonia.Automation.Peers.ControlAutomationPeer(this);
#endif
        }
    }
}
