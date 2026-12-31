using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerFamily.Accessibility;
using KillerFamily.Controls;

// ============================================================
// Toolbar appearance: two independent settings, icon size and where the text goes, with
// KillerPDF's button sizes. Right-click the toolbar to change them, to customize which buttons
// sit where (ToolbarLayout.cs) or to hide the toolbar.
//
// The active tool is highlighted by setting the BUTTON's Foreground (EditorHost.cs), so the
// content built below must not set Foreground on its own TextBlocks.
// ============================================================
namespace KillerShot.Shell
{
    public partial class MainWindow
    {
        private enum IconSize { Small, Large }
        private enum LabelMode { None, Beside, Under, Only }

        // Large icons with no text by default: an editor toolbar has many buttons, and every
        // one keeps its name and shortcut in the tooltip.
        private IconSize _iconSize = IconSize.Large;
        private LabelMode _labelMode = LabelMode.None;

        /// <summary>
        /// Every toolbar button with the id its place is saved under. This table is the only place
        /// a toolbar codepoint appears. A glyph of 0 marks a button whose icon is drawn (the color
        /// swatch and the stroke width). Where each button sits is ToolbarLayout.cs.
        /// </summary>
        private IEnumerable<(string Id, Button Btn, int Glyph, string LabelKey)> ToolbarItems()
        {
            yield return ("back",       BackBtn,            0xE72B, "Str_Btn_Back");        // Back
            yield return ("capture",    CaptureBtn,         0xE722, "Str_Btn_Capture");     // Camera
            yield return ("record",     RecordBtn,          0xE7C8, "Str_Btn_Record");      // Record
            yield return ("recent",     RecentBtn,          0xE81C, "Str_Btn_Recent");      // History
            yield return ("open",       OpenBtn,            0xE8E5, "Str_Btn_Open");        // OpenFile
            yield return ("save",       SaveBtn,            0xE74E, "Str_Btn_Save");        // Save
            yield return ("saveas",     SaveAsBtn,          0xE792, "Str_Btn_SaveAs");      // SaveAs
            yield return ("copy",       CopyBtn,            0xE8C8, "Str_Btn_Copy");        // Copy
            yield return ("copytext",   CopyTextBtn,        0xEE6F, "Str_Btn_CopyText");    // Text in a selection
            yield return ("print",      PrintBtn,           0xE749, "Str_Btn_Print");       // Print
            yield return ("newcollection", NewCollectionBtn, 0xE8F4, "Str_Lib_NewCollection"); // NewFolder
            yield return ("undo",       UndoBtn,            0xE7A7, "Str_Btn_Undo");        // Undo
            yield return ("redo",       RedoBtn,            0xE7A6, "Str_Btn_Redo");        // Redo
            yield return ("select",     ToolSelectBtn,      0xE7C9, "Str_Tool_Select");     // TouchPointer
            yield return ("pen",        ToolPenBtn,         0xE70F, "Str_Tool_Pen");        // Edit (pencil)
            yield return ("highlighter", ToolHighlighterBtn, 0xE7E6, "Str_Tool_Highlighter");// Highlight
            yield return ("arrow",      ToolArrowBtn,       0xE72A, "Str_Tool_Arrow");      // Forward
            yield return ("line",       ToolLineBtn,        0xE738, "Str_Tool_Line");       // Remove (a dash)
            yield return ("rectangle",  ToolRectangleBtn,   0xE739, "Str_Tool_Rectangle");  // Checkbox (square)
            yield return ("ellipse",    ToolEllipseBtn,     0xEA3A, "Str_Tool_Ellipse");    // StatusCircleRing
            yield return ("fill",       FillBtn,            0,      "Str_Btn_Fill");
            yield return ("text",       ToolTextBtn,        0xE8D2, "Str_Tool_Text");       // Font
            yield return ("step",       ToolStepBtn,        0,      "Str_Tool_Step");
            yield return ("callout",    ToolCalloutBtn,     0xE90A, "Str_Tool_Callout");    // Comment
            yield return ("redact",     ToolRedactBtn,      0xE73B, "Str_Tool_Redact");     // CheckboxFill
            yield return ("autoredact", AutoRedactBtn,      0xEA18, "Str_Btn_AutoRedact");  // Shield
            yield return ("crop",       ToolCropBtn,        0xE7A8, "Str_Tool_Crop");       // Crop
            yield return ("image",      ImageBtn,           0xEB9F, "Str_Btn_Image");       // Photo2
            yield return ("color",      ColorBtn,           0,      "Str_Btn_Color");
            yield return ("width",      WidthBtn,           0,      "Str_Btn_Width");
            yield return ("fit",        FitBtn,             0xE9A6, "Str_Btn_Fit");         // FitPage
            yield return ("actualsize", ActualSizeBtn,      0xE71E, "Str_Btn_ActualSize");  // Zoom
        }

        // Ctrl+Shift+1 to 6 pick these, in this order, as in KillerPDF (Shortcuts.cs).
        private static readonly (IconSize Size, string LabelKey, string Gesture)[] IconSizes =
        [
            (IconSize.Small, "Str_Toolbar_SmallIcons", "Ctrl+Shift+1"),
            (IconSize.Large, "Str_Toolbar_LargeIcons", "Ctrl+Shift+2"),
        ];

        private static readonly (LabelMode Mode, string LabelKey, string Gesture)[] LabelModes =
        [
            (LabelMode.None,   "Str_Toolbar_TextNone",   "Ctrl+Shift+3"),
            (LabelMode.Beside, "Str_Toolbar_TextBeside", "Ctrl+Shift+4"),
            (LabelMode.Under,  "Str_Toolbar_TextUnder",  "Ctrl+Shift+5"),
            (LabelMode.Only,   "Str_Toolbar_TextOnly",   "Ctrl+Shift+6"),
        ];

        private static readonly FontFamily MdlFont = new("Segoe MDL2 Assets");

        // ---- apply ----

        /// <summary>
        /// Restores the saved settings. Call once at startup, after the locale is in place - the
        /// captions are read through Loc() and would otherwise be built in the wrong language.
        /// </summary>
        private void InitToolbarStyle()
        {
            if (Settings.Get("ToolbarIconSize") is string sz && Enum.TryParse<IconSize>(sz, out var s))
                _iconSize = s;
            if (Settings.Get("ToolbarLabels") is string lb && Enum.TryParse<LabelMode>(lb, out var l))
                _labelMode = l;
            if (Settings.GetBool("ToolbarHidden", false)) SetToolbarHidden(true, announce: false);

            BuildToolbarMenu();
            ApplyToolbarStyle();
        }

        private void SetIconSize(IconSize size)  { _iconSize = size;  Settings.Set("ToolbarIconSize", size.ToString()); ApplyToolbarStyle(); }
        private void SetLabelMode(LabelMode mode) { _labelMode = mode; Settings.Set("ToolbarLabels", mode.ToString()); ApplyToolbarStyle(); }

        private void ApplyToolbarStyle()
        {
            foreach (var (_, btn, glyph, key) in ToolbarItems())
            {
                var label = Loc(key);
                btn.Content = BuildToolbarContent(_iconSize, _labelMode, glyph, label, DrawnIcon(btn));
                SizeToolbarButton(btn, _iconSize, _labelMode);
                // The name always stays reachable, which is what makes an icon-only bar usable.
                // The shortcut rides along in the tooltip, the family rule for every action surface.
                btn.ToolTip = KillerFamily.Layout.ShortcutHints.WithHint(label, ShortcutFor(btn));
            }

            if (App.Instance.Video?.IsRecording == true) RefreshRecordButton();   // it reads Stop meanwhile
            SyncToolbarMenuChecks();
            HighlightActiveTool();
            // The buttons changed size, so what fits on the bar has to be worked out again.
            QueueToolbarReflow();
        }

        // A closed card is rebuilt, so its filled tiles and the dimmed sizes follow the settings. An open one keeps
        // its tiles: rebuilding it under the pointer threw away the tile that was just pressed and took keyboard
        // focus out of the card. Its tiles are repainted in place instead, a tick later, after the kit's own
        // on/off toggle for the pressed tile has run.
        private void SyncToolbarMenuChecks()
        {
            if (!ToolbarMenu.IsOpen) { BuildToolbarMenu(); return; }
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, RepaintToolbarMenu);
        }

        private void RepaintToolbarMenu()
        {
            if (!ToolbarMenu.IsOpen) { BuildToolbarMenu(); return; }
            var tiles = ToolbarMenuTiles().SelectMany(g => g).ToList();
            var buttons = ShotCards.Buttons(ToolbarMenu).ToList();
            if (buttons.Count != tiles.Count) { ToolbarMenu.Closed += RebuildOnce; return; }
            for (int i = 0; i < tiles.Count; i++)
            {
                buttons[i].IsEnabled = tiles[i].Enabled;
                CardBuilder.ShowTileState(buttons[i], tiles[i].Checked == true);
            }
            void RebuildOnce(object? sender, RoutedEventArgs e) { ToolbarMenu.Closed -= RebuildOnce; BuildToolbarMenu(); }
        }

        // ---- KillerPDF's numbers, from SettingsPanel.cs SetToolbarButton. Do not retune these.
        //
        // These are the values settled on in KillerPDF, and the bar must match KillerPDF's exactly.
        //
        //   icon     small 20   large 24, and the font's glyph in 98SE small 14   large 20
        //   caption  beside and alone 16, under 14, in Killer Sans (ThemeManager's ToolbarCaption keys)
        //   button   icon-only small 36x32, large 46x42; beside 34 tall; under 46 or 50 and up
        //
        // The size axis alone decides the icon and the text mode only decides layout, so "small icons
        // with text under" is a real combination.

        private const double GlyphSmall = 14;   // the font's icons, which 98SE has
        private const double GlyphLarge = 20;
        private const double IconSmall = 20;    // the Killer icons (CutIcon.cs)
        private const double IconLarge = 24;
        private const string CaptionBeside = "ToolbarCaptionFontSize";
        private const string CaptionUnder = "ToolbarCaptionUnderFontSize";
        private const string CaptionUnderMargin = "ToolbarCaptionUnderMargin";
        private const double CaptionUnderMaxWidth = 96;

        private static TextBlock ToolbarCaption(string label, string sizeKey)
        {
            var text = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
            text.SetResourceReference(TextBlock.FontFamilyProperty, "BrandSansFont");
            text.SetResourceReference(TextBlock.FontSizeProperty, sizeKey);
            return text;
        }

        /// <summary>Applies KillerPDF's button box for the current combination.</summary>
        private static void SizeToolbarButton(Button btn, IconSize size, LabelMode mode)
        {
            bool large = size == IconSize.Large;
            switch (mode)
            {
                case LabelMode.Only:
                case LabelMode.Beside:
                    btn.Width = double.NaN; btn.MinWidth = 0; btn.Height = 34; btn.MinHeight = 0;
                    btn.Padding = new Thickness(8, 5, 8, 5);
                    break;
                case LabelMode.Under:
                    // Auto height so a wrapped caption grows the button instead of clipping.
                    btn.Width = double.NaN; btn.MinWidth = 0; btn.Height = double.NaN;
                    btn.MinHeight = large ? 50 : 46;
                    btn.Padding = new Thickness(6, 4, 6, 4);
                    break;
                default:   // None - icon only, the fixed KillerPDF box
                    btn.Width = large ? 46 : 36;
                    btn.MinWidth = 0;
                    btn.Height = large ? 42 : 32; btn.MinHeight = 0;
                    btn.Padding = new Thickness(10, 6, 10, 6);
                    break;
            }
        }

        /// <summary>What a button shows when no glyph of the font says it.</summary>
        /// <param name="Classic">The drawing 98SE and a contrast theme have, in the button's color.</param>
        /// <param name="Icon">The Killer icon in the other themes.</param>
        /// <param name="Body">That icon's color, where it is the current choice.</param>
        /// <param name="Cut">A drawing of the app's own instead of an icon, where the current choice is a size.</param>
        private sealed record ButtonArt(Func<double, FrameworkElement> Classic, string? Icon = null, Brush? Body = null, Func<double, FrameworkElement>? Cut = null);

        /// <summary>The Killer icon of a toolbar glyph that means something else here than in Microsoft's font. The others go by
        /// their code. Asked with the button's own glyph, before Back is turned around.</summary>
        private static string? ToolbarIconName(int glyph) => glyph switch
        {
            0xE7C9 => "pointer", 0xE70F => "draw", 0xE72A => "line-arrow", 0xE738 => "line", _ => null,
        };

        private static FrameworkElement MakeToolbarIcon(int glyph, ButtonArt? art, double glyphSize, double iconSize)
        {
            bool cut = Application.Current?.TryFindResource("CutPaper") is true;
            if (cut && art?.Cut is { } own)
            {
                var drawing = own(iconSize);
                drawing.HorizontalAlignment = HorizontalAlignment.Center;
                drawing.VerticalAlignment = VerticalAlignment.Center;
                return new Grid { Height = iconSize, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { drawing } };
            }
            // A drawn icon sits in a glyph-sized box, so a thin stroke bar keeps its label on the
            // same line as the glyph buttons' labels.
            FrameworkElement? classic = art?.Classic(glyphSize);
            if (classic != null) classic.VerticalAlignment = VerticalAlignment.Center;
            return new CutIcon
            {
                Size = iconSize,
                KeepsRoom = true,   // an icon the font has is smaller, and its caption would stand higher than the others
                // A contrast theme has one color, which can't show the one that was picked.
                Icon = art == null ? ToolbarIconName(glyph) : cut || art.Body == null ? art.Icon : null,
                Body = art?.Body,
                Source = classic as INamedIcon,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = classic != null
                    ? new Grid { Height = glyphSize, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { classic } }
                    : new Glyph
                    {
                        Text = ToolbarGlyph(glyph),
                        FontFamily = MdlFont,
                        FontSize = glyphSize,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
            };
        }

        /// <summary>
        /// The button's content. Nothing here sets Foreground - see the class comment: the
        /// active-view highlight works by setting Foreground on the button and relying on
        /// inheritance to reach these.
        ///
        /// Size and text are independent, so an icon is sized by <paramref name="size"/> alone.
        /// The old code derived the icon size from the TEXT mode, which is exactly why the two
        /// could not be chosen separately.
        /// </summary>
        private static object BuildToolbarContent(IconSize size, LabelMode mode, int glyph, string label, ButtonArt? art = null)
        {
            if (mode == LabelMode.Only) return ToolbarCaption(label, CaptionBeside);

            bool large = size == IconSize.Large;
            var icon = MakeToolbarIcon(glyph, art, large ? GlyphLarge : GlyphSmall, large ? IconLarge : IconSmall);

            if (mode == LabelMode.None) return icon;

            var stack = new StackPanel
            {
                Orientation = mode == LabelMode.Beside ? Orientation.Horizontal : Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var text = ToolbarCaption(label, mode == LabelMode.Beside ? CaptionBeside : CaptionUnder);
            if (mode == LabelMode.Beside) icon.Margin = new Thickness(0, 0, 7, 0);
            else
            {
                text.SetResourceReference(FrameworkElement.MarginProperty, CaptionUnderMargin);
                text.MaxWidth = CaptionUnderMaxWidth;
                text.HorizontalAlignment = HorizontalAlignment.Center;
                text.TextAlignment = TextAlignment.Center;
                text.TextWrapping = TextWrapping.Wrap;
            }

            stack.Children.Add(icon);
            stack.Children.Add(text);
            return stack;
        }

        // ---- the right-click menu ----

        // Small icons are the fine grid, large ones the coarse one, as a file browser's view sizes read.
        private static readonly Dictionary<IconSize, string> IconSizeGlyphs = new() { [IconSize.Small] = "\uE80A", [IconSize.Large] = "\uE8A9" };
        private static readonly Dictionary<LabelMode, string> LabelModeGlyphs = new()
            { [LabelMode.None] = "\uE894", [LabelMode.Beside] = "\uE8E4", [LabelMode.Under] = "\uE8E3", [LabelMode.Only] = "\uE8D2" };
        // The kit's four pictures for them, which these codes don't stand for.
        private static readonly Dictionary<LabelMode, string> LabelModeIcons = new()
            { [LabelMode.None] = "label-none", [LabelMode.Beside] = "list", [LabelMode.Under] = "page-properties", [LabelMode.Only] = "letter" };

        /// <summary>
        /// The toolbar card: TWO groups of choices, icon size, then where the text goes. One flat list
        /// could not express "large icons WITH text", which is the whole reason this was split. The
        /// choice tiles keep the card open so the styles can be compared without reopening it; each
        /// change rebuilds the card, so the filled tile follows. Customize toolbar and Hide toolbar
        /// follow, as in KillerPDF. Text-only has no icon to size, so the sizes dim rather than hide.
        /// </summary>
        private void BuildToolbarMenu()
        {
            ShotCards.Prepare(ToolbarMenu);
            ToolbarMenu.Items.Add(ShotCards.Header(ToolbarMenu, Loc("Str_Toolbar_Header")));
            ToolbarMenu.Items.Add(ShotCards.Grid(ToolbarMenu, ToolbarMenuTiles().ToArray()));
        }

        // Three rows: the icon sizes with Customize, then the four text choices with Hide toolbar last.
        private IEnumerable<IEnumerable<CardTile>> ToolbarMenuTiles()
        {
            var styles = ToolbarStyleTiles().ToList();
            yield return styles[0].Append(new CardTile("\uE771", Loc("Str_Toolbar_Customize"), null, OpenCustomizeToolbar));
            yield return styles[1].Append(new CardTile("\uE73F", Loc("Str_Toolbar_Hide"), "Alt+M", ToggleToolbarHidden)
                { Checked = _toolbarHidden, Drawing = KillerFamily.Controls.IconDrawing.HideBar });
        }

        /// <summary>The icon size and text choice tiles, two groups.</summary>
        private IEnumerable<IEnumerable<CardTile>> ToolbarStyleTiles()
        {
            yield return IconSizes.Select(s => new CardTile(IconSizeGlyphs[s.Size], Loc(s.LabelKey), s.Gesture, () => SetIconSize(s.Size),
                false, _labelMode != LabelMode.Only) { Checked = s.Size == _iconSize, KeepsOpen = true });
            yield return LabelModes.Select(m => new CardTile(LabelModeGlyphs[m.Mode], Loc(m.LabelKey), m.Gesture, () => SetLabelMode(m.Mode))
                { Checked = m.Mode == _labelMode, KeepsOpen = true, Icon = LabelModeIcons[m.Mode] });
        }

        /// <summary>The same choices as rows, for the More card's Toolbar flyout while the bar is hidden.</summary>
        private IEnumerable<object> ToolbarStyleRows()
        {
            foreach (var (size, key, gesture) in IconSizes)
            {
                var mi = new MenuItem { Header = Loc(key), IsCheckable = true, IsChecked = size == _iconSize, InputGestureText = gesture,
                    IsEnabled = _labelMode != LabelMode.Only };
                var s = size;
                mi.Click += (_, __) => SetIconSize(s);
                yield return mi;
            }
            yield return new Separator();
            foreach (var (mode, key, gesture) in LabelModes)
            {
                var mi = new MenuItem { Header = Loc(key), IsCheckable = true, IsChecked = mode == _labelMode, InputGestureText = gesture };
                var m = mode;
                mi.Click += (_, __) => SetLabelMode(m);
                yield return mi;
            }
            yield return new Separator();
            var customize = new MenuItem { Header = Loc("Str_Toolbar_Customize") };
            customize.Click += (_, __) => OpenCustomizeToolbar();
            yield return customize;
        }

        /// <summary>Ctrl+Shift+1 to 6: the two icon sizes, then the four text modes.</summary>
        private void PickToolbarStyle(int number)
        {
            if (number is >= 1 and <= 2) SetIconSize(IconSizes[number - 1].Size);
            else if (number is >= 3 and <= 6) SetLabelMode(LabelModes[number - 3].Mode);
            else return;
            StatusText.Text = Loc(number <= 2 ? IconSizes[number - 1].LabelKey : LabelModes[number - 3].LabelKey);
        }

        /// <summary>Rebuild captions and the menu after a live language change.</summary>
        private void RelocalizeToolbar()
        {
            BuildToolbarMenu();
            ApplyToolbarStyle();
            Library.Relocalize();
            _strip?.Relocalize();
            _navigationStrip?.Relocalize();
            SyncFooterCollection();
        }
    }
}
