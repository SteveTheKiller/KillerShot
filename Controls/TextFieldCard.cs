using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KillerFamily.Controls;
using KillerShot.Services;
using KillerShot.Shell;

namespace KillerShot.Controls;

/// <summary>
/// Every text box's right-click card, as in KillerNotes (Controls/TextFieldCard.cs): Cut, Copy, Paste, Undo, Redo
/// and Select all as tiles on the family card rules (ShotCards), in place of WPF's stock menu or plain rows.
/// Class handlers reach every TextBox and PasswordBox, the ones built in code and in dialogs too. A box gets the
/// card when it has no menu of its own or carries the app's TextInputContextMenu (Controls.xaml, tagged here).
/// The card is filled as it opens, so a tile shows only when its command can run, and a tile hands the caret
/// back to its box before it acts.
/// </summary>
internal static class TextFieldCard
{
    /// <summary>The Tag on a menu this class fills (Controls.xaml TextInputContextMenu carries it too).</summary>
    internal const string Tag = "TextFieldCard";

    private static bool _registered;

    internal static void Register()
    {
        if (_registered) return;
        _registered = true;
#if !(NET48 || WINDOWS)
        // PasswordBox is a TextBox here. Tunneling handlers attach the card before Avalonia routes the
        // context request, which then opens it; the request itself fills it.
        Avalonia.Input.InputElement.PointerPressedEvent.AddClassHandler<TextBox>((box, e) =>
        {
            if (e.GetCurrentPoint(box).Properties.IsRightButtonPressed) Assign(box);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        Avalonia.Input.InputElement.KeyDownEvent.AddClassHandler<TextBox>((box, e) =>
        {
            if (e.Key == Key.Apps || e.Key == Key.F10 && e.KeyModifiers == Avalonia.Input.KeyModifiers.Shift) Assign(box);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        Avalonia.Controls.Control.ContextRequestedEvent.AddClassHandler<TextBox>((box, _) => Fill(box),
            Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
#else
        foreach (var type in new[] { typeof(TextBox), typeof(PasswordBox) })
        {
            // Before the stock editor menu: a pointer or keyboard request assigns the card first.
            EventManager.RegisterClassHandler(type, UIElement.PreviewMouseRightButtonDownEvent,
                new MouseButtonEventHandler((sender, _) => Assign(sender)), handledEventsToo: true);
            EventManager.RegisterClassHandler(type, Keyboard.PreviewKeyDownEvent,
                new KeyEventHandler((sender, e) =>
                {
                    if (OpensCard(e.Key, e.SystemKey, Keyboard.Modifiers)) Assign(sender);
                }), handledEventsToo: true);
            EventManager.RegisterClassHandler(type, FrameworkElement.ContextMenuOpeningEvent,
                new ContextMenuEventHandler((sender, _) => Fill(sender)), handledEventsToo: true);
        }
#endif
    }

    /// <summary>The Apps key or Shift+F10. WPF reports F10 as Key.System with the F10 in SystemKey.</summary>
    internal static bool OpensCard(Key key, Key systemKey, ModifierKeys modifiers) =>
        key == Key.Apps || (key == Key.System ? systemKey : key) == Key.F10 && modifiers == ModifierKeys.Shift;

    private static void Assign(object sender)
    {
        if (sender is Control box && box.ContextMenu == null)
        {
            box.ContextMenu = new ContextMenu { Tag = Tag };
#if !(NET48 || WINDOWS)
            box.ContextFlyout = null;   // the theme's stock Cut, Copy, Paste flyout would open too
#endif
        }
    }

    private static void Fill(object sender)
    {
        if (sender is Control { ContextMenu: ContextMenu { Tag: Tag } menu } box) Fill(menu, box);
    }

    /// <summary>Fills a text box's card for the box as it is now, for the opening card and the self-tests.</summary>
    internal static ContextMenu Fill(ContextMenu menu, Control box)
    {
#if NET48 || WINDOWS
        var commands = new System.Collections.Generic.Dictionary<string, (Action Run, bool Can)>();
        foreach (var (id, command) in new[] { ("cut", ApplicationCommands.Cut), ("copy", ApplicationCommands.Copy),
            ("paste", ApplicationCommands.Paste), ("undo", ApplicationCommands.Undo), ("redo", ApplicationCommands.Redo),
            ("selectall", ApplicationCommands.SelectAll) })
            commands[id] = (() => command.Execute(null, box), command.CanExecute(null, box));
#else
        // A menu looks colors up through its box here. The search box hides its own edge with see-through ones, and the
        // card's icons went with it, so the card takes the app's color for each one its box has replaced.
        menu.Resources.Clear();
        foreach (object key in box.Resources.Keys)
            if (Application.Current?.TryFindResource(key) is { } color) menu.Resources[key] = color;
        // Avalonia's box does the edits itself and says which can run.
        var text = (TextBox)box;
        var commands = new System.Collections.Generic.Dictionary<string, (Action Run, bool Can)>
        {
            ["cut"] = (text.Cut, text.CanCut), ["copy"] = (text.Copy, text.CanCopy), ["paste"] = (text.Paste, text.CanPaste),
            ["undo"] = (text.Undo, text.CanUndo), ["redo"] = (text.Redo, text.CanRedo),
            ["selectall"] = (text.SelectAll, !string.IsNullOrEmpty(text.Text)),
        };
#endif
        CardTile Act(string id, string glyph, string caption, string keys) =>
            new(glyph, LocaleManager.Loc(caption), keys, () => { box.Focus(); commands[id].Run(); },
                Enabled: commands[id].Can) { Id = id };
        ShotCards.Prepare(menu).Tag = Tag;
        // Only the commands that can run show: with nothing selected the card is Paste and Select all, never
        // two dimmed tiles. Undo and Redo show once the box has an edit to take back or redo.
        menu.Items.Add(ShotCards.Grid(menu, new[]
        {
            Act("cut", "", "Str_Ctx_Cut", "Ctrl+X"),
            Act("copy", "", "Str_Ctx_Copy", "Ctrl+C"),
            Act("paste", "", "Str_Ctx_Paste", "Ctrl+V"),
            Act("undo", "", "Str_Btn_Undo", "Ctrl+Z"),
            Act("redo", "", "Str_Btn_Redo", "Ctrl+Y"),
            Act("selectall", "", "Str_Ctx_SelectAll", "Ctrl+A"),
        }.Where(t => t.Enabled)));
        return menu;
    }
}
