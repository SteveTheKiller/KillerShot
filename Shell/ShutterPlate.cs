using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShot.Services;

namespace KillerShot.Shell;

/// <summary>
/// The foot of the Scenes panel: a camera's shutter release, and its self timer's lever. ShutterMetal draws them, and what
/// can be used is a real button and a real slider without a look of their own, for the keyboard and for screen readers.
/// A drawing is made once for a theme, accent and scale, off the window's thread, and kept. The lever's positions between
/// its stops are made ahead one by one, so a count only shows pictures that are there already.
/// </summary>
internal sealed class ShutterPlate : Grid
{
    internal static readonly int[] Stops = [0, 3, 5, 10];
    private const int Steps = 10;   // lever positions for one second

    private static readonly DependencyProperty HeldProperty = DependencyProperty.Register("Held", typeof(bool), typeof(ShutterPlate),
        new PropertyMetadata(false, (plate, _) => ((ShutterPlate)plate).ShowDown()));

    private sealed record Piece(BitmapSource Image, PlatePatch At);

    private sealed class Drawing(PlateLook look, PlateShape shape, double scale)
    {
        internal PlateShape Shape => shape;
        internal double Scale => scale;
        internal readonly ShutterMetal Fast = new(look, shape, scale, Environment.ProcessorCount / 2), Slow = new(look, shape, scale, 1);
        internal Piece? Plate, Pressed;
        internal readonly Piece?[] Levers = new Piece?[Stops[^1] * Steps + 1];
        internal bool Making;
        internal bool Ready => Plate != null && (!shape.HasLever || Levers.Any(l => l != null));

        /// <summary>The lever at a tenth of a second, or as near to it as there is one.</summary>
        internal Piece? Lever(int step)
        {
            for (int off = 0; off < Levers.Length; off++)
            {
                if (step - off >= 0 && Levers[step - off] is { } before) return before;
                if (step + off < Levers.Length && Levers[step + off] is { } after) return after;
            }
            return null;
        }
    }

    private static readonly List<((PlateLook, PlateShape, double) Key, Drawing Drawing)> Kept = [];

    private readonly Face _face;
    private readonly TextBlock[] _figures;
    // Behind everything else: on a slow PC the lever skips a position, and the count itself is never late for it.
    private readonly DispatcherTimer _run = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(40) };
    private readonly Stopwatch _clock = new();
    private PlateLook _look = new(PlateKind.Enamel, 0x1B1B1C, 0xD9D8D2, 0x1FB8A8);
    private PlateShape _shape = PlateShape.Tall;
    private Drawing? _drawing, _shown;
    private double _runFrom, _runTo, _runSeconds;
    private int _delay, _left;
    private bool _counting, _syncing;

    /// <summary>The shutter release.</summary>
    internal Button Release { get; } = new() { Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    /// <summary>The self timer, in seconds.</summary>
    internal Slider Timer { get; } = new()
    {
        Maximum = Stops[^1], SmallChange = 1, LargeChange = 1, IsSnapToTickEnabled = true, IsHitTestVisible = false, Focusable = true,
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Ticks = [.. Stops],
    };
    /// <summary>What the mouse turns the lever on, over the slider.</summary>
    internal FrameworkElement Dial { get; }
    /// <summary>The lever was put on another stop.</summary>
    internal event Action<int>? TimerSet;
    /// <summary>True while nothing should be drawn in the background: a recording needs the processor.</summary>
    internal Func<bool> Busy { get; set; } = () => false;

    /// <summary>The seconds the lever points at.</summary>
    internal double At { get; private set; }
    internal bool Drawn => _drawing is { Ready: true } drawing && ReferenceEquals(drawing, _shown);
    internal IEnumerable<string> Figures => _figures.Select(f => f.Text ?? "");

    private readonly PlateShape? _only;

    /// <param name="words">Whose language the words on the plate are in.</param>
    /// <param name="only">A plate to look at, with nothing on it to use.</param>
    internal ShutterPlate(FrameworkElement words, PlateShape? only = null)
    {
        _only = only;
        Width = (only ?? PlateShape.Tall).Width;
        // Only its words turn around in a right-to-left language.
        FlowDirection = FlowDirection.LeftToRight;
        Controls.PaneEdge.SetIsBar(this, true);
        _face =new Face(this) { IsHitTestVisible = false };
        Dial = new Turner(this) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        Timer.Template = Nothing(typeof(Slider), 6);
        Release.Template = Nothing(typeof(Button), 48);
        NoRing(Timer);
        NoRing(Release);
        Children.Add(_face);
        _figures = [.. Stops.Select(stop =>
        {
            var text = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            text.SetResourceReference(TextBlock.FontFamilyProperty, "UiFont");
            text.SetBinding(FlowDirectionProperty, new Binding("FlowDirection") { Source = words });
            Children.Add(new Border { Child = text, Width = 120, Height = 20, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top });
            return text;
        })];
        if (only == null)
        {
            Children.Add(Timer);
            Children.Add(Dial);
            Children.Add(Release);
        }
        else if (!only.HasLever) foreach (var figure in _figures) figure.Visibility = Visibility.Collapsed;
        Timer.ValueChanged += (_, _) => TimerMoved();
        this.SetBinding(HeldProperty, new Binding("IsPressed") { Source = Release });
        _run.Tick += (_, _) => Turn();
        LayoutUpdated += (_, _) => Fit();
        this.IsVisibleChanged += (_, _) => Fit();
        Shape(false);
        SyncTheme();
    }

    /// <summary>The part somebody went to with the keyboard. A line goes around the lever, wherever it points, or around the
    /// release. The family's ring would be a box around the whole scale and run through its words.</summary>
    internal Control? Marked
    {
        get;
        set { if (ReferenceEquals(field, value)) return; field = value; _face.InvalidateVisual(); }
    }

    private static void NoRing(Control part)
    {
#if WINDOWS
        var none = new Style(typeof(Control));
        none.Setters.Add(new Setter(Control.TemplateProperty,new ControlTemplate(typeof(Control)) { VisualTree = new FrameworkElementFactory(typeof(Border)) }));
        part.FocusVisualStyle = none;
#else
        part.FocusAdorner = new Avalonia.Controls.Templates.FuncTemplate<Avalonia.Controls.Control>(() => new Border { IsHitTestVisible = false });
#endif
    }

    /// <summary>The mark as dots of one pixel with one left out between them, as 98SE and high contrast show the keyboard. A dashed
    /// pen can't do it: Windows rounds its gaps shut.</summary>
    private void DrawDots(DrawingContext dc, double left, double top, double scale)
    {
        double k = _shape.LeverScale, angle = _shape.Angle(At) * Math.PI / 180, wide = 11 * k, narrow = 6.5 * k, far = 42 * k;
        bool round = ReferenceEquals(Marked, Release);
        double lean = Math.Asin((wide - narrow) / far), line = far * Math.Cos(lean);
        double back = wide * (Math.PI + 2 * lean), front = narrow * (Math.PI - 2 * lean), ring = 47 * _shape.ReleaseScale;
        double all = round ? 2 * Math.PI * ring : back + front + 2 * line;
        // A dot is as many whole pixels as the scale has, and the dots share the last bit of space so none meet where they close.
        double dot = Math.Max(1, Math.Round(scale)) / scale;
        int count = (int)(all / (2 * dot));
        var brush = MarkBrush();
        for (int i = 0; i < count; i++)
        {
            double at = i * all / count, x, y;
            if (round) (x, y) = (_shape.ReleaseX + ring * Math.Cos(at / ring), _shape.ReleaseY + ring * Math.Sin(at / ring));
            else
            {
                // Along the lever and across it: around the pivot, down one side, around the knob, up the other.
                double along, across;
                if (at < back) { double turn = Math.PI / 2 - lean + at / wide; (along, across) = (wide * Math.Cos(turn), wide * Math.Sin(turn)); }
                else if (at < back + line) { double way = at - back; (along, across) = (wide * Math.Sin(lean) + way * Math.Cos(lean), -wide * Math.Cos(lean) + way * Math.Sin(lean)); }
                else if (at < back + line + front) { double turn = -Math.PI / 2 + lean + (at - back - line) / narrow; (along, across) = (far + narrow * Math.Cos(turn), narrow * Math.Sin(turn)); }
                else { double way = at - back - line - front; (along, across) = (far + narrow * Math.Sin(lean) - way * Math.Cos(lean), narrow * Math.Cos(lean) + way * Math.Sin(lean)); }
                (x, y) = (_shape.LeverX + along * Math.Cos(angle) - across * Math.Sin(angle), _shape.LeverY + along * Math.Sin(angle) + across * Math.Cos(angle));
            }
            dc.DrawRectangle(brush, null, new Rect(left + Math.Round((x - dot / 2) * scale) / scale, top + Math.Round((y - dot / 2) * scale) / scale, dot, dot));
        }
    }

    private Geometry MarkOutline()
    {
        double k = _shape.LeverScale;
        if (ReferenceEquals(Marked, Release)) return new EllipseGeometry(new Point(_shape.ReleaseX, _shape.ReleaseY), 47 * _shape.ReleaseScale, 47 * _shape.ReleaseScale);
        // A wide end around the pivot, a narrow one around the knob, and the lines that touch both.
        double angle = _shape.Angle(At) * Math.PI / 180, wide = 11 * k, narrow = 6.5 * k, far = 42 * k;
        double ux = Math.Cos(angle), uy = Math.Sin(angle), sin = (wide - narrow) / far, cos = Math.Sqrt(1 - sin * sin);
        Point Touch(double along, double round, int side) =>
            new(_shape.LeverX + ux * along + round * (ux * sin - side * uy * cos), _shape.LeverY + uy * along + round * (uy * sin + side * ux * cos));
        var outline = new StreamGeometry();
        using (StreamGeometryContext line = outline.Open())
        {
            line.BeginFigure(Touch(0, wide, 1), false, true);
            line.ArcTo(Touch(0, wide, -1), new Size(wide, wide), 0, true, SweepDirection.Clockwise, true, false);
            line.LineTo(Touch(far, narrow, -1), true, false);
            line.ArcTo(Touch(far, narrow, 1), new Size(narrow, narrow), 0, false, SweepDirection.Clockwise, true, false);
        }
        outline.Freeze();
        return outline;
    }

    private SolidColorBrush MarkBrush()
    {
        static double Light(uint c)
        {
            static double Of(uint part) { double v = (part & 255) / 255.0; return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4); }
            return .2126 * Of(c >> 16) + .7152 * Of(c >> 8) + .0722 * Of(c);
        }
        double accent = Light(_look.Accent), plate = Light(_look.Plate);
        uint color = (Math.Max(accent, plate) + .05) / (Math.Min(accent, plate) + .05) >= 3 ? _look.Accent : _look.Ink;
        return new SolidColorBrush(Color.FromRgb((byte)(color >> 16), (byte)(color >> 8), (byte)color));
    }

    // Something to click and to have the keyboard, and nothing to see.
    private static ControlTemplate Nothing(Type type, double round)
    {
        var area = new FrameworkElementFactory(typeof(Border));
        area.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        area.SetValue(Border.CornerRadiusProperty, new CornerRadius(round));
        return new ControlTemplate(type) { VisualTree = area };
    }

    /// <summary>The low plate is for a panel without room for the tall one.</summary>
    internal bool Low
    {
        get => _shape == PlateShape.Low;
        set { if (value != Low) Shape(value); }
    }

    private void Shape(bool low)
    {
        _shape = _only ?? (low ? PlateShape.Low : PlateShape.Tall);
        Height = _shape.Height;
        static void Put(FrameworkElement part, double x, double y, double width, double height) =>
            (part.Margin, part.Width, part.Height) = (new Thickness(x, y, 0, 0), width, height);
        // A little more than the collar.
        double r = 48 * _shape.ReleaseScale;
        Put(Release, _shape.ReleaseX - r, _shape.ReleaseY - r, r * 2, r * 2);
        foreach (var part in new[] { Timer, Dial })
            if (low) Put(part, 14, 3, 148, 76); else Put(part, 4, 3, 126, 138);
        (double X, double Y)[] places = low ? [(127, 71), (116.5, 21.5), (88, 11.5), (49, 71)] : [(80, 11), (29.5, 36), (18.5, 72), (80, 133.5)];
        for (int i = 0; i < places.Length; i++)
            ((FrameworkElement)_figures[i].Parent!).Margin = new Thickness(places[i].X - 60, places[i].Y - 10, 0, 0);
        Fit();
        _face.InvalidateVisual();
    }

    // ---- the lever ----

    private static int Nearest(double seconds) => Stops.MinBy(stop => Math.Abs(stop - seconds));

    /// <summary>What the timer is set to and whether there is anything to take a picture of.</summary>
    internal void Sync(int seconds, bool usable)
    {
        _delay = seconds;
        _syncing = true;
        Timer.Value = Nearest(seconds);
        _syncing = false;
        Timer.IsEnabled = Dial.IsEnabled = usable;
        Opacity = usable ? 1 : .5;
        if (!_counting && !_run.IsEnabled) Point(seconds);
        Fit();
    }

    private void TimerMoved()
    {
        if (_syncing) return;
        // It stays put while it runs back.
        int stop = _counting ? Nearest(_delay) : Nearest(Timer.Value);
        if (Timer.Value != stop) { Timer.Value = stop; return; }
        if (stop == _delay || _counting) return;
        _run.Stop();
        _delay = stop;
        Point(stop);
        TimerSet?.Invoke(stop);
    }

    /// <summary>The mouse is at a point of the plate: the lever goes to the stop nearest to it.</summary>
    private bool TurnTo(Point at, bool dragging)
    {
        double x = (at.X - _shape.LeverX) / _shape.LeverScale, y = (at.Y - _shape.LeverY) / _shape.LeverScale, far = Math.Sqrt(x * x + y * y);
        if (!dragging && far is < 9 or > 74) return false;
        double seconds = (_shape.Turn - 90 - Math.Atan2(y, x) * 180 / Math.PI) / 18;
        seconds -= Math.Floor((seconds + 5) / 20) * 20;   // from 5 before Off to 5 after 10
        if (!dragging && seconds is < -2.5 or > 12.5) return false;
        Timer.Value = Nearest(seconds);
        return true;
    }

    private void Point(double seconds)
    {
        seconds = Math.Clamp(Math.Round(seconds * Steps) / Steps, 0, Stops[^1]);
        if (seconds == At) return;
        At = seconds;
        _face.InvalidateVisual();
    }

    /// <summary>The seconds left before the picture. The lever runs back with them, or goes by whole seconds with animations
    /// off.</summary>
    internal void ShowCount(int left)
    {
        _left = left;
        if (left > 0)
        {
            bool first = !_counting;
            _counting = true;
            if (!Controls.Anim.Enabled) { _run.Stop(); Point(left); }
            else if (first) Run(left, 0, left);
        }
        else if (_counting)
        {
            _counting = false;
            // It is wound up again after a picture. Called off, it is just back.
            bool taken = At < .3;
            _run.Stop();
            if (taken && Controls.Anim.Enabled) Run(0, _delay, .25); else Point(_delay);
        }
        ShowDown();
    }

    private void Run(double from, double to, double seconds)
    {
        (_runFrom, _runTo, _runSeconds) = (from, to, seconds);
        _clock.Restart();
        _run.Start();
        Turn();
    }

    private void Turn()
    {
        double done = Math.Min(1, _clock.Elapsed.TotalSeconds / _runSeconds);
        if (done == 1) _run.Stop();
        double at = _runFrom + (_runTo - _runFrom) * done;
        // Never past the number on the stage, whichever of the two is late.
        Point(_counting ? Math.Clamp(at, _left - 1, _left) : at);
    }

    private bool _down;

    private void ShowDown()
    {
        bool down = _counting || (bool)GetValue(HeldProperty)!;
        if (down == _down) return;
        _down = down;
        _face.InvalidateVisual();
    }

    // ---- the drawing ----

    /// <summary>The theme, the accent or the language changed.</summary>
    internal void SyncTheme()
    {
        static uint Of(string key, uint other) => Application.Current?.TryFindResource(key) is SolidColorBrush { Color: var c } ? (uint)(c.R << 16 | c.G << 8 | c.B) : other;
        uint accent = Of("AccentFillBrush", Of("PrimaryBrush", 0x1FB8A8)), text = Of("TextBrush", 0xF2F2F2);
        _look = SystemParameters.HighContrast ? new(PlateKind.Flat, Of("BackgroundBrush", 0), text, accent) : ThemeManager.Current switch
        {
            Services.Theme.SE98 => new(PlateKind.Flat, Of("PaneBrush", 0xC0C0C0), 0, accent, Bevel: true),
            Services.Theme.Light => new(PlateKind.Satin, 0xD3D2CC, 0x24231C, accent),
            Services.Theme.Dark => new(PlateKind.Enamel, 0x1B1B1C, 0xD9D8D2, accent),
            Services.Theme.Black => new(PlateKind.Enamel, 0x111112, 0xD9D8D2, accent),
            Services.Theme.TrashPolka => new(PlateKind.Enamel, 0x0B0A0A, 0xE4DFD2, accent, Dots: true),
            _ => new(PlateKind.Enamel, Of("MenuBackgroundBrush", 0x1B1B1C), text, accent),
        };
        if (_look.Kind != PlateKind.Flat)
        {
            static uint Number(Color c) => (uint)(c.R << 16 | c.G << 8 | c.B);
            // A raised piece, with the edges a tool bar of this color has.
            var (light, dark) = Controls.PaneEdge.On(this, new SolidColorBrush(Color.FromRgb((byte)(_look.Plate >> 16), (byte)(_look.Plate >> 8), (byte)_look.Plate)));
            _look = _look with { EdgeLight = Number(light), EdgeDark = Number(dark) };
        }
        var ink = new SolidColorBrush(Color.FromRgb((byte)(_look.Ink >> 16), (byte)(_look.Ink >> 8), (byte)_look.Ink));
        for (int i = 0; i < Stops.Length; i++)
        {
            _figures[i].Foreground = ink;
            _figures[i].FontSize = _look.Bevel ? 11 : 10;
            _figures[i].Text = i == 0 ? LocaleManager.Loc("Str_CS_Off")
                : i < Stops.Length - 1 ? Stops[i].ToString(CultureInfo.CurrentCulture)
                : string.Format(CultureInfo.CurrentCulture, LocaleManager.Loc("Str_Scene_Seconds"), Stops[i]);
        }
        Fit();
        _face.InvalidateVisual();
    }

    /// <summary>Sees to it that there is a drawing for the screen's own pixels.</summary>
    private void Fit()
    {
        if (!Seen || !_face.Place(out double scale)) return;
        var key = (_look, _shape, Math.Round(scale, 3));
        int at = Kept.FindIndex(k => k.Key == key);
        var kept = at >= 0 ? Kept[at] : (Key: key, Drawing: new Drawing(_look, _shape, key.Item3));
        if (at != 0)
        {
            if (at > 0) Kept.RemoveAt(at);
            Kept.Insert(0, kept);
            if (Kept.Count > 6) Kept.RemoveAt(6);
        }
        if (!ReferenceEquals(_drawing, kept.Drawing))
        {
            _drawing = kept.Drawing;
            if (_drawing.Ready) Show(_drawing);
        }
        Make(_drawing);
    }

    private void Show(Drawing drawing)
    {
        if (!ReferenceEquals(drawing, _drawing)) return;
        _shown = drawing;
        _face.InvalidateVisual();
    }

    private bool Seen =>
#if WINDOWS
        IsVisible;
#else
        IsEffectivelyVisible;
#endif

    private async void Make(Drawing drawing)
    {
        if (drawing.Making) return;
        drawing.Making = true;
        try
        {
            static Piece Of(PlatePatch p)
            {
                var image = BitmapSource.Create(p.Width, p.Height, 96, 96, PixelFormats.Bgra32, null, p.Pixels, p.Width * 4);
                image.Freeze();
                // The bytes are in the picture now.
                return new Piece(image, p with { Pixels = [] });
            }
            // What shows now, then the rest of what a hand can set.
            drawing.Plate ??= Of(await Task.Run(drawing.Fast.Plate));
            foreach (int stop in Stops.OrderByDescending(stop => stop == Nearest(At)))
            {
                if (!drawing.Shape.HasLever || drawing.Levers[stop * Steps] != null) continue;
                drawing.Levers[stop * Steps] = Of(await Task.Run(() => drawing.Fast.Lever(stop)));
                Show(drawing);
            }
            // Only something new is shown. Showing lays the window out again, and that comes back here.
            if (!drawing.Shape.HasLever) Show(drawing);
            if (drawing.Pressed == null && drawing.Shape.HasRelease)
            {
                drawing.Pressed = Of(await Task.Run(drawing.Fast.Pressed));
                Show(drawing);
            }
            // The whole seconds, then the halves, then the tenths: a count that starts before they are all there goes evenly too.
            foreach (int stride in new[] { Steps, Steps / 2, 1 })
                for (int step = 0; step < drawing.Levers.Length; step += stride)
                {
                    if (drawing.Levers[step] != null) continue;
                    if (!drawing.Shape.HasLever ||!ReferenceEquals(drawing, _drawing) || !Seen || Busy()) return;
                    double seconds = (double)step / Steps;
                    drawing.Levers[step] = Of(await Task.Run(() => drawing.Slow.Lever(seconds)));
                }
        }
        finally { drawing.Making = false; }
    }

    /// <summary>Shows the drawing, one of its pixels on one of the screen's.</summary>
    private sealed class Face :
#if WINDOWS
        FrameworkElement
#else
        KillerShot.Linux.DrawnSurface
#endif
    {
        private readonly ShutterPlate _plate;
        private double _left, _top;   // from here to the screen's next whole pixel

        internal Face(ShutterPlate plate)
        {
            _plate = plate;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        }

        /// <summary>Where the plate is on the screen's pixels, and how many of them it has for one of the window's units.</summary>
        internal bool Place(out double scale)
        {
            scale = 0;
            if (PresentationSource.FromVisual(this) is not { RootVisual: Visual root } source || source.CompositionTarget is not { } screen) return false;
            var toRoot = this.TransformToAncestor(root);
            var device = screen.TransformToDevice;
            Point from = device.Transform(toRoot.Transform(new Point(0, 0))), next = device.Transform(toRoot.Transform(new Point(1, 1)));
            double across = next.X - from.X, down = next.Y - from.Y;
            scale = Math.Abs(across);
            if (scale < .1 || Math.Abs(down) < .1) return false;
            double left = (Math.Round(from.X) - from.X) / across, top = (Math.Round(from.Y) - from.Y) / down;
            if (Math.Abs(left - _left) > .001 || Math.Abs(top - _top) > .001)
            {
                (_left, _top) = (left, top);
                InvalidateVisual();
            }
            return true;
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (_plate._shown is not { Ready: true } drawing || drawing.Shape != _plate._shape)
            {
                uint c = _plate._look.Plate;
                var plain = new SolidColorBrush(Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c));
                dc.DrawRectangle(plain, null, new Rect(0, 0, _plate._shape.Width, _plate._shape.Height));
                return;
            }
            void Put(Piece? piece)
            {
                if (piece is not { Image: var image, At: var at }) return;
                dc.DrawImage(image, new Rect(_left + at.X / drawing.Scale, _top + at.Y / drawing.Scale, at.Width / drawing.Scale, at.Height / drawing.Scale));
            }
            Put(drawing.Plate);
            Put(drawing.Lever((int)Math.Round(_plate.At * Steps)));
            if (_plate._down) Put(drawing.Pressed);
            if (_plate.Marked != null && _plate._look.Kind == PlateKind.Flat) _plate.DrawDots(dc, _left, _top, drawing.Scale);
            else if (_plate.Marked != null) dc.DrawGeometry(null, new Pen(_plate.MarkBrush(), 1.5), _plate.MarkOutline());
        }
    }

    /// <summary>Takes the mouse for the lever: a click by a number, or a drag around the scale.</summary>
    private sealed class Turner(ShutterPlate plate) :
#if WINDOWS
        FrameworkElement
#else
        KillerShot.Linux.DrawnSurface
#endif
    {
        private bool _turning;

        // Without a surface WPF finds nothing here to click on.
        protected override void OnRender(DrawingContext dc) => dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (!plate.TurnTo(e.GetPosition(plate), dragging: false)) return;
            _turning = true;
            CaptureMouse();
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_turning) plate.TurnTo(e.GetPosition(plate), dragging: true);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (!_turning) return;
            _turning = false;
            ReleaseMouseCapture();
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            _turning = false;
        }
    }
}
