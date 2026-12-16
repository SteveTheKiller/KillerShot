using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace KillerShot.Controls;

/// <summary>The cover flow's Windows scene: each card is a picture quad and a reflection quad in a
/// Viewport3D with a perspective camera, and WPF draws, orders and hit tests them.</summary>
internal sealed partial class CoverFlow
{
    private readonly Viewport3D _viewport = new();
    private readonly ModelVisual3D _root = new();
    private readonly Model3DGroup _scene = new();
    private readonly Dictionary<GeometryModel3D, int> _hits = [];

    private sealed class Card
    {
        public required Model3DGroup Group { get; init; }
        public required GeometryModel3D Face { get; init; }
        public required AxisAngleRotation3D Rotation { get; init; }
        public required TranslateTransform3D Translation { get; init; }
    }

    private void InitScene()
    {
        _viewport.Camera = new PerspectiveCamera
        {
            Position = new Point3D(0, _viewCenterY, CameraDistance),
            LookDirection = new Vector3D(0, 0, -1),
            UpDirection = new Vector3D(0, 1, 0),
            FieldOfView = 60,
        };
        // Unlit-looking pictures: a full white ambient light draws each texture at its own colors.
        _scene.Children.Add(new AmbientLight(Colors.White));
        _root.Content = _scene;
        _viewport.Children.Add(_root);
        AddVisualChild(_viewport);
    }

    // ---- layout ----

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _viewport;

    private void RefreshPhotoShadow()
    {
        double strength = TryFindResource("PaneShadowOpacity") is double opacity ? opacity : 0;
        _viewport.Effect = _items.Count == 0 || SystemParameters.HighContrast || strength <= 0 ? null
            : new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = Colors.Black, BlurRadius = 14, ShadowDepth = 3, Direction = 270,
                Opacity = Math.Clamp(strength * .55, 0, .45),
            };
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _viewport.Measure(availableSize);
        return new Size(double.IsInfinity(availableSize.Width) ? 400 : availableSize.Width,
                        double.IsInfinity(availableSize.Height) ? 220 : availableSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _viewport.Arrange(new Rect(finalSize));
        int before = Window;
        UpdateCamera(finalSize);
        // A wider carousel (a maximized window) needs more pictures on each side to reach its ends.
        if (Window > before) Dispatcher.BeginInvoke(new Action(Rebuild), System.Windows.Threading.DispatcherPriority.Render);
        return finalSize;
    }

    private void ApplyCamera(double aim, double? fieldOfView)
    {
        if (_viewport.Camera is not PerspectiveCamera camera) return;
        camera.Position = new Point3D(0, aim, CameraDistance);
        if (fieldOfView is double fov) camera.FieldOfView = fov;
    }

    // ---- cards ----

    private void RemoveCard(Card card)
    {
        _scene.Children.Remove(card.Group);
        _hits.Remove(card.Face);
    }

    private Card CreateCard(int index)
    {
        var (cardDrawing, w, h) = CardFace(_items[index]);
        var faceBrush = Cached(new DrawingBrush(cardDrawing) { Stretch = Stretch.Fill });
        var face = new GeometryModel3D(Quad(w, 0, h, flipV: false), new DiffuseMaterial(faceBrush))
        {
            BackMaterial = new DiffuseMaterial(faceBrush),
        };

        // The reflection: the picture upside down beneath the floor line, fading out as it goes
        // down and gone halfway, so the edge of the view never cuts it off. The fade is an opacity
        // mask on a drawing, so it shows the theme's own background.
        var reflectionDrawing = new DrawingGroup
        {
            OpacityMask = new LinearGradientBrush(
                [new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.5), new GradientStop(Color.FromArgb(110, 0, 0, 0), 1)],
                new Point(0, 0), new Point(0, 1)),
        };
        reflectionDrawing.Children.Add(cardDrawing);
        var reflectionBrush = Cached(new DrawingBrush(reflectionDrawing) { Stretch = Stretch.Fill });
        var reflection = new GeometryModel3D(Quad(w, -h, 0, flipV: true), new DiffuseMaterial(reflectionBrush))
        {
            BackMaterial = new DiffuseMaterial(reflectionBrush),
        };

        var rotation = new AxisAngleRotation3D(new Vector3D(0, 1, 0), 0);
        var translation = new TranslateTransform3D();
        var transforms = new Transform3DGroup();
        transforms.Children.Add(new RotateTransform3D(rotation));
        transforms.Children.Add(translation);
        var group = new Model3DGroup { Transform = transforms };
        group.Children.Add(face);
        group.Children.Add(reflection);
        _scene.Children.Add(group);
        _hits[face] = index;
        return new Card { Group = group, Face = face, Rotation = rotation, Translation = translation };
    }

    /// <summary>A card's face or reflection brush, frozen, with its rendered texture kept between
    /// frames. Without the hint the render thread draws every card's picture, marks, caption and
    /// fade into a new texture on every frame, which on a GPU kept a full core busy and stalled the
    /// UI thread for seconds. The texture is redrawn when the card grows a quarter past the size it
    /// was drawn at, so a card sliding to the front stays sharp, or shrinks below half of it.</summary>
    private static DrawingBrush Cached(DrawingBrush brush)
    {
        RenderOptions.SetCachingHint(brush, CachingHint.Cache);
        RenderOptions.SetCacheInvalidationThresholdMinimum(brush, 0.5);
        RenderOptions.SetCacheInvalidationThresholdMaximum(brush, 1.25);
        brush.Freeze();
        return brush;
    }

    /// <summary>A quad from y0 to y1, centered on x. The reflection's texture runs upward from
    /// the floor so it mirrors the picture above it.</summary>
    private static MeshGeometry3D Quad(double w, double y0, double y1, bool flipV)
    {
        var mesh = new MeshGeometry3D
        {
            Positions = [new Point3D(-w / 2, y0, 0), new Point3D(w / 2, y0, 0), new Point3D(w / 2, y1, 0), new Point3D(-w / 2, y1, 0)],
            TextureCoordinates = flipV
                ? [new Point(0, 0), new Point(1, 0), new Point(1, 1), new Point(0, 1)]
                : [new Point(0, 1), new Point(1, 1), new Point(1, 0), new Point(0, 0)],
            TriangleIndices = [0, 1, 2, 0, 2, 3],
        };
        mesh.Freeze();
        return mesh;
    }

    private static void PlaceCard(Card card, double angle, double x, double z)
    {
        card.Rotation.Angle = angle;
        card.Translation.OffsetX = x;
        card.Translation.OffsetZ = z;
    }

    /// <summary>Puts the scene's card groups in back to front order, behind the light.</summary>
    private void OrderCards()
    {
        var order = _cards.OrderByDescending(kv => Math.Abs(kv.Key - _position)).Select(kv => kv.Value.Group).ToList();
        for (int i = 0; i < order.Count; i++)
        {
            int at = _scene.Children.IndexOf(order[i]);
            if (at != i + 1)
            {
                _scene.Children.Remove(order[i]);
                _scene.Children.Insert(i + 1, order[i]);
            }
        }
    }

    // ---- input ----

    private int? IndexAt(Point p)
    {
        int? found = null;
        VisualTreeHelper.HitTest(_viewport, null, r =>
        {
            if (r is RayMeshGeometry3DHitTestResult mesh && mesh.ModelHit is GeometryModel3D model && _hits.TryGetValue(model, out int i))
            {
                found = i;
                return HitTestResultBehavior.Stop;
            }
            return HitTestResultBehavior.Continue;
        }, new PointHitTestParameters(p));
        return found;
    }

    // ---- screen readers ----

    private void TellReadersName(string name)
    {
        if (IsKeyboardFocused && UIElementAutomationPeer.FromElement(this) is { } peer)
            peer.RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, "", name);
        if (UIElementAutomationPeer.FromElement(this) is CarouselAutomationPeer list)
        {
            list.ResetChildrenCache();
            list.RaiseSelected();
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new CarouselAutomationPeer(this, nameof(CoverFlow));
}
