using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KillerShot.Scenes;

namespace KillerShot.Shell;

/// <summary>Holds its child at 16 by 9, as large as fits and in the middle.</summary>
internal sealed class StageFrame : Decorator
{
    private static Size Fit(Size room)
    {
        double width = Math.Min(room.Width, room.Height * 16 / 9);
        return double.IsFinite(width) ? new Size(width, width * 9 / 16) : new Size(640, 360);
    }

    protected override Size MeasureOverride(Size room)
    {
        var size = Fit(room);
        Child?.Measure(size);
        return size;
    }

    protected override Size ArrangeOverride(Size room)
    {
        var size = Fit(room);
        Child?.Arrange(new Rect(new Point((room.Width - size.Width) / 2, (room.Height - size.Height) / 2), size));
        return room;
    }
}

/// <summary>
/// Lies over the live picture: the outline and handles of the selected source, and what a source
/// has to say while it has no picture. Sources are dragged and resized here. What is dragged is the
/// place a source has, so a whole picture in a wider place can be caught beside the picture too.
/// </summary>
internal sealed class SceneStage :
#if WINDOWS
    FrameworkElement
#else
    KillerShot.Linux.DrawnSurface
#endif
{
    private const double HandleSize = 9, HandleReach = 8;

    private Scene? _scene;
    private string? _selected;
    private SceneSource? _dragged;
    private (int X, int Y) _handle;
    private bool _resizing, _moved;
    private Point _from;
    private SceneRect _was;

    internal event Action<string?>? Selected;
    /// <summary>The selected source is being dragged or resized.</summary>
    internal event Action? Moved;
    internal event Action<SceneSource>? Activated;
    /// <summary>What to write over a source that shows nothing, or null when it is fine.</summary>
    internal Func<SceneSource, string?> MessageOf { get; set; } = _ => null;

    internal SceneStage()
    {
        Focusable = true;
        FocusVisualStyle = null;
        ClipToBounds = false;
        // The picture is never mirrored for a right-to-left language.
        FlowDirection = FlowDirection.LeftToRight;
    }

    internal void Show(Scene? scene, string? selected)
    {
        _scene = scene;
        _selected = selected;
        InvalidateVisual();
    }

    private SceneSource? Current => _scene?.Sources.Find(s => s.Id == _selected);

    private Rect RectOf(SceneRect place) => new(place.X * ActualWidth, place.Y * ActualHeight, place.Width * ActualWidth, place.Height * ActualHeight);

    protected override void OnRender(DrawingContext draw)
    {
        // Something to catch the mouse with, past the edge as well: a source can reach over it.
        draw.DrawRectangle(Brushes.Transparent, null, new Rect(-HandleSize, -HandleSize, ActualWidth + HandleSize * 2, ActualHeight + HandleSize * 2));
        if (_scene == null) return;
        foreach (var source in _scene.Sources.Where(s => s.Visible))
            if (MessageOf(source) is { } message)
            {
                // The live picture is under this one, so whatever is in front of the source is left out of its message.
                Geometry open = new RectangleGeometry(RectOf(source.Place));
                foreach (var front in _scene.InFrontOf(source).Where(s => MessageOf(s) == null))
                    open = new CombinedGeometry(GeometryCombineMode.Exclude, open, OutlineOf(front));
                draw.PushClip(open);
                DrawMessage(draw, RectOf(source.Place), source.Kind, message);
                draw.Pop();
            }
        if (Current is not { } current) return;
        var accent = TryFindResource("SelectionAccent") as Brush ?? Brushes.White;
        var box = RectOf(current.Place);
        draw.DrawRectangle(null, new Pen(accent, 1.5), box);
        foreach (var (x, y) in Handles())
            draw.DrawRectangle(Brushes.White, new Pen(accent, 1.5), Square(HandleAt(box, x, y), HandleSize));
    }

    /// <summary>The shape a source is cut to, as SceneCompositor draws it.</summary>
    private Geometry OutlineOf(SceneSource source)
    {
        var box = RectOf(source.Place);
        double small = Math.Min(box.Width, box.Height), round = source.Shape == SourceShape.Rounded ? small * SceneCompositor.Rounding : 0;
        return source.Shape == SourceShape.Circle
            ? new EllipseGeometry(new Point(box.Left + box.Width / 2, box.Top + box.Height / 2), small / 2, small / 2)
            : new RectangleGeometry(box, round, round);
    }

    private void DrawMessage(DrawingContext draw, Rect box, SourceKind kind, string message)
    {
        draw.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x23, 0x26, 0x2A)), new Pen(new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF)), 1) { DashStyle = new DashStyle([4, 3], 0) }, Rect.Inflate(box, -0.5, -0.5));
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var ink = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEA));
        var glyph = new FormattedText(((char)SceneArt.GlyphOf(kind)).ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe MDL2 Assets"), 22, ink, dpi);
        var font = TryFindResource("UiFont") as FontFamily ?? new FontFamily("Segoe UI");
        var text = new FormattedText(message, CultureInfo.CurrentUICulture, Services.LayoutDirection.Current, new Typeface(font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 12, ink, dpi)
        {
            MaxTextWidth = Math.Max(1, box.Width - 12), TextAlignment = TextAlignment.Center, Trimming = TextTrimming.CharacterEllipsis,
        };
        double height = glyph.Height + 6 + text.Height, top = box.Top + (box.Height - height) / 2;
        // A small place has room for the icon alone. The panel says the rest.
        if (box.Height >= height + 8 && box.Width >= 80)
        {
            draw.DrawText(glyph, new Point(box.Left + (box.Width - glyph.Width) / 2, top));
            draw.DrawText(text, new Point(box.Left + 6, top + glyph.Height + 6));
        }
        else draw.DrawText(glyph, new Point(box.Left + (box.Width - glyph.Width) / 2, box.Top + (box.Height - glyph.Height) / 2));
    }

    private static IEnumerable<(int X, int Y)> Handles()
    {
        for (int y = -1; y <= 1; y++)
            for (int x = -1; x <= 1; x++)
                if (x != 0 || y != 0) yield return (x, y);
    }

    private static Point HandleAt(Rect box, int x, int y) => new(box.Left + box.Width * (x + 1) / 2, box.Top + box.Height * (y + 1) / 2);
    private static Rect Square(Point middle, double size) => new(middle.X - size / 2, middle.Y - size / 2, size, size);

    private (int X, int Y)? HandleUnder(Point at)
    {
        if (Current is not { } current) return null;
        var box = RectOf(current.Place);
        // Corners first, because on a small source they overlap the sides.
        foreach (var (x, y) in Handles().OrderByDescending(h => Math.Abs(h.X) + Math.Abs(h.Y)))
            if (Square(HandleAt(box, x, y), HandleReach * 2).Contains(at)) return (x, y);
        return null;
    }

    private SceneSource? SourceUnder(Point at) => _scene?.Sources.FindLast(s => s.Visible && RectOf(s.Place).Contains(at));

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        var at = e.GetPosition(this);
        var handle = HandleUnder(at);
        var source = handle != null ? Current : SourceUnder(at);
        if (source?.Id != _selected) Selected?.Invoke(source?.Id);
        e.Handled = true;
        if (source == null) return;
        if (e.ClickCount == 2 && handle == null) { Activated?.Invoke(source); return; }
        (_dragged, _from, _was, _moved) = (source, at, source.Place, false);
        _resizing = handle != null;
        _handle = handle ?? default;
        CaptureMouse();
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonDown(e);
        Focus();
        var source = SourceUnder(e.GetPosition(this));
        if (source?.Id != _selected) Selected?.Invoke(source?.Id);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var at = e.GetPosition(this);
        if (_dragged == null || !IsMouseCaptured)
        {
            Cursor = HandleUnder(at) is { } over ? CursorOf(over) : SourceUnder(at) != null ? Cursors.SizeAll : Cursors.Arrow;
            return;
        }
        // A click that trembles is still a click.
        if (!_moved && (at - _from).Length < 3) return;
        _moved = true;
        double dx = (at.X - _from.X) / ActualWidth, dy = (at.Y - _from.Y) / ActualHeight;
        bool snap = (Keyboard.Modifiers & ModifierKeys.Control) == 0, free = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        _dragged.Place = _resizing ? StageDrag.Resize(_was, _handle.X, _handle.Y, dx, dy, !free, snap) : StageDrag.Move(_was, dx, dy, snap);
        InvalidateVisual();
        Moved?.Invoke();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _dragged = null;
    }

    /// <summary>Puts a source back where it was when the drag began. False when nothing is being dragged.</summary>
    internal bool CancelDrag()
    {
        if (_dragged is not { } source) return false;
        source.Place = _was;
        ReleaseMouseCapture();
        InvalidateVisual();
        Moved?.Invoke();
        return true;
    }

    private static Cursor CursorOf((int X, int Y) handle) =>
        handle.X == 0 ? Cursors.SizeNS : handle.Y == 0 ? Cursors.SizeWE : handle.X == handle.Y ? Cursors.SizeNWSE : Cursors.SizeNESW;

    protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new System.Windows.Automation.Peers.FrameworkElementAutomationPeer(this);
}
