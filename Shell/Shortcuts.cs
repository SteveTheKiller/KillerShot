using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using KillerShot.Editor;

// KillerShot keyboard shortcuts. Partial of MainWindow. ShortcutsOverlay.cs documents the same
// set from one table; change both together.
//
// Single-letter tool keys never fire while text is being typed, so everything bails out when a
// text field has focus. Modified combinations are checked first and are allowed regardless.
namespace KillerShot.Shell
{
    public partial class MainWindow
    {
        private static bool TypingInField()
            => Keyboard.FocusedElement is TextBoxBase or PasswordBox;

        private bool AnyOverlayOpen =>
            ShortcutsOverlay.Visibility == Visibility.Visible ||
            AboutOverlay.Visibility == Visibility.Visible ||
            WhatsNewOverlay.Visibility == Visibility.Visible;

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (Services.CaptureLibrary.VideoBusy) { e.Handled = true; return; }
            // The What's new card is modal: Esc closes it and the app's shortcuts wait behind it.
            if (WhatsNewOwnsKey(e)) return;
            // A shortcut recorder owns every key while it is listening.
            if (_recording != null) { RecorderKey(e); return; }
            // An album switch is replacing the picture: no shortcut may change it meanwhile.
            if (_albumSwitchFrozen) { e.Handled = true; return; }
            // Alt chords arrive as Key.System with the key in SystemKey on Windows, and as the key itself on Linux.
            // Alt+Shift+arrow docks the collection strip, or folds it on its own side.
            var dockKey = e.Key == Key.System ? e.SystemKey : e.Key;
            NoteKey(dockKey);
            if (!AnyOverlayOpen && (dockKey is Key.Left or Key.Right ? NavigationDock.HandleKey(e)
                : StripDock.HandleKey(e))) return;

            var mods = e.KeyboardDevice.Modifiers;
            bool ctrl = (mods & ModifierKeys.Control) != 0;
            bool alt = (mods & ModifierKeys.Alt) != 0;
            bool shift = (mods & ModifierKeys.Shift) != 0;

            if (e.Key == Key.Escape)
            {
                if (ShortcutsOverlay.Visibility == Visibility.Visible) FadeOverlayOut(ShortcutsOverlay);
                else if (AboutOverlay.Visibility == Visibility.Visible) FadeOverlayOut(AboutOverlay);
                else if (_scenesShown) EscapeOnScenes();
                else if (_libraryShown && !TypingInField()) ToggleLibrary();   // back to the open image
                else if (!Editor.CancelGesture()) return;
                e.Handled = true;
                return;
            }

            if (e.Key == Key.F1) { ToggleShortcutsOverlay(); e.Handled = true; return; }
            // The keys every Killer app has. The release notes open over a card too, as About does.
            if (SharedKey(dockKey, mods) is { } shared && (dockKey == Key.F12 || !AnyOverlayOpen))
            {
                if (!e.IsRepeat) shared();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.F12 && !shift) { ShowAboutOverlay(); e.Handled = true; return; }
            // Ctrl+, opens App Settings, as in every family app. Like F1 and F12 it works over an
            // open card and with focus in a text field; App Settings puts the card away.
            if (ctrl && !alt && !shift && e.Key == Key.OemComma) { ShowAppSettings(); e.Handled = true; return; }
            // Ctrl+Shift+Plus, Minus and 0 size the whole app, like the wheel over the title bar's
            // name, over an open card and while typing too. Without Shift they zoom the picture.
            if (ctrl && shift && !alt && AppSizeFor(e.Key) is { } appSize)
            {
                ApplyAppScale(appSize, persist: true);
                e.Handled = true;
                return;
            }
            // Alt+Shift+Plus, Minus and 0 size the icon rail, under the same conditions (RailSizes.cs).
            if (RailSizes.HandleKey(e)) return;
            if (AnyOverlayOpen) return;

            // Alt+Left leaves the open picture for the library, as the toolbar's Back and the
            // mouse's back button do. In the library the Files page walks its own folder history.
            if (alt && !ctrl && !shift && dockKey == Key.Left && (EditorWorkspaceActive || _scenesShown) && !TypingInField())
            {
                HistoryStep(-1);
                e.Handled = true;
                return;
            }

            if (ctrl && !alt && e.Key == Key.Enter && InReview && !TypingInField())
            {
                AcceptReview();
                e.Handled = true;
                return;
            }

            if (!Library.IsVisible && Editor.IsKeyboardFocused && Editor.HandleRegionKey(e.Key, mods))
            {
                e.Handled = true;
                return;
            }

            // F5 to F8 pick the library's view, as they pick KillerPDF's view mode, and bring the
            // library up over an open picture. F9 is the family's sidebar key.
            if (!ctrl && !alt && !shift && e.Key is >= Key.F5 and <= Key.F8)
            {
                ShowLibraryView(e.Key switch { Key.F5 => "shelves", Key.F6 => "files", Key.F7 => "grid", _ => "timeline" });
                e.Handled = true;
                return;
            }
            if (!ctrl && !alt && !shift && e.Key == Key.F9)
            {
                if (!e.IsRepeat && NavigationDock.ShowPane) NavigationDock.Toggle();
                e.Handled = true;
                return;
            }

            // F10 goes between the album and the virtual camera, as the title bar's switch does (SideSwitch.cs).
            // Windows sends it as a system key, for the menu bar there isn't.
            if (!ctrl && !alt && !shift && dockKey == Key.F10)
            {
                if (!e.IsRepeat) SwitchSide();
                e.Handled = true;
                return;
            }

            // Alt+F3 keeps the title bar's search field open or lets it rest as its magnifier (TitleSearch.cs),
            // as in KillerNotes.
            if (alt && !ctrl && !shift && dockKey == Key.F3)
            {
                if (!e.IsRepeat) ToggleSearchBar();
                e.Handled = true;
                return;
            }

            bool captureView = Library.IsVisible && !Library.FilesActive;
            // Tabs hold folders and collections alike, so the tab keys work over either.
            if (Library.IsVisible && Library.FilesWorkspace.HandleTabKey(dockKey, mods)) { e.Handled = true; return; }
            if (Library.IsVisible && Library.FilesActive)
            {
                if (Library.Files.HandleFileKey(dockKey, mods, e.OriginalSource as DependencyObject))
                { e.Handled = true; return; }
                // Text fields keep their native edit commands; Files never falls into capture or editor actions.
                if (TypingInField() && (e.Key is Key.Back or Key.Delete or Key.F2 or Key.Enter
                    || ctrl && e.Key is Key.A or Key.C or Key.X or Key.V or Key.Z or Key.Y)) return;
                if (ctrl && !alt && e.Key == Key.F) { Library.FocusSearch(); e.Handled = true; return; }
                if (!alt && (!ctrl && e.Key is Key.Back or Key.Delete or Key.F2 or Key.Enter
                    || ctrl && !shift && e.Key is Key.A or Key.C or Key.X or Key.V or Key.E or Key.M or Key.P or Key.S or Key.Z or Key.Y
                        or Key.H or Key.G or Key.I or Key.T or Key.D or Key.OemCloseBrackets or Key.OemOpenBrackets
                    || ctrl && shift && e.Key is Key.C or Key.V or Key.S or Key.Z or Key.H or Key.G or Key.T or Key.N))
                { e.Handled = true; return; }
            }

            // Alt+Shift+G, the family Film Grain chord. A text field takes no Alt chords, so it is
            // safe while typing.
            if (alt && shift && !ctrl && dockKey == Key.G)
            {
                if (!e.IsRepeat) _themePicker.ToggleFilmGrain();
                e.Handled = true;
                return;
            }

            // Alt+1 to Alt+9 capture the saved regions in the order the Saved regions menu lists them.
            if (alt && !ctrl && !shift && dockKey is >= Key.D1 and <= Key.D9)
            {
                int index = dockKey - Key.D1;
                if (!e.IsRepeat && App.Instance.Capture is { } capture && index < Services.RegionMemory.Presets.Count)
                    _ = capture.CapturePreset(Services.RegionMemory.Presets[index]);
                e.Handled = true;
                return;
            }

            // Alt+M hides or shows the toolbar, as in KillerPDF.
            if (alt && !ctrl && dockKey == Key.M)
            {
                ToggleToolbarHidden();
                e.Handled = true;
                return;
            }

            // Ctrl+Shift+1 to 6 pick the toolbar style: two icon sizes, then four text modes.
            if (ctrl && shift && !alt && e.Key is >= Key.D1 and <= Key.D6)
            {
                PickToolbarStyle(e.Key - Key.D0);
                e.Handled = true;
                return;
            }

            // F2 over the album edits the focused capture's note; in the editor it edits text.
            if (!ctrl && !alt && !shift && e.Key == Key.F2 && captureView && !TypingInField())
            {
                Library.NoteFocused();
                e.Handled = true;
                return;
            }

            // Ctrl+Alt+, opens Capture Settings, which had Ctrl+, before App Settings took it. Some
            // layouts type a character with AltGr (Ctrl+Alt) and the comma key, so a text field
            // keeps it.
            if (ctrl && alt && !shift && dockKey == Key.OemComma && !TypingInField())
            {
                ShowCaptureSettings();
                e.Handled = true;
                return;
            }

            // The picture under the Scenes page is out of sight, so its keys stop here.
            if (_scenesShown)
            {
                if (e.Key == Key.Space && !ctrl && !alt && !shift && SpaceIsFree)
                {
                    if (!e.IsRepeat) TakePicture();
                    e.Handled = true;
                    return;
                }
                if (HandleSceneKey(dockKey, ctrl, alt, shift)) { e.Handled = true; return; }
                if (!ctrl || alt || !SceneAllows(e.Key, shift)) return;
            }

            if (ctrl && !alt)
            {
                bool handled = true;
                switch (e.Key)
                {
                    case Key.N when shift: NewCollectionButton_Click(NewCollectionBtn, new RoutedEventArgs()); break;
                    case Key.N: StartCapture(); break;
                    case Key.E when captureView && !TypingInField(): Library.ShowFocusedInExplorer(); break;
                    case Key.M when captureView && !shift && !TypingInField(): Library.MoveFocused(); break;
                    case Key.P when shift: if (!e.IsRepeat && App.Instance.Capture is { } scroller) _ = scroller.ScrollingCapture(); break;
                    case Key.I when shift && Services.CaptureSettings.IsCaptureKey("Ctrl+Shift+I"): handled = false; break;
                    case Key.T or Key.I when shift && !TypingInField() && _doc != null && !Library.IsVisible: BeginRegionTextRead(); break;
                    case Key.Q when shift: QrReadingButton_Click(QrReadingButton, new RoutedEventArgs()); break;
                    case Key.OemComma when shift: ShowVideoSettings(); break;
                    case Key.Delete when InReview && !TypingInField(): DiscardReview(); break;
                    case Key.L when shift: ShowLibrarySettings(); break;
                    case Key.L: ToggleLibrary(); break;
                    case Key.F when Library.IsVisible: Library.FocusSearch(); break;
                    case Key.K when _scenesShown && !shift: if (!e.IsRepeat) ToggleCamera(); break;
                    case Key.T when _scenesShown && !shift: if (!e.IsRepeat) TakePicture(); break;
                    case Key.R when shift: if (!e.IsRepeat) App.Instance.Video?.TogglePause(); break;
                    case Key.D when shift:
                        if (!e.IsRepeat && App.Instance.Video is { IsRecording: true } recording) _ = recording.StopAsync(true);
                        break;
                    case Key.R when _scenesShown: if (!e.IsRepeat) RecordScene(); break;
                    case Key.R: if (!e.IsRepeat) App.Instance.Video?.Toggle(); break;
                    // The Image menu's commands act on the open picture, never over the album.
                    case Key.O when shift && !TypingInField(): if (!RunImageCommand(InsertImageFile)) handled = false; break;
                    case Key.O: OpenFile(); break;
                    case Key.H when !TypingInField(): if (!RunImageCommand(shift ? FlipHorizontal : RotateRight)) handled = false; break;
                    case Key.G when !TypingInField(): if (!RunImageCommand(shift ? FlipVertical : RotateLeft)) handled = false; break;
                    case Key.I when !shift && !TypingInField(): if (!RunImageCommand(PromptResize)) handled = false; break;
                    case Key.M when !shift && !TypingInField(): if (!RunImageCommand(PromptMargin)) handled = false; break;
                    case Key.T when !shift && !TypingInField(): if (!RunImageCommand(TrimBorder)) handled = false; break;
                    case Key.S when shift: if (captureView) Library.SaveAsFocused(); else if (!Library.IsVisible) SaveAs(); break;
                    case Key.S: Save(); break;
                    // Over the album these act on the capture in view, never the hidden editor image.
                    case Key.C when shift && !TypingInField() && _doc != null && !Library.IsVisible: _ = ReadPictureTextAsync(null, copy: true); break;
                    case Key.C when !shift && !TypingInField(): if (captureView) Library.CopyFocused(); else if (!Library.IsVisible) CopyResult(); break;
                    case Key.P: if (captureView) Library.PrintFocused(); else if (!Library.IsVisible) PrintResult(); break;
                    case Key.Z when !TypingInField() && shift: Redo(); break;
                    case Key.Z when !TypingInField(): Undo(); break;
                    case Key.Y when !TypingInField(): Redo(); break;
                    case Key.V when !TypingInField():
                        if (shift || _doc == null || Library.IsVisible) PasteAsNewPicture(); else PasteIntoPicture();
                        break;
                    case Key.A when EditorKeysApply(): if (!Editor.SelectAll()) handled = false; break;
                    case Key.D when !shift && EditorKeysApply(): if (!Editor.DuplicateSelected()) handled = false; break;
                    case Key.OemCloseBrackets when EditorKeysApply(): if (!Editor.Reorder(+1, shift)) handled = false; break;
                    case Key.OemOpenBrackets when EditorKeysApply(): if (!Editor.Reorder(-1, shift)) handled = false; break;
                    case Key.Left when EditorKeysApply(): if (!Editor.ResizeSelected(new Vector(shift ? -10 : -1, 0))) handled = false; break;
                    case Key.Right when EditorKeysApply(): if (!Editor.ResizeSelected(new Vector(shift ? 10 : 1, 0))) handled = false; break;
                    case Key.Up when EditorKeysApply(): if (!Editor.ResizeSelected(new Vector(0, shift ? -10 : -1))) handled = false; break;
                    case Key.Down when EditorKeysApply(): if (!Editor.ResizeSelected(new Vector(0, shift ? 10 : 1))) handled = false; break;
                    case Key.D0 or Key.NumPad0: ZoomToFit(); break;
                    case Key.D1 or Key.NumPad1: SetZoom(1.0); break;
                    case Key.OemPlus or Key.Add: ZoomStep(+1); break;
                    case Key.OemMinus or Key.Subtract: ZoomStep(-1); break;
                    default: handled = false; break;
                }
                e.Handled = handled;
                return;
            }

            // Tool keys belong to the editor, not to the library over it.
            if (alt || TypingInField() || Editor.IsEditingText || Library.IsVisible || _strip?.IsKeyboardFocusWithin == true
                || _navigationStrip?.IsKeyboardFocusWithin == true) return;

            double step = shift ? 10 : 1;
            switch (e.Key)
            {
                case Key.V: SelectTool(ToolKind.Select); break;
                case Key.P: SelectTool(ToolKind.Pen); break;
                case Key.H: SelectTool(ToolKind.Highlighter); break;
                case Key.A: SelectTool(ToolKind.Arrow); break;
                case Key.L: SelectTool(ToolKind.Line); break;
                case Key.F: ToggleFill(); break;
                case Key.N: SelectTool(ToolKind.Step); break;
                case Key.B: SelectTool(ToolKind.Callout); break;
                case Key.R: SelectTool(ToolKind.Rectangle); break;
                case Key.E: SelectTool(ToolKind.Ellipse); break;
                case Key.T: SelectTool(ToolKind.Text); break;
                case Key.X: SelectTool(ToolKind.Redact); break;
                case Key.C: SelectTool(ToolKind.Crop); break;
                case Key.Delete or Key.Back: if (!Editor.DeleteSelected()) return; break;
                case Key.F2: if (!Editor.EditSelectedText()) return; break;
                // On the picture itself: Enter places the tool's mark, Tab moves between marks.
                case Key.Enter when Editor.IsKeyboardFocused: if (!Editor.PlaceMark()) return; break;
                case Key.Tab when Editor.IsKeyboardFocused && !ctrl: if (!Editor.SelectNext(shift)) return; break;
                case Key.Left: if (!Editor.Nudge(new Vector(-step, 0))) return; break;
                case Key.Right: if (!Editor.Nudge(new Vector(step, 0))) return; break;
                case Key.Up: if (!Editor.Nudge(new Vector(0, -step))) return; break;
                case Key.Down: if (!Editor.Nudge(new Vector(0, step))) return; break;
                default: return;
            }
            e.Handled = true;
        }

        /// <summary>What a key does that is the same in every Killer app, and the QR code's, which had Ctrl+Q before Exit took it.
        /// None types a character, so they work in a text field too. Null for another key, and for one somebody gave to a capture:
        /// it only gets here while Windows or the desktop doesn't have it for KillerShot, and it must not exit then.</summary>
        private Action? SharedKey(Key key, ModifierKeys mods)
        {
            const ModifierKeys altShift = ModifierKeys.Alt | ModifierKeys.Shift;
            (string Keys, Action Do)? found = (key, mods) switch
            {
                (Key.K, altShift) => ("Alt+Shift+K", _themePicker.Toggle),
                (Key.J, altShift) => ("Alt+Shift+J", _languageMenu.Open),
                (Key.Q, altShift) => ("Alt+Shift+Q", () => StartCapture(Capture.CaptureMode.Qr)),
                (Key.Q, ModifierKeys.Control) => ("Ctrl+Q", App.Instance.RequestExit),
                (Key.F12, ModifierKeys.Shift) => ("Shift+F12", _about.OpenReleaseNotes),
                _ => null,
            };
            return found is { } one && !Services.CaptureSettings.IsCaptureKey(one.Keys) ? one.Do : null;
        }

        /// <summary>One of those keys as a menu or a tooltip shows it, or null while it belongs to a capture.</summary>
        private static string? SharedKeys(string keys) => Services.CaptureSettings.IsCaptureKey(keys) ? null : keys;

        /// <summary>Editor mark keys apply: the picture is showing and no text field has the keys.</summary>
        private bool EditorKeysApply() => _doc != null && !Library.IsVisible && !TypingInField() && !Editor.IsEditingText
            && _strip?.IsKeyboardFocusWithin != true && _navigationStrip?.IsKeyboardFocusWithin != true;

        /// <summary>Windows delivers Print Screen only as a key-up, so the recorder listens here too.
        /// It also keeps Ctrl+Shift+0 for switching the input language and takes its key-down, so the
        /// app size resets on the key-up.</summary>
        private void Window_PreviewKeyUp(object sender, KeyEventArgs e)
        {
            if (_recording != null)
            {
                if (e.Key == Key.Snapshot || e.SystemKey == Key.Snapshot) RecorderKey(e);
                return;
            }
            if (e.Key != Key.D0 || e.KeyboardDevice.Modifiers != (ModifierKeys.Control | ModifierKeys.Shift)) return;
            if (Services.CaptureLibrary.VideoBusy || _albumSwitchFrozen || WhatsNewOwnsKey(e)) return;
            ApplyAppScale(1.0, persist: true);
            e.Handled = true;
        }
    }
}
