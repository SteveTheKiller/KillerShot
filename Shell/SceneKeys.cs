using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

// Space and the numbers on the Scenes page. A click leaves the keyboard on whatever was clicked: a scene, a source, a
// checkbox. The next Space is still for the shutter then. Only a control somebody went to with the keyboard keeps Space.
namespace KillerShot.Shell;

public partial class MainWindow
{
    private object? _reached, _focusBeforeKey;
    private bool _movingKey;

    private void ConnectSceneKeys()
    {
        this.PreviewMouseDown += (_, _) =>
        {
            _reached = null;
            _movingKey = false;
            MarkPlate();
        };
        this.GotKeyboardFocus += (_, _) =>
        {
            // Coming back to the window gives the keyboard to what had it. That is not going there.
            var now = Keyboard.FocusedElement;
            if (_movingKey && !ReferenceEquals(now, _focusBeforeKey)) _reached = now;
            MarkPlate();
        };
        var plate = _scenesPage!.Plate;
        foreach (var part in new Control[] { plate.Timer, plate.Release }) part.LostKeyboardFocus += (_, _) => plate.Marked = null;
        // The lever takes no keyboard from a click. A text box lets go of it, as after a click on the stage.
        plate.Dial.PreviewMouseDown += (_, _) => { if (TypingInField()) _scenesPage.Stage.Focus(); };
    }

    /// <summary>Before anything is done with a key: whether it can take the keyboard to another control.</summary>
    private void NoteKey(Key key)
    {
        _focusBeforeKey = Keyboard.FocusedElement;
        _movingKey = key is Key.Tab or Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown;
    }

    private bool ReachedByKeyboard => _reached != null && ReferenceEquals(_reached, Keyboard.FocusedElement);

    private void MarkPlate()
    {
        var plate = _scenesPage!.Plate;
        plate.Marked = !ReachedByKeyboard ? null : ReferenceEquals(_reached, plate.Timer) ? plate.Timer : ReferenceEquals(_reached, plate.Release) ? plate.Release : null;
    }

    /// <summary>The keyboard is on this page, and not in a text box, an open list, a menu or a card.</summary>
    private bool OnScenesPage => Keyboard.FocusedElement is not { } focused || ReferenceEquals(focused, this)
        || !TypingInField() && focused is not (ComboBox { IsDropDownOpen: true } or ComboBoxItem or MenuItem) && focused is Visual shown && shown.IsDescendantOf(RootGrid);

    private bool SpaceIsFree => OnScenesPage && (!ReachedByKeyboard || ReferenceEquals(_reached, _scenesPage?.Stage));

    /// <summary>A number means nothing to a button or a checkbox. In a closed list it goes to the choice that begins with it.</summary>
    private bool NumbersAreFree => OnScenesPage && !(ReachedByKeyboard && _reached is ComboBox);
}
