using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using KillerFamily.Controls;
using KillerShot.Services;

namespace KillerShot.Files;

public partial class FilesView
{
    /// <summary>The host supplies formats it can edit. An explicit host action never uses shell fallback.</summary>
    public Func<string, bool>? CanOpenInHost { get; set; }

    public async Task<bool> OpenSelectionInHost()
    {
        if (ResultsList.SelectedItem is not FileEntry { IsDirectory: false } entry
            || CanOpenInHost?.Invoke(entry.FilePath) != true || Browser.OpenInEditor == null) return false;
        try { return await Browser.OpenInEditor(entry.FilePath); }
        catch (Exception error) { SetCommandError(error.Message); return false; }
    }

    public ContextMenu BuildFilesMenu(FileEntry? seed = null, bool background = false)
    {
        Dispatcher.VerifyAccess();
        if (!background && seed != null && !ResultsList.SelectedItems!.Contains(seed))
        {
            ResultsList.SelectedItems.Clear();
            ResultsList.SelectedItems.Add(seed);
        }
        // The file card, the family tile card: what was clicked, with Delete (to the Recycle Bin) at
        // the right end of the header, then full rows of three, most used first. A tile that does not
        // apply to this selection stays in its place, dimmed. ShellContextMenu stays the native menu,
        // opened from its own tile. The card for a file is customizable; the folder background's is small.
        var menu = KillerShot.Shell.ShotCards.Menu();
        bool onItem = !background && (seed != null || ResultsList.SelectedItems!.Count > 0);
        // Each tile's Id is its command name: the drawer keeps it, and the self-tests read it as the tile's Uid.
        CardTile Tile(string tag, string glyph, string key, Action action, string? keys = null, bool enabled = true)
            => new(glyph, Loc(key), keys, Guarded(action), false, enabled) { Id = tag };
        var groups = new List<IEnumerable<CardTile>>();
        if (onItem)
        {
            int count = ResultsList.SelectedItems!.Count;
            var first = ResultsList.SelectedItem as FileEntry;
            string title = count > 1 ? string.Format(System.Globalization.CultureInfo.CurrentCulture, Loc("Str_Files_SelectedCount"), count) : first?.FileName ?? "";
            string? meta = count > 1 ? Navigation.CurrentFolder
                : first == null ? null : first.IsDirectory || first.SizeLabel.Length == 0 ? first.TypeName : first.TypeName + "  ·  " + first.SizeLabel;
            menu.Items.Add(KillerShot.Shell.ShotCards.Header(menu, title, meta, Loc("Str_Btn_Delete"), "Delete",
                Guarded(() => StartCommand(RecycleSelection())), CanRecycle,
                // One item shows its thumbnail, or its file-type or folder icon; a multiple selection shows none.
                icon: count == 1 && first != null ? KillerShot.Shell.ShotCards.HeaderPicture(async () =>
                {
                    var tile = await IconCache.ForTileAsync(first.FilePath, 64, first.IsDirectory);
                    return tile.Late != null ? await tile.Late ?? tile.Image : tile.Image;
                }) : null));
            bool host = ResultsList.SelectedItem is FileEntry { IsDirectory: false } file && CanOpenInHost?.Invoke(file.FilePath) == true;
            groups.Add(
            [
                Tile("open", "\uE8E5", "Str_Btn_Open", () =>
                {
                    if (ResultsList.SelectedItem is FileEntry entry) StartCommand(Browser.ActivateEntry(entry));
                }, "Enter"),
                Tile("host", "\uE70F", "Str_Files_OpenInShot", () => StartCommand(OpenSelectionInHost()), enabled: host),
                Tile("explorer", "\uE838", OperatingSystem.IsWindows() ? "Str_Menu_ShowExplorer" : "Str_Lib_ShowInExplorer", () =>
                {
                    if (SelectedPaths.FirstOrDefault() is { } path)
#if NET48 || WINDOWS
                        Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true, Arguments = "/select,\"" + path + "\"" });
#else
                        KillerShot.Shell.VideoController.ShowInFolder(path);
#endif
                }),
            ]);
            groups.Add(
            [
                Tile("cut", "\uE8C6", "Str_Menu_Cut", () => CopySelection(true), "Ctrl+X", CanCut),
                Tile("copy", "\uE8C8", "Str_Menu_Copy", () => CopySelection(), "Ctrl+C"),
                Tile("paste", "\uE77F", "Str_Menu_Paste", () => StartCommand(PasteFiles()), "Ctrl+V", CanPaste),
            ]);
            var edit = new List<CardTile>
            {
                Tile("rename", "\uE8AC", "Str_Menu_Rename", () => BeginRename(), "F2", CanRename),
                Tile("newfolder", "\uE8F4", "Str_Menu_NewFolder", () => StartCommand(NewFolder()), "Ctrl+Shift+N", CanPaste),
            };
            // Make PDF shows for one folder that has pictures in it, or for a pick that is all
            // pictures, whose pages then follow the order the list shows.
            if (KillerPdfHandoff.IsInstalled && count == 1 && ResultsList.SelectedItem is FileEntry { IsDirectory: true } folderEntry
                && KillerPdfHandoff.OffersMakePdf(folderEntry.FilePath))
                edit.Add(Tile("makepdf", "\uEA90", "Str_Menu_MakePdf", () => MakePdf(folderEntry.FilePath)));
            else if (PickedPictures() is { } picked && KillerPdfHandoff.IsInstalled)
                edit.Add(Tile("makepdf", "\uEA90", "Str_Menu_MakePdf", () => MakePdf(picked)));
            groups.Add(edit);
            string[] paths = SelectedPaths.ToArray();
            groups.Add(
            [
#if NET48 || WINDOWS
                // Linux has no shell menu to show; its file manager still opens Properties below.
                Tile("shell", "\uE712", "Str_Menu_ShellMenu", () => AfterMenu(() =>
                {
                    var owner = Window.GetWindow(this);
                    if (ShellContextMenu.SpansFolders(paths))
                        SetCommandError(TryFindResource("Str_Status_ShellMixedFolders") as string
                            ?? "The shell menu works on items from one folder at a time.");
                    else if (owner == null || !ShellContextMenu.Show(owner, paths)) SetCommandError(Loc("Str_Status_ShellFailed"));
                }), "Shift+F10"),
#endif
                Tile("properties", "\uE946", "Str_Menu_Properties", () => AfterMenu(() =>
                {
                    // On Linux the file manager shows them, and this fails only when there is none.
                    if (paths.FirstOrDefault() is { } path && !ShellContextMenu.ShowProperties(path))
                        SetCommandError(OperatingSystem.IsWindows() ? Loc("Str_Status_ShellFailed") : string.Format(Loc("Str_Handoff_AppMissing"), Loc("Str_Tab_Explorer")));
                }), "Alt+Enter"),
                Tile("refresh", "\uE72C", "Str_Btn_Reload", () => StartCommand(NavigateTo(Navigation.CurrentFolder)), "F5"),
            ]);
        }
        else
        {
            menu.Items.Add(KillerShot.Shell.ShotCards.Header(menu,
                Path.GetFileName(Navigation.CurrentFolder.TrimEnd('\\')) is { Length: > 0 } name ? name : Navigation.CurrentFolder, Navigation.CurrentFolder));
            var here = new List<CardTile>
            {
                Tile("paste", "\uE77F", "Str_Menu_Paste", () => StartCommand(PasteFiles()), "Ctrl+V", CanPaste),
                Tile("newfolder", "\uE8F4", "Str_Menu_NewFolder", () => StartCommand(NewFolder()), "Ctrl+Shift+N", CanPaste),
            };
            string folder = Navigation.CurrentFolder;
            if (KillerPdfHandoff.IsInstalled && KillerPdfHandoff.OffersMakePdf(folder))
                here.Add(Tile("makepdf", "\uEA90", "Str_Menu_MakePdf", () => MakePdf(folder)));
            groups.Add(here);
            groups.Add([Tile("refresh", "\uE72C", "Str_Btn_Reload", () => StartCommand(NavigateTo(Navigation.CurrentFolder)), "F5")]);
        }
        menu.Items.Add(onItem
            ? KillerShot.Shell.ShotCards.Editable(menu, "File", ["open"], [], [.. groups])
            : KillerShot.Shell.ShotCards.Grid(menu, [.. groups]));
        return menu;

        Action Guarded(Action action) => () =>
        {
            try { action(); }
            catch (Exception error) { SetCommandError(error.Message); }
        };
    }

    /// <summary>Make PDF: KillerPDF opens the folder's pictures as one new document.</summary>
    private void MakePdf(string folder)
    {
        string? problem = KillerPdfHandoff.MessageKey(KillerPdfHandoff.MakePdf(folder));
        if (problem != null) SetCommandError(Loc(problem));
    }

    /// <summary>Make PDF on picked pictures, in the order the list shows them.</summary>
    private void MakePdf(IReadOnlyList<string> pictures)
    {
        string? problem = KillerPdfHandoff.MessageKey(KillerPdfHandoff.MakePdf(pictures));
        if (problem != null) SetCommandError(Loc(problem));
    }

    /// <summary>The selection's paths in list order when every picked item is a picture, else null.</summary>
    internal List<string>? PickedPictures()
    {
        var picked = ResultsList.SelectedItems!.OfType<FileEntry>().ToHashSet();
        if (picked.Count == 0 || picked.Any(e => e.IsDirectory)) return null;
        var paths = ResultsList.Items.OfType<FileEntry>().Where(picked.Contains).Select(e => e.FilePath).ToList();
        return KillerPdfHandoff.AllImages(paths) ? paths : null;
    }

    /// <summary>The tiles in a card's grid item (or a header's buttons), in order.</summary>
    internal static IEnumerable<Button> StripButtons(MenuItem strip) =>
        KillerShot.Shell.ShotCards.ButtonsIn(strip);

    private void AfterMenu(Action action) => Dispatcher.BeginInvoke(action, DispatcherPriority.Background);

    private void InitFilesMenu()
    {
        ResultsList.ContextMenu = new ContextMenu();
        ResultsList.ContextMenuOpening += (_, e) =>
        {
            bool keyboard = e.CursorLeft < 0 && e.CursorTop < 0;
            var seed = keyboard ? ResultsList.SelectedItem as FileEntry
                : ItemUnder(e.OriginalSource as DependencyObject) is { } row ? DataFor(row)
                : ItemUnder(Mouse.DirectlyOver as DependencyObject) is { } over ? DataFor(over) : null;
            ResultsList.ContextMenu = BuildFilesMenu(seed, !keyboard && seed == null);
        };
        ResultsList.PreviewMouseRightButtonDown += (_, e) =>
        {
            if (ItemUnder(e.OriginalSource as DependencyObject) is { } row && DataFor(row) is { } entry
                && !ResultsList.SelectedItems!.Contains(entry))
            {
                ResultsList.SelectedItems.Clear();
                ResultsList.SelectedItems.Add(entry);
            }
        };
    }
}
