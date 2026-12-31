using System;
using System.Collections.Generic;
using System.Linq;

namespace KillerShot.Shell
{
    public partial class MainWindow
    {
        /// <summary>
        /// What a key of the F1 map says it does. A key has room for a word or two, so it doesn't get the list's sentence. This is the
        /// short name of every label that needs one. A label that isn't here is short enough itself. "Str_Label D0" is for that one key.
        /// The name is a string of the app or, without Str_ in front, words that are the same in every language. A {0} in it is the
        /// number on the key. The names every Killer app has are the same words in all of them and on the websites.
        /// The whole sentence is in the list, in the line below the map and in what a screen reader says.
        /// </summary>
        private static readonly Dictionary<string, string> KsShort = new()
        {
            ["Str_KS_Fit"] = "Str_Btn_Fit",
            ["Str_KS_ActualSize"] = "100%",
            ["Str_KS_ZoomIn"] = "Str_Key_ZoomIn",
            ["Str_KS_ZoomOut"] = "Str_Key_ZoomOut",
            ["Str_KS_AppSize Equals"] = "Str_Key_ZoomIn",
            ["Str_KS_AppSize Minus"] = "Str_Key_ZoomOut",
            ["Str_KS_AppSize D0"] = "Str_Key_Reset",
            ["Str_KS_RailSize Equals"] = "Str_Key_LargerIcons",
            ["Str_KS_RailSize Minus"] = "Str_Key_SmallerIcons",
            ["Str_KS_RailSize D0"] = "Str_Key_Reset",
            // In the order of PickToolbarStyle.
            ["Str_KS_ToolbarStyle D1"] = "Str_Toolbar_SmallIcons",
            ["Str_KS_ToolbarStyle D2"] = "Str_Toolbar_LargeIcons",
            ["Str_KS_ToolbarStyle D3"] = "Str_Toolbar_TextNone",
            ["Str_KS_ToolbarStyle D4"] = "Str_Toolbar_TextBeside",
            ["Str_KS_ToolbarStyle D5"] = "Str_Toolbar_TextUnder",
            ["Str_KS_ToolbarStyle D6"] = "Str_Toolbar_TextOnly",
            ["Str_Toolbar_Hide"] = "Str_Toolbar_Header",
            ["Str_KS_DockStrip Left"] = "Str_Key_SidebarLeft",
            ["Str_KS_DockStrip Right"] = "Str_Key_SidebarRight",
            ["Str_KS_DockStrip Up"] = "Str_Key_CarouselTop",
            ["Str_KS_DockStrip Down"] = "Str_Key_CarouselBottom",
            ["Str_Lib_ViewShelves"] = "Str_Key_Carousels",
            ["Str_Sidebar_Title"] = "Str_Key_Sidebar",
            ["Str_KS_Sides"] = "Str_Side_Camera",
            ["Str_KS_Scene"] = "Str_Key_Scene",
            ["Str_KS_Camera"] = "Str_Key_Camera",
            ["Str_KS_ScenePicture"] = "Str_Scene_TakePicture",
            ["Str_TT_NewTab"] = "Str_Key_NewTab",
            ["Str_TT_CloseTab"] = "Str_Key_CloseTab",
            ["Str_Ks_NextTab"] = "Str_Key_NextTab",

            ["Str_Tool_Select"] = "Str_Key_Select",
            ["Str_Btn_Fill"] = "Str_Key_Fill",
            ["Str_Tool_Step"] = "Str_Key_Step",

            ["Str_KS_Redo"] = "Str_Key_Redo",
            ["Str_KS_Copy"] = "Str_Btn_Copy",
            ["Str_Img_Paste"] = "Str_Ctx_Paste",
            ["Str_Img_PasteNew"] = "Str_Key_PasteNew",
            ["Str_KS_Delete"] = "Str_Btn_Delete",
            ["Str_KS_DeleteCapture"] = "Str_Btn_Delete",
            ["Str_KS_SelectAllMarks"] = "Str_Key_SelectAll",
            ["Str_KS_Duplicate"] = "Str_Card_DuplicateShort",
            ["Str_KS_Layer RBr"] = "Str_Key_LayerUp",
            ["Str_KS_Layer LBr"] = "Str_Key_LayerDown",
            ["Str_KS_EditText"] = "Str_Card_EditTextShort",
            ["Str_KS_Nudge Left"] = "Str_Key_MoveLeft",
            ["Str_KS_Nudge Right"] = "Str_Key_MoveRight",
            ["Str_KS_Nudge Up"] = "Str_CustomizeToolbar_MoveUp",
            ["Str_KS_Nudge Down"] = "Str_CustomizeToolbar_MoveDown",
            ["Str_KS_ResizeMark Right"] = "Str_Key_Wider",
            ["Str_KS_ResizeMark Left"] = "Str_Key_Narrower",
            ["Str_KS_ResizeMark Down"] = "Str_Key_Taller",
            ["Str_KS_ResizeMark Up"] = "Str_Key_Shorter",
            ["Str_KS_NextMark"] = "Str_Key_NextMark",
            ["Str_KS_PlaceMark"] = "Str_Key_Place",
            ["Str_KS_NewLine"] = "Str_Key_NewLine",
            ["Str_Img_Margin"] = "Str_Key_Margin",
            ["Str_Img_AutoCrop"] = "Str_Key_Trim",
            ["Str_Img_InsertFile"] = "Str_Key_InsertPicture",

            ["Str_KS_NewCapture"] = "Str_Mode_Region",
            ["Str_KS_CaptureWindow"] = "Str_Mode_Window",
            ["Str_KS_CaptureMonitor"] = "Str_Mode_Monitor",
            ["Str_KS_CaptureAll"] = "Str_Mode_AllMonitors",
            ["Str_Region_Repeat"] = "Str_Key_Repeat",
            ["Str_Region_IntervalToggle"] = "Str_Region_Interval",
            ["Str_Review_Discard"] = "Str_Rec_Cancel",
            ["Str_KS_Library"] = "Str_Btn_Library",
            ["Str_KS_LibrarySearch"] = "Str_Key_Search",
            ["Str_Search_ShowBar"] = "Str_Key_SearchBar",
            ["Str_KS_Record"] = "Str_Btn_Record",
            ["Str_KS_Open"] = "Str_Btn_Open",
            ["Str_KS_SaveAs"] = "Str_Key_SaveAs",
            ["Str_Region_Saved"] = "Str_Key_Region",
            ["Str_Btn_Library"] = "Str_Key_LibrarySettings",   // Ctrl+Shift+L
#if WINDOWS
            ["Str_Lib_ShowInExplorer"] = "Str_Key_Explorer",
#else
            ["Str_Lib_ShowInExplorer"] = "Str_Tab_ExplorerLinux",
#endif
            ["Str_TT_Theme"] = "Str_Key_Theme",

            ["Str_KS_ThisList"] = "Str_Key_Shortcuts",
            ["Str_KS_About"] = "Str_Key_About",
            ["Str_Settings_Title"] = "Str_Key_Settings",
            ["Str_KS_Close"] = "Str_Sys_Close",
        };

        /// <summary>The short name of what <paramref name="binding"/> does with the key <paramref name="cap"/>, in the current language.</summary>
        private string KsName(KsBinding binding, string cap)
        {
            string name = KsLabel(binding, cap);
            // The strings come from buttons and menus, where some have dots behind them.
            string words = (name.StartsWith("Str_", StringComparison.Ordinal) ? Loc(name) : name).TrimEnd('.', '\u2026', ' ');
            return words.Replace("{0}", cap.TrimStart('D'));
        }

        private static string KsLabel(KsBinding binding, string cap) =>
            KsShort.TryGetValue(binding.LabelKey + " " + cap, out var own) || KsShort.TryGetValue(binding.LabelKey, out own) ? own : binding.LabelKey;

        /// <summary>A shorter word for the same thing, in a language whose usual one is too wide for a key. Str_Key_Narrow has all of a
        /// language's as "Str_Usual=short; Str_Other=short", or a - where the usual words all fit.</summary>
        private string? KsNarrowName(KsBinding binding, string cap)
        {
            string label = KsLabel(binding, cap);
            return Loc("Str_Key_Narrow").Split(';').Select(p => p.Split('=')).FirstOrDefault(p => p.Length == 2 && p[0].Trim() == label)?[1].Trim();
        }

        /// <summary>What a key says. In the editor and in the album a key can do two things, so it has both names where they fit on it
        /// and the first where they don't. The narrow word is for a name that doesn't fit by itself.</summary>
        private IEnumerable<string> KsKeyWords(IReadOnlyList<KsBinding> bound, string cap)
        {
            var names = bound.Select(b => KsName(b, cap)).Distinct().ToArray();
            if (names.Length > 1) yield return string.Join(" / ", names);
            yield return names[0];
            if (KsNarrowName(bound[0], cap) is { } narrow) yield return narrow;
        }
    }
}
