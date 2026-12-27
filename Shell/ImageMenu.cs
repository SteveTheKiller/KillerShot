using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using KillerFamily.Controls;
using KillerShot.Controls;
using KillerShot.Editor;
using KillerShot.Services;

namespace KillerShot.Shell;

/// <summary>The Image menu: turn, mirror, resize, add a margin and trim a plain border. On the
/// toolbar's Image button and in the editor's right-click menu.</summary>
public partial class MainWindow
{
    private readonly ContextMenu _imageMenu = ShotCards.Menu();

    private void ImageBtn_Click(object sender, RoutedEventArgs e)
    {
        // The Image card: bring a picture in, then the turns, then the size changes. Resize lists its
        // sizes in a flyout. Every tile dims without a picture open.
        ShotCards.Prepare(_imageMenu);
        _imageMenu.Items.Add(ShotCards.Header(_imageMenu, Loc("Str_Btn_Image")));
        bool has = _doc != null && !Library.IsVisible;
        CardTile Tile(string glyph, string key, string keys, Action action, bool mirror = false) =>
            new(glyph, Loc(key), keys, () => RunImageCommand(action), mirror, has);
        var resize = ImageMenuItems().OfType<MenuItem>().Single(item => Equals(item.Header, Loc("Str_Img_Resize")));
        _imageMenu.Items.Add(ShotCards.Grid(_imageMenu,
            [Tile("\uE77F", "Str_Img_Paste", "Ctrl+V", PasteIntoPicture), Tile("\uE8B9", "Str_Img_InsertFile", "Ctrl+Shift+O", InsertImageFile),
             ShotCards.Flyout("\uE740", Loc("Str_Img_Resize"), "Ctrl+I", ShotCards.RowsOf(resize), has)],
            [Tile("\uE7AD", "Str_Img_RotateLeft", "Ctrl+G", RotateLeft, mirror: true), Tile("\uE7AD", "Str_Img_RotateRight", "Ctrl+H", RotateRight),
             Tile("\uE7A8", "Str_Img_AutoCrop", "Ctrl+T", TrimBorder)],
            [Tile("\uE8AB", "Str_Img_FlipH", "Ctrl+Shift+H", FlipHorizontal) with { Drawing = KillerFamily.Controls.IconDrawing.FlipHorizontal },
             Tile("\uE8CB", "Str_Img_FlipV", "Ctrl+Shift+G", FlipVertical) with { Drawing = KillerFamily.Controls.IconDrawing.FlipVertical },
             Tile("\uE91B", "Str_Img_Margin", "Ctrl+M", PromptMargin)]));
        OpenFlyout(_imageMenu, ImageBtn);
    }

    /// <summary>The menu's commands, built fresh so they follow the language and the picture.</summary>
    private IEnumerable<object> ImageMenuItems()
    {
        bool has = _doc != null && !Library.IsVisible;
        MenuItem Item(string key, Action action, string gesture = "")
        {
            var item = new MenuItem { Header = Loc(key), InputGestureText = gesture, IsEnabled = has };
            item.Click += (_, _) => RunImageCommand(action);
            return item;
        }
        yield return Item("Str_Img_Paste", PasteIntoPicture, "Ctrl+V");
        yield return Item("Str_Img_InsertFile", InsertImageFile, "Ctrl+Shift+O");
        yield return new Separator();
        yield return Item("Str_Img_RotateRight", RotateRight, "Ctrl+H");
        yield return Item("Str_Img_RotateLeft", RotateLeft, "Ctrl+G");
        yield return Item("Str_Img_FlipH", FlipHorizontal, "Ctrl+Shift+H");
        yield return Item("Str_Img_FlipV", FlipVertical, "Ctrl+Shift+G");
        yield return new Separator();
        var resize = new MenuItem { Header = Loc("Str_Img_Resize"), IsEnabled = has, InputGestureText = "Ctrl+I" };
        foreach (int percent in new[] { 50, 75, 150, 200 })
        {
            int p = percent;
            var item = new MenuItem { Header = p.ToString(CultureInfo.CurrentCulture) + "%" };
            item.Click += (_, _) => RunImageCommand(() =>
            {
                if (_doc is not { } document) return;
                ResizeTo(Math.Max(1, (int)Math.Round(document.PixelWidth * p / 100.0)), Math.Max(1, (int)Math.Round(document.PixelHeight * p / 100.0)));
            });
            resize.Items.Add(item);
        }
        resize.Items.Add(new Separator());
        var custom = new MenuItem { Header = Loc("Str_Img_ResizeCustom") };
        custom.Click += (_, _) => PromptResize();
        resize.Items.Add(custom);
        yield return resize;
        yield return Item("Str_Img_Margin", PromptMargin, "Ctrl+M");
        yield return Item("Str_Img_AutoCrop", TrimBorder, "Ctrl+T");
    }

    /// <summary>Runs an Image command from the menu or its key: pending text is committed first,
    /// and a turn or trim of a very large picture that runs out of memory leaves it as it was.</summary>
    private bool RunImageCommand(Action action)
    {
        if (_doc == null || Library.IsVisible || _scenesShown) return false;
        Editor.CommitText();
        try { action(); }
        catch (OutOfMemoryException error) { StatusText.Text = error.Message; }
        return true;
    }

    private void RotateRight() => _doc!.Rotate(clockwise: true);
    private void RotateLeft() => _doc!.Rotate(clockwise: false);
    private void FlipHorizontal() => _doc!.Flip(horizontal: true);
    private void FlipVertical() => _doc!.Flip(horizontal: false);

    private void TrimBorder()
    {
        if (!_doc!.AutoCrop()) StatusText.Text = Loc("Str_Status_NoBorder");
    }

    /// <summary>Ctrl+V on an open picture: the clipboard's picture goes on top as an object.</summary>
    private void PasteIntoPicture()
    {
        if (_doc == null) { PasteAsNewPicture(); return; }
        try
        {
            if (ClipboardImages.FromClipboard() is { } image) Editor.InsertImage(image);
            else StatusText.Text = Loc("Str_Status_NoClipboardImage");
        }
        catch (Exception error) when (error is NotSupportedException or System.IO.IOException) { StatusText.Text = error.Message; }
    }

    /// <summary>Ctrl+Shift+V: the clipboard's picture opens as a new picture of its own.</summary>
    /// <summary>killershot paste: the clipboard's picture opens as a new picture.</summary>
    internal void PasteFromCommandLine() => PasteAsNewPicture();

    private void PasteAsNewPicture()
    {
        try
        {
            if (ClipboardImages.FromClipboard() is not { } image) { StatusText.Text = Loc("Str_Status_NoClipboardImage"); return; }
            if (App.Instance.SetDocument(new KillerShot.Editor.EditorDocument(image)))
            {
                if (_libraryShown || _scenesShown) { _libraryShown = _scenesShown = false; SyncLibraryVisibility(); }
                StatusText.Text = string.Format(Loc("Str_Status_Pasted"), image.PixelWidth, image.PixelHeight);
            }
        }
        catch (Exception error) when (error is NotSupportedException or System.IO.IOException) { StatusText.Text = error.Message; }
    }

    private void InsertImageFile()
    {
        if (!EditorWorkspaceActive) return;
        var document = _doc;
        var state = document.State;
        var dialog = new FileDialog(FileDialogMode.Open) { Title = Loc("Str_Img_InsertFile"), Filter = Loc("Str_Dlg_OpenFilter") };
        if (dialog.ShowDialog(this) != true) return;
        if (!ImageEditIsCurrent(document, state)) return;
        try { Editor.InsertImage(ImageOutput.Load(dialog.FileName)); }
        catch (Exception error) { StatusText.Text = string.Format(Loc("Str_Status_OpenFailed"), error.Message); }
    }

    private void ResizeTo(int width, int height)
    {
        if (_doc == null) return;
        try { _doc.Scale(width, height); }
        catch (ImageTooLargeException error) { StatusText.Text = error.Message; }
    }

    private void PromptResize()
    {
        if (!EditorWorkspaceActive) return;
        Editor.CommitText();
        var document = _doc;
        var state = document.State;
        string current = $"{document.PixelWidth} x {document.PixelHeight}";
        var dialog = new PromptDialog(Loc("Str_Img_ResizeCustom"), Loc("Str_Img_ResizeDetail"), Loc("Str_Img_Resize"), current) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        if (!ImageEditIsCurrent(document, state)) return;
        if (ParseResize(dialog.Text, state.Image.PixelWidth, state.Image.PixelHeight) is { } size) ResizeTo(size.Width, size.Height);
        else StatusText.Text = Loc("Str_Img_Invalid");
    }

    /// <summary>"50%" keeps the shape; "1280 x 720" sets both; "1280" alone keeps the shape too. A number
    /// too big for an int becomes int.MaxValue, so Scale refuses it as too large rather than crashing.</summary>
    internal static (int Width, int Height)? ParseResize(string input, int width, int height)
    {
        string text = input.Trim();
        static int Whole(string digits) => int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : int.MaxValue;
        static int Scaled(double value) => (int)Math.Clamp(Math.Round(value), 1, int.MaxValue);
        if (Regex.Match(text, @"^(\d+(?:[.,]\d+)?)\s*%$") is { Success: true } pct
            && double.TryParse(pct.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double percent) && percent > 0)
            return (Scaled(width * percent / 100), Scaled(height * percent / 100));
        if (Regex.Match(text, @"^(\d+)\s*[xX×*,]\s*(\d+)$") is { Success: true } size)
            return (Whole(size.Groups[1].Value), Whole(size.Groups[2].Value));
        if (Regex.IsMatch(text, @"^\d+$") && Whole(text) is > 0 and int w)
            return (w, Scaled((double)height * w / width));
        return null;
    }

    private void PromptMargin()
    {
        if (!EditorWorkspaceActive) return;
        var document = _doc;
        var state = document.State;
        var color = Editor.Color;
        var dialog = new PromptDialog(Loc("Str_Img_Margin"), Loc("Str_Img_MarginDetail"), Loc("Str_Img_MarginOk"), "20") { Owner = this };
        if (dialog.ShowDialog() != true) return;
        if (!ImageEditIsCurrent(document, state)) return;
        if (!int.TryParse(dialog.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int size) || size < 1 || size > 2000)
        {
            StatusText.Text = Loc("Str_Img_Invalid");
            return;
        }
        try { document.AddMargin(size, color); }
        catch (ImageTooLargeException error) { StatusText.Text = error.Message; }
    }

    private bool ImageEditIsCurrent(EditorDocument document, EditorState state)
    {
        if (EditorWorkspaceActive && ReferenceEquals(_doc, document) && ReferenceEquals(Editor.Document, document)
            && ReferenceEquals(document.State, state)) return true;
        StatusText.Text = Loc("Str_Img_DocumentChanged");
        return false;
    }
}
