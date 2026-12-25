using System.Buffers;

namespace KillerShot.Scenes;

/// <summary>Draws a scene's sources into one picture, back to front, over black.</summary>
internal static unsafe class SceneCompositor
{
    /// <summary>How round the corners of a rounded source are, as a part of its short side.</summary>
    internal const double Rounding = 0.08;

    /// <param name="frameOf">The newest picture of a source, or null while it has none.</param>
    internal static void Draw(Scene scene, Func<SceneSource, SceneFrame?> frameOf, SceneFrame target)
    {
        Array.Clear(target.Pixels);
        for (int i = 3; i < target.Pixels.Length; i += 4) target.Pixels[i] = 255;
        foreach (var source in scene.Sources)
            if (source.Visible && frameOf(source) is { Width: > 0, Height: > 0 } frame)
                DrawSource(source, frame, target);
    }

    private static void DrawSource(SceneSource source, SceneFrame frame, SceneFrame target)
    {
        var place = source.Place;
        double w = place.Width * target.Width, h = place.Height * target.Height;
        if (!(w > 0 && h > 0)) return;
        double middleX = place.X * target.Width + w / 2, middleY = place.Y * target.Height + h / 2;
        if (source.Shape == SourceShape.Circle) w = h = Math.Min(w, h);

        // Source pixels per picture pixel, the same both ways, so nothing is stretched.
        double across = frame.Width / w, down = frame.Height / h;
        double step = source.Fit == SourceFit.Fill ? Math.Min(across, down) : Math.Max(across, down);
        if (source.Fit == SourceFit.Whole)
        {
            w = frame.Width / step;
            h = frame.Height / step;
        }

        double radius = source.Shape switch
        {
            SourceShape.Rounded => Math.Min(w, h) * Rounding,
            SourceShape.Circle => Math.Min(w, h) / 2,
            _ => 0,
        };
        double wide = double.IsFinite(source.BorderWidth) ? Math.Clamp(source.BorderWidth, 1, SceneSource.WidestBorder) : SceneSource.UsualBorder;
        double border = source.Border ? Math.Max(1, wide * target.Height / 1080) : 0;
        var outline = new Outline(middleX, middleY, w / 2, h / 2, radius, border, InkOf(source.BorderColor));

        int left = (int)Math.Clamp(Math.Round(middleX - w / 2), 0, target.Width), right = (int)Math.Clamp(Math.Round(middleX + w / 2), 0, target.Width);
        int top = (int)Math.Clamp(Math.Round(middleY - h / 2), 0, target.Height), bottom = (int)Math.Clamp(Math.Round(middleY + h / 2), 0, target.Height);
        if (left >= right || top >= bottom) return;

        // Each output pixel reads a 2 x 2 patch, so a source more than twice too big is halved first.
        // Otherwise the detail between the patches would be skipped and shimmer as it moves.
        byte[]? halved = null;
        byte[] pixels = frame.Pixels;
        int sourceWidth = frame.Width, sourceHeight = frame.Height;
        try
        {
            while (step >= 2 && sourceWidth >= 2 && sourceHeight >= 2)
            {
                byte[] smaller = ArrayPool<byte>.Shared.Rent(sourceWidth / 2 * (sourceHeight / 2) * 4);
                Halve(pixels, sourceWidth, sourceHeight, smaller);
                if (halved != null) ArrayPool<byte>.Shared.Return(halved);
                pixels = halved = smaller;
                sourceWidth /= 2;
                sourceHeight /= 2;
                step /= 2;
            }

            // Positions in the source in 1/65536 pixels. A pixel's middle is at .5.
            double firstX = (left + 0.5 - middleX) * step, stepX = step;
            if (source.Mirror) (firstX, stepX) = (-firstX, -stepX);
            long fixedX = (long)((firstX + sourceWidth / 2.0 - 0.5) * 65536), fixedStep = (long)(stepX * 65536);
            Parallel.For(top, bottom, row =>
            {
                long atY = (long)(((row + 0.5 - middleY) * step + sourceHeight / 2.0 - 0.5) * 65536);
                DrawRow(pixels, sourceWidth, sourceHeight, target, row, left, right, fixedX, atY, fixedStep, outline);
            });
        }
        finally { if (halved != null) ArrayPool<byte>.Shared.Return(halved); }
    }

    private static void DrawRow(byte[] source, int width, int height, SceneFrame target, int row, int left, int right,
        long atX, long atY, long step, in Outline outline)
    {
        int lastX = width - 1, lastY = height - 1;
        int y0 = (int)Math.Clamp(atY >> 16, 0, lastY), y1 = Math.Min(y0 + 1, lastY);
        uint down = atY < 0 ? 0 : (uint)(atY >> 8 & 0xFF);
        bool shaped = outline.Radius > 0 || outline.Border > 0;
        fixed (byte* pixels = source, output = target.Pixels)
        {
            byte* upper = pixels + (long)y0 * width * 4, lower = pixels + (long)y1 * width * 4;
            byte* to = output + ((long)row * target.Width + left) * 4;
            for (int x = left; x < right; x++, to += 4, atX += step)
            {
                int x0 = (int)Math.Clamp(atX >> 16, 0, lastX), x1 = Math.Min(x0 + 1, lastX);
                uint across = atX < 0 ? 0 : (uint)(atX >> 8 & 0xFF);
                uint color = Mix(Mix(((uint*)upper)[x0], ((uint*)upper)[x1], across), Mix(((uint*)lower)[x0], ((uint*)lower)[x1], across), down);
                if (shaped)
                {
                    double inside = outline.DepthAt(x + 0.5, row + 0.5);
                    if (outline.Border > 0 && inside < outline.Border + 0.5)
                        color = Mix(color, outline.Ink, (uint)(Math.Clamp(outline.Border + 0.5 - inside, 0, 1) * 256));
                    if (inside < 0.5) color = Mix(0, color, (uint)(Math.Clamp(inside + 0.5, 0, 1) * 256));
                }
                *(uint*)to = Over(color, *(uint*)to);
            }
        }
    }

    /// <summary>A #RRGGBB color as a solid pixel, or white when the text is not one.</summary>
    private static uint InkOf(string? color) => color is { Length: 7 } && color[0] == '#'
        && uint.TryParse(color.AsSpan(1), System.Globalization.NumberStyles.AllowHexSpecifier, null, out uint ink) ? 0xFF000000 | ink : 0xFFFFFFFF;

    /// <summary>A rectangle with rounded corners, around its middle.</summary>
    private readonly record struct Outline(double MiddleX, double MiddleY, double HalfWidth, double HalfHeight, double Radius, double Border, uint Ink)
    {
        /// <summary>How far inside the edge a point is, in pixels. Below zero is outside.</summary>
        internal double DepthAt(double x, double y)
        {
            double overX = Math.Abs(x - MiddleX) - HalfWidth + Radius, overY = Math.Abs(y - MiddleY) - HalfHeight + Radius;
            if (overX <= 0 || overY <= 0) return Radius - Math.Max(overX, overY);
            return Radius - Math.Sqrt(overX * overX + overY * overY);
        }
    }

    /// <summary>Half the size, each pixel the average of four.</summary>
    private static void Halve(byte[] from, int width, int height, byte[] to)
    {
        int smallWidth = width / 2;
        Parallel.For(0, height / 2, row =>
        {
            fixed (byte* source = from, target = to)
            {
                uint* upper = (uint*)source + (long)row * 2 * width, lower = upper + width, output = (uint*)target + (long)row * smallWidth;
                for (int x = 0; x < smallWidth; x++, upper += 2, lower += 2)
                {
                    uint a = upper[0], b = upper[1], c = lower[0], d = lower[1];
                    uint even = (a & 0x00FF00FF) + (b & 0x00FF00FF) + (c & 0x00FF00FF) + (d & 0x00FF00FF) + 0x00020002;
                    uint odd = (a >> 8 & 0x00FF00FF) + (b >> 8 & 0x00FF00FF) + (c >> 8 & 0x00FF00FF) + (d >> 8 & 0x00FF00FF) + 0x00020002;
                    output[x] = even >> 2 & 0x00FF00FF | (odd >> 2 & 0x00FF00FF) << 8;
                }
            }
        });
    }

    /// <summary>The color <paramref name="amount"/>/256 of the way from a to b.</summary>
    internal static uint Mix(uint a, uint b, uint amount)
    {
        uint keep = 256 - amount;
        uint even = ((a & 0x00FF00FF) * keep + (b & 0x00FF00FF) * amount) >> 8 & 0x00FF00FF;
        uint odd = ((a >> 8 & 0x00FF00FF) * keep + (b >> 8 & 0x00FF00FF) * amount) & 0xFF00FF00;
        return even | odd;
    }

    /// <summary>A color laid over another, both with their alpha already multiplied in.</summary>
    internal static uint Over(uint front, uint back)
    {
        uint alpha = front >> 24;
        if (alpha == 255) return front;
        uint show = 255 - alpha;
        uint even = (back & 0x00FF00FF) * show + 0x00800080;
        even = (even + (even >> 8 & 0x00FF00FF)) >> 8 & 0x00FF00FF;
        uint odd = (back >> 8 & 0x00FF00FF) * show + 0x00800080;
        odd = odd + (odd >> 8 & 0x00FF00FF) & 0xFF00FF00;
        return front + (even | odd);
    }
}
