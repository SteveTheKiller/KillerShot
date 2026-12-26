using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShot.Services;

namespace KillerShot.Scenes;

/// <summary>The pictures KillerShot draws itself: lines of text, the wallpaper a card starts with,
/// and the stand-ins on a scene's thumbnail. Only the interface thread calls this.</summary>
internal static class SceneArt
{
    private static readonly Color Ink = Color.FromRgb(0x10, 0x12, 0x14);

    /// <summary>A line of text as large as fits its place, at one pixel for each pixel of the output.</summary>
    internal static SceneFrame Text(SceneSource source, int outputWidth, int outputHeight)
    {
        int width = Math.Clamp((int)Math.Round(source.Place.Width * outputWidth), 1, outputWidth * 2);
        int height = Math.Clamp((int)Math.Round(source.Place.Height * outputHeight), 1, outputHeight * 2);
        string words = source.Text.Trim();
        if (words.Length == 0) return new SceneFrame(width, height);

        const double size = 100;
        bool headline = source.Font.Length == 0 && source.Face == TextFace.Headline;
        var face = new Typeface(SceneFonts.FamilyOf(source.Font, source.Face), FontStyles.Normal, source.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
        FormattedText Words(Color color)
        {
            var made = new FormattedText(words, CultureInfo.CurrentUICulture, FlowOf(words), face, size, new SolidColorBrush(color), 1);
#if !WINDOWS
            // Avalonia only centers a line, or puts it on the right, inside a width it is given.
            made.MaxTextWidth = Math.Ceiling(made.WidthIncludingTrailingWhitespace) + 1;
#endif
            var (left, right) = (TextAlignment.Left, TextAlignment.Right);
#if NET48 || WINDOWS
            // WPF's Left is where a line begins, which is the right side in Arabic and Hebrew.
            if (FlowOf(words) == FlowDirection.RightToLeft) (left, right) = (right, left);
#endif
            made.TextAlignment = source.Align switch { TextAlign.Left => left, TextAlign.Right => right, _ => TextAlignment.Center };
            return made;
        }
        var text = Words(ColorOf(source.Color));
        var letters = text.BuildGeometry(new Point());
        var ink = letters.Bounds;
        if (ink.IsEmpty) return new SceneFrame(width, height);
        // The headline face hangs far below its line, so it is measured by what it draws. Plain text
        // is measured by its line, or the same caption would change size with every letter. Any other
        // font takes its line and whatever it draws past it.
        double top = headline ? ink.Top : 0, tall = headline ? ink.Height : text.Height;
        if (source.Font.Length > 0) { top = Math.Min(0, ink.Top); tall = Math.Max(text.Height, ink.Bottom) - top; }

        double padX = source.Plate ? height * 0.36 : 0, padY = source.Plate ? height * 0.14 : 0;
        // The outline keeps its width whatever the size of the letters, and the shadow grows with them. Both get their room
        // here, so the letters are a little smaller with them and nothing is cut off at the edge of the place.
        double line = source.Outline ? Math.Min(Math.Clamp(source.OutlineWidth, 0, SceneSource.WidestOutline) * outputHeight / 1080, Math.Min(width, height) / 6.0) : 0;
        const double drop = size * 0.05, soft = size * 0.05;
        if (line > 0) { padX += line + 1; padY += line + 1; }
        double before = source.Shadow ? soft - drop : 0, after = source.Shadow ? soft + drop : 0;
        double scale = Math.Min(Math.Max(1, width - padX * 2) / (ink.Width + before + after), Math.Max(1, height - padY * 2) / (tall + before + after));
        double plateWidth = Math.Min(width, (ink.Width + before + after) * scale + padX * 2);
        double left = source.Align switch { TextAlign.Left => 0, TextAlign.Right => width - plateWidth, _ => (width - plateWidth) / 2 };
        double x = left + padX + before * scale - ink.Left * scale, y = (height - (tall + before + after) * scale) / 2 + before * scale - top * scale;

        void Write(DrawingContext draw, FormattedText what, Color edge, double by)
        {
            draw.PushTransform(new MatrixTransform(new Matrix(scale, 0, 0, scale, x + by, y + by)));
            if (line > 0) draw.DrawGeometry(null, new Pen(new SolidColorBrush(edge), line * 2 / scale) { LineJoin = PenLineJoin.Round }, letters);
            draw.DrawText(what, new Point());
        }

        SceneFrame? shadow = null;
        if (source.Shadow)
        {
            var dark = new DrawingVisual();
            using (var draw = dark.RenderOpen()) Write(draw, Words(Colors.Black), Colors.Black, drop * scale);
            shadow = Frame(dark, width, height);
            SourceEffects.Soften(shadow, Math.Max(1, (int)Math.Round(soft * scale / 3)));
        }
        var visual = new DrawingVisual();
        using (var draw = visual.RenderOpen())
        {
            if (source.Plate)
                draw.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0xB8, Ink.R, Ink.G, Ink.B)), null,
                    new Rect(left, 0, plateWidth, height), height * 0.22, height * 0.22);
            if (shadow == null) Write(draw, text, ColorOf(source.OutlineColor), 0);
        }
        var frame = Frame(visual, width, height);
        if (shadow == null) return frame;
        var over = new DrawingVisual();
        using (var draw = over.RenderOpen()) Write(draw, text, ColorOf(source.OutlineColor), 0);
        Lay(frame, shadow, 200);
        Lay(frame, Frame(over, width, height), 255);
        return frame;
    }

    /// <summary>Puts a picture of the same size over another, as strong as amount says out of 255.</summary>
    private static void Lay(SceneFrame under, SceneFrame over, int amount)
    {
        byte[] to = under.Pixels, from = over.Pixels;
        for (int i = 0; i < to.Length; i += 4)
        {
            if (from[i + 3] == 0) continue;
            int rest = 255 - (from[i + 3] * amount + 127) / 255;
            for (int c = 0; c < 4; c++) to[i + c] = (byte)Math.Min(255, (from[i + c] * amount + 127) / 255 + (to[i + c] * rest + 127) / 255);
        }
    }

    /// <summary>What a card shows until a wallpaper is chosen: the accent, dark and lit from the middle.</summary>
    internal static SceneFrame Wallpaper(Color accent)
    {
#if NET48 || WINDOWS
        var glow = new RadialGradientBrush(Mix(Ink, accent, 0.42), Mix(Ink, accent, 0.10)) { RadiusX = 0.72, RadiusY = 0.82 };
#else
        var glow = new RadialGradientBrush
        {
            GradientStops = { new GradientStop(Mix(Ink, accent, 0.42), 0), new GradientStop(Mix(Ink, accent, 0.10), 1) },
            RadiusX = new Avalonia.RelativeScalar(0.72, Avalonia.RelativeUnit.Relative),
            RadiusY = new Avalonia.RelativeScalar(0.82, Avalonia.RelativeUnit.Relative),
        };
#endif
        var visual = new DrawingVisual();
        using (var draw = visual.RenderOpen()) draw.DrawRectangle(glow, null, new Rect(0, 0, 960, 540));
        return Frame(visual, 960, 540);
    }

    /// <summary>Stands in for a source on a thumbnail while there is no live picture of it.</summary>
    internal static SceneFrame StandIn(SourceKind kind)
    {
        bool person = kind == SourceKind.Webcam;
        var back = person
            ? Slant(Color.FromRgb(0x5B, 0x6B, 0x78), Color.FromRgb(0x2C, 0x35, 0x3D))
            : Slant(Color.FromRgb(0x3E, 0x44, 0x4B), Color.FromRgb(0x26, 0x2A, 0x2F));
        var glyph = new FormattedText(((char)(person ? 0xE77B : GlyphOf(kind))).ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe MDL2 Assets"), 130, new SolidColorBrush(Color.FromArgb(0xC8, 0xE6, 0xEA, 0xEE)), 1);
        var visual = new DrawingVisual();
        using (var draw = visual.RenderOpen())
        {
            draw.DrawRectangle(back, null, new Rect(0, 0, 640, 360));
            draw.DrawText(glyph, new Point((640 - glyph.Width) / 2, (360 - glyph.Height) / 2));
        }
        return Frame(visual, 640, 360);
    }

    internal static int GlyphOf(SourceKind kind) => kind switch
    {
        SourceKind.Screen => 0xE7F4,
        SourceKind.Window => 0xE737,
        SourceKind.Region => 0xEF20,
        SourceKind.Webcam => 0xE960,
        SourceKind.Picture => 0xE8B9,
        _ => 0xE8D2,
    };

    internal static Color ColorOf(string text)
    {
        try { return ColorConverter.ConvertFromString(text) is Color color ? color : Colors.White; }
        catch (FormatException) { return Colors.White; }
    }

    /// <summary>A gradient at 60 degrees, as WPF's angle constructor states it: from the top left
    /// toward (cos 60, sin 60) of the box.</summary>
#if NET48 || WINDOWS
    private static LinearGradientBrush Slant(Color from, Color to) => new(from, to, 60);
#else
    private static LinearGradientBrush Slant(Color from, Color to) => new()
    {
        StartPoint = GradientPoint.At(0, 0),
        EndPoint = GradientPoint.At(0.5, Math.Sqrt(3) / 2),
        GradientStops = { new GradientStop(from, 0), new GradientStop(to, 1) },
    };
#endif

    private static Color Mix(Color a, Color b, double amount) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * amount), (byte)(a.G + (b.G - a.G) * amount), (byte)(a.B + (b.B - a.B) * amount));

    /// <summary>Arabic, Hebrew and their neighbors read from the right, whatever language the app is in.</summary>
    private static FlowDirection FlowOf(string text)
    {
        foreach (char c in text)
        {
            if (c is >= '֐' and <= 'ࣿ' or >= 'יִ' and <= '﷿' or >= 'ﹰ' and <= 'ﻼ') return FlowDirection.RightToLeft;
            if (char.IsLetter(c)) return FlowDirection.LeftToRight;
        }
        return FlowDirection.LeftToRight;
    }

    private static SceneFrame Frame(DrawingVisual visual, int width, int height)
    {
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var frame = new SceneFrame(width, height);
        bitmap.CopyPixels(frame.Pixels, width * 4, 0);
        return frame;
    }
}
