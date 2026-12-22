using System.Windows;
using AvDrawingContext = Avalonia.Media.DrawingContext;
using AvMatrix = Avalonia.Matrix;
using AvPoint = Avalonia.Point;

namespace KillerShot.Controls;

/// <summary>
/// The cover flow's Linux scene. Avalonia has no 3D, so each card is projected here with the same
/// camera the Windows Viewport3D uses: turned about the vertical axis, moved into place, seen from
/// CameraDistance with the horizontal field of view UpdateCamera works out. The projected corners
/// give a perspective matrix that Skia draws the card's own drawing through, so the pictures get the
/// same foreshortening as on Windows rather than a flat skew. Cards are drawn back to front, and a
/// point hits the nearest card whose projected face holds it.
/// </summary>
internal sealed partial class CoverFlow
{
    private double _aim = .50, _fieldOfView = 60;

    private sealed class Card
    {
        public required DrawingGroup Face { get; init; }
        public required DrawingGroup Reflection { get; init; }
        public required double Width { get; init; }
        public required double Height { get; init; }
        public double Angle, X, Z;
    }

    /// <summary>The layer the cards are drawn on. The kit's drawn base hands OnRender its WPF-shaped
    /// context, which cannot draw a drawing through a perspective matrix, so the scene is one child
    /// visual that takes Avalonia's own context. It covers the control and lets the pointer through.</summary>
    private sealed class Scene(CoverFlow owner) : Avalonia.Controls.Control
    {
        public override void Render(AvDrawingContext context) => owner.DrawScene(context);
    }

    private Scene? _scene;

    private void InitScene()
    {
        _aim = _viewCenterY;
        _scene = new Scene(this) { IsHitTestVisible = false };
        VisualChildren.Add(_scene);
        // The flow hears ThumbnailReady only once it is loaded, and Avalonia loads it later than WPF does,
        // so a picture that finished first would keep its gray card. Once the shared Loaded handler has
        // subscribed, the cards are built again from what the cache already holds.
        Loaded += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(RefreshCards, Avalonia.Threading.DispatcherPriority.Background);
    }

    private void Redraw() => _scene?.InvalidateVisual();

    // ---- layout ----

    private void RefreshPhotoShadow()
    {
        double strength = TryFindResource("PaneShadowOpacity") is double opacity ? opacity : 0;
        Effect = _items.Count == 0 || SystemParameters.HighContrast || strength <= 0 ? null
            : new Avalonia.Media.DropShadowEffect
            {
                Color = Avalonia.Media.Colors.Black, BlurRadius = 14, OffsetX = 0, OffsetY = 3,
                Opacity = Math.Clamp(strength * .55, 0, .45),
            };
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = new Size(double.IsInfinity(availableSize.Width) ? 400 : availableSize.Width,
            double.IsInfinity(availableSize.Height) ? 220 : availableSize.Height);
        _scene?.Measure(size);
        return size;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        int before = Window;
        UpdateCamera(finalSize);
        _scene?.Arrange(new Rect(finalSize));
        // A wider carousel (a maximized window) needs more pictures on each side to reach its ends.
        if (Window > before) Avalonia.Threading.Dispatcher.UIThread.Post(Rebuild, Avalonia.Threading.DispatcherPriority.Render);
        return finalSize;
    }

    private void ApplyCamera(double aim, double? fieldOfView)
    {
        _aim = aim;
        if (fieldOfView is double fov) _fieldOfView = fov;
        Redraw();
    }

    // ---- cards ----

    private void RemoveCard(Card card) => Redraw();

    private Card CreateCard(int index)
    {
        var (shared, w, h) = CardFace(_items[index]);
        var face = (DrawingGroup)Direct(shared);
        // The reflection: the picture upside down beneath the floor line, fading out as it goes
        // down and gone halfway, so the edge of the view never cuts it off.
        var reflection = new DrawingGroup
        {
            OpacityMask = new Avalonia.Media.LinearGradientBrush
            {
                StartPoint = new Avalonia.RelativePoint(0, 0, Avalonia.RelativeUnit.Relative),
                EndPoint = new Avalonia.RelativePoint(0, 1, Avalonia.RelativeUnit.Relative),
                GradientStops =
                {
                    new Avalonia.Media.GradientStop(Avalonia.Media.Color.FromArgb(0, 0, 0, 0), .5),
                    new Avalonia.Media.GradientStop(Avalonia.Media.Color.FromArgb(110, 0, 0, 0), 1),
                },
            },
        };
        reflection.Children.Add(face);
        Redraw();
        return new Card { Face = face, Reflection = reflection, Width = w, Height = h };
    }

    /// <summary>
    /// The card drawing with its pictures drawn directly. A card is built in model units, about 1.6 by
    /// 1, and Skia renders a tile brush into a surface the size of the shape it fills, so an image or
    /// drawing brush over the card would be painted at two pixels by one and stretched back up: every
    /// picture would come out as its average color. A rectangle a stretched image brush fills becomes
    /// that image over the rectangle, and a rectangle a stretched drawing brush fills becomes the
    /// drawing moved onto it, so the pictures go through the perspective at full size.
    /// </summary>
    private static Avalonia.Media.Drawing Direct(Avalonia.Media.Drawing drawing)
    {
        switch (drawing)
        {
            case Avalonia.Media.DrawingGroup group:
            {
                var copy = new DrawingGroup
                {
                    Transform = group.Transform, Opacity = group.Opacity, OpacityMask = group.OpacityMask, ClipGeometry = group.ClipGeometry,
                };
                foreach (var child in group.Children) copy.Children.Add(Direct(child));
                return copy;
            }
            case Avalonia.Media.GeometryDrawing { Pen: null, Geometry: Avalonia.Media.RectangleGeometry { RadiusX: 0, RadiusY: 0, Transform: null } shape } fill
                when shape.Rect is { Width: > 0, Height: > 0 } area:
                if (fill.Brush is Avalonia.Media.ImageBrush { Stretch: Avalonia.Media.Stretch.Fill, TileMode: Avalonia.Media.TileMode.None, Opacity: 1, Transform: null, Source: Avalonia.Media.IImage image })
                    return new Avalonia.Media.ImageDrawing { ImageSource = image, Rect = area };
                if (fill.Brush is Avalonia.Media.DrawingBrush { Stretch: Avalonia.Media.Stretch.Fill, TileMode: Avalonia.Media.TileMode.None, Opacity: 1, Transform: null, Drawing: { } inner }
                    && inner.GetBounds() is { Width: > 0, Height: > 0 } bounds)
                    return new DrawingGroup
                    {
                        Transform = new Avalonia.Media.MatrixTransform(AvMatrix.CreateTranslation(-bounds.X, -bounds.Y)
                            * AvMatrix.CreateScale(area.Width / bounds.Width, area.Height / bounds.Height) * AvMatrix.CreateTranslation(area.X, area.Y)),
                        Children = { Direct(inner) },
                    };
                return drawing;
            default:
                return drawing;
        }
    }

    private void PlaceCard(Card card, double angle, double x, double z)
    {
        card.Angle = angle;
        card.X = x;
        card.Z = z;
        Redraw();
    }

    /// <summary>Drawing sorts the cards itself, every frame.</summary>
    private static void OrderCards() { }

    private void DrawScene(AvDrawingContext dc)
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0) return;
        foreach (var (_, card) in _cards.OrderByDescending(kv => Math.Abs(kv.Key - _position)))
        {
            double w = card.Width, h = card.Height;
            // The face stands on the floor from 0 up to h; the reflection hangs from 0 down to -h,
            // with the drawing's top at the bottom so it mirrors the picture above it.
            Draw(dc, card.Reflection, w, h, Project(card, -w / 2, -h), Project(card, w / 2, -h), Project(card, w / 2, 0), Project(card, -w / 2, 0));
            Draw(dc, card.Face, w, h, Project(card, -w / 2, h), Project(card, w / 2, h), Project(card, w / 2, 0), Project(card, -w / 2, 0));
        }
    }

    /// <summary>A point on a card, in model units from its foot, as it lands in the control.</summary>
    private AvPoint Project(Card card, double modelX, double modelY)
    {
        double turn = card.Angle * Math.PI / 180;
        double x = modelX * Math.Cos(turn) + card.X;
        double z = -modelX * Math.Sin(turn) + card.Z;
        double depth = Math.Max(.05, CameraDistance - z);
        double focal = Bounds.Width / 2 / Math.Tan(_fieldOfView * Math.PI / 360);
        return new AvPoint(Bounds.Width / 2 + x / depth * focal, Bounds.Height / 2 - (modelY - _aim) / depth * focal);
    }

    /// <summary>Draws a w by h drawing so its corners land on the four points given, top left first
    /// and clockwise.</summary>
    private static void Draw(AvDrawingContext dc, DrawingGroup drawing, double w, double h, AvPoint topLeft, AvPoint topRight, AvPoint bottomRight, AvPoint bottomLeft)
    {
        if (w <= 0 || h <= 0) return;
        var map = AvMatrix.CreateScale(1 / w, 1 / h) * SquareToQuad(topLeft, topRight, bottomRight, bottomLeft);
        using (dc.PushTransform(map)) drawing.Draw(dc);
    }

    /// <summary>The projective map of the unit square onto a quad: (0,0), (1,0), (1,1) and (0,1)
    /// go to the four corners in order (Heckbert, Fundamentals of Texture Mapping, 1989).</summary>
    private static AvMatrix SquareToQuad(AvPoint p0, AvPoint p1, AvPoint p2, AvPoint p3)
    {
        double sx = p0.X - p1.X + p2.X - p3.X, sy = p0.Y - p1.Y + p2.Y - p3.Y;
        if (Math.Abs(sx) < 1e-9 && Math.Abs(sy) < 1e-9)
            return new AvMatrix(p1.X - p0.X, p1.Y - p0.Y, 0, p3.X - p0.X, p3.Y - p0.Y, 0, p0.X, p0.Y, 1);
        double dx1 = p1.X - p2.X, dx2 = p3.X - p2.X, dy1 = p1.Y - p2.Y, dy2 = p3.Y - p2.Y;
        double den = dx1 * dy2 - dx2 * dy1;
        if (Math.Abs(den) < 1e-12) return AvMatrix.Identity;
        double g = (sx * dy2 - dx2 * sy) / den, k = (dx1 * sy - sx * dy1) / den;
        return new AvMatrix(
            p1.X - p0.X + g * p1.X, p1.Y - p0.Y + g * p1.Y, g,
            p3.X - p0.X + k * p3.X, p3.Y - p0.Y + k * p3.Y, k,
            p0.X, p0.Y, 1);
    }

    // ---- input ----

    private int? IndexAt(Point p)
    {
        foreach (var (index, card) in _cards.OrderBy(kv => Math.Abs(kv.Key - _position)))
        {
            double w = card.Width, h = card.Height;
            if (Inside(p, Project(card, -w / 2, h), Project(card, w / 2, h), Project(card, w / 2, 0), Project(card, -w / 2, 0)))
                return index;
        }
        return null;
    }

    /// <summary>Whether a point is inside a convex quad, on the same side of all four edges.</summary>
    private static bool Inside(AvPoint p, params AvPoint[] quad)
    {
        int sign = 0;
        for (int i = 0; i < quad.Length; i++)
        {
            AvPoint a = quad[i], b = quad[(i + 1) % quad.Length];
            double cross = (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);
            if (Math.Abs(cross) < 1e-9) continue;
            int s = Math.Sign(cross);
            if (sign == 0) sign = s;
            else if (s != sign) return false;
        }
        return sign != 0;
    }

    // ---- screen readers ----

    private protected override Avalonia.Automation.Peers.AutomationPeer NativePeer() => new CarouselPeer(this, nameof(CoverFlow));

    /// <summary>Avalonia's peer reads the name from AutomationProperties and tells screen readers
    /// when it changes, so only the captures and the selected one are left to raise.</summary>
    private void TellReadersName(string name) =>
        (Avalonia.Automation.Peers.ControlAutomationPeer.FromElement(this) as CarouselPeer)?.Refresh();
}
