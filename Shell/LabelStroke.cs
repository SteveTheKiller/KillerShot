using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using KillerFamily.Theming;
using KillerShot.Services;
#if WINDOWS
using BorderBase = System.Windows.Controls.Border;
#else
using BorderBase = KillerFamily.Compat.DrawnBorder;   // Avalonia seals its own Border's drawing
#endif

namespace KillerShot.Shell;

/// <summary>The marker stroke behind a collection's name and count on its photo pile, in the theme's accent. The words
/// around it are the collection's own, so it looks the same on every visit.</summary>
internal sealed class LabelStroke : BorderBase
{
    /// <summary>What lies around the words: the ragged ends on the left and right, and the foot.</summary>
    internal static readonly Thickness Around = new(7, 0, 8, 3);
    /// <summary>The ends and the foot hang into the row's padding, so the words keep their place and their room.</summary>
    internal static readonly Thickness Hang = new(-5, 0, -6, -3);

    private readonly TextBlock _name, _count;
    private bool _picked, _overPhotos;

    internal LabelStroke(TextBlock name, TextBlock count)
    {
        (_name, _count) = (name, count);
        IsHitTestVisible = false;
        this.Visibility = Visibility.Collapsed;
    }

    /// <summary>98SE and High Contrast keep the plain card.</summary>
    internal static bool Used => ThemeManager.Current != Services.Theme.SE98 && !SystemParameters.HighContrast;

    /// <summary>The picked collection's row is one piece in the selection's color. Its words stand on that, without a stroke.</summary>
    internal bool Picked { get => _picked; set { if (_picked != value) { _picked = value; Dress(); } } }

    /// <summary>Photos lie under the words. On a picked row those words need the row's own color under them too, or the photos
    /// show through the letters.</summary>
    internal bool OverPhotos { get => _overPhotos; set { if (_overPhotos != value) { _overPhotos = value; InvalidateVisual(); } } }

    /// <summary>Exposure's accent is bright only where it's thin. What is filled has the dark color of its markers.</summary>
    private bool DarkMarkers => TryFindResource("WordmarkNameBrush") is SolidColorBrush;

    internal Color Color => Picked ? RowAtTheWords : DarkMarkers ? Of("HeadingMarkerBrush")
        : TryFindResource("MarkerBrush") is SolidColorBrush ink ? ink.Color : Of("PrimaryBrush");

    /// <summary>The selection's color runs down the row, and the words are near its foot.</summary>
    private Color RowAtTheWords
    {
        get
        {
            if (TryFindResource("SelectionBg") is not GradientBrush row || row.GradientStops.Count < 2) return Of("SelectionBg");
            Color top = row.GradientStops[0].Color, foot = row.GradientStops[row.GradientStops.Count - 1].Color;
            byte At(byte a, byte b) => (byte)Math.Round(a + (b - a) * .88);
            return Color.FromRgb(At(top.R, foot.R), At(top.G, foot.G), At(top.B, foot.B));
        }
    }

    internal bool On
    {
        get => this.Visibility == Visibility.Visible;
        set { this.Visibility = value ? Visibility.Visible : Visibility.Collapsed; Dress(); }
    }

    private Color Of(string key) => TryFindResource(key) switch
    {
        SolidColorBrush solid => solid.Color,
        GradientBrush blend when blend.GradientStops.Count > 0 => blend.GradientStops[0].Color,
        _ => Colors.Gray,
    };

    private void Dress()
    {
        if (On && !Picked)
        {
            // Black on a bright stroke, because thin letters wash out in anything paler, and white on a dark one.
            Color ink = Color;
            Color dark = DarkMarkers ? Of("HeadingMarkerTextBrush") : TryFindResource("MarkerBrush") is SolidColorBrush ? Of("TextBrush") : Colors.Black;
            var letters = new SolidColorBrush(ColorContrast.Contrast(dark, ink) >= ColorContrast.Contrast(Colors.White, ink) ? dark : Colors.White);
            _name.Foreground = _count.Foreground = letters;
            double shade = TryFindResource("BarShadowOpacity") is double weight ? weight : 0;
            Effect = shade > 0 ? new DropShadowEffect { Color = Colors.Black, BlurRadius = 4, ShadowDepth = 1, Opacity = shade } : null;
        }
        else
        {
            _name.ClearValue(TextBlock.ForegroundProperty);
            _count.ClearValue(TextBlock.ForegroundProperty);
            Effect = null;
        }
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (!On || (Picked && !OverPhotos) || w < 24 || h < 12) return;
        var ink = new SolidColorBrush(Color);
        // The strands overlap, so each is a shape of its own and no overlap is left empty.
        foreach (double[] p in MarkerStroke.Behind(w, h, _name.Text ?? ""))
        {
            var strand = new StreamGeometry();
            using (var pen = strand.Open())
            {
                pen.BeginFigure(new Point(p[0], p[1]), true, true);
                for (int k = 2; k < p.Length; k += 2) pen.LineTo(new Point(p[k], p[k + 1]), false, false);
            }
            dc.DrawGeometry(ink, null, strand);
        }
        // The stroke is tilted and its edges are uneven. Under the words themselves the ink is solid. This is drawn before the
        // words are placed, so their place comes from what they measured.
        double top = Around.Top;
        foreach (var words in new[] { _name, _count })
        {
            double wide = Math.Min(words.DesiredSize.Width, w - Around.Left - Around.Right), foot = top + words.DesiredSize.Height;
            double from = top + words.Margin.Top;
            if (wide > 0) dc.DrawRectangle(ink, null, new Rect(Around.Left - 1, from + 2, wide + 2, Math.Max(0, foot - from - 3)));
            top = foot;
        }
    }
}
