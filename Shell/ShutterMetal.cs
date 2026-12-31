using static System.MathF;

namespace KillerShot.Shell;

/// <summary>What a plate is made of: black enamel, bead-blasted chrome, or the plain gray of a Windows 98 button.</summary>
internal enum PlateKind { Enamel, Satin, Flat }

/// <summary>A plate's colors, as 0xRRGGBB. EdgeLight is along its top and left and EdgeDark along its bottom and right, and a flat one
/// has neither.</summary>
internal sealed record PlateLook(PlateKind Kind, uint Plate, uint Ink, uint Accent, bool Bevel = false, bool Dots = false, uint EdgeLight = 0, uint EdgeDark = 0);

/// <summary>Where the lever and the release are on a plate, in the window's units. Turn is how far the lever's Off is from the top.
/// A part that isn't on it is far to its left.</summary>
internal sealed record PlateShape(float Height, float LeverX, float LeverY, float LeverScale, float Turn, float ReleaseX, float ReleaseY, float ReleaseScale, float Width = 248)
{
    internal bool HasLever => LeverX > 0;
    internal bool HasRelease => ReleaseX > 0;
    /// <summary>The self timer alone, for the count on the screen.</summary>
    internal static readonly PlateShape Dial = new(144, 80, 72, 1, 0, -999, 72, 1, 232);
    internal static readonly PlateShape Tall = new(144, 80, 72, 1, 0, 190, 72, 1);
    /// <summary>For a short window: the same parts, with the lever on its side.</summary>
    internal static readonly PlateShape Low = new(82, 88, 59, .72f, 90, 200, 41, .786f);
    /// <summary>The lever's direction, in degrees clockwise from the right. It is wound to the left and runs back 18 degrees a second.</summary>
    internal double Angle(double seconds) => Turn - 90 - 18 * seconds;
}

/// <summary>A piece of a plate in the screen's pixels: blue, green, red and alpha.</summary>
internal sealed record PlatePatch(int X, int Y, int Width, int Height, byte[] Pixels);

/// <summary>
/// Draws the shutter release and the self timer's lever as machined metal. Nothing here is a picture of a part: every point
/// has a height and a material, and is lit by one room with a soft box at the top left, a strip on the right and darkness
/// around them. Turned and brushed metal spreads that light across its grooves and not along them.
/// One plate takes about a tenth of a second on all of a fast PC's cores, so ShutterPlate has them made ahead and keeps them.
/// </summary>
internal sealed class ShutterMetal
{
    private enum Part : byte { Plate, Mark, Dot, Arm, Line, PivotRim, Pivot, Hole, Knurl, Ring, Land, Throat, Gap, Rim, Cap }

    private struct Surface
    {
        internal float R, G, B, Kr, Kg, Kb;     // what it mirrors, and its own color
        internal float Across, Along, Coat;     // how far it spreads light across and along its grooves
        internal float Tx, Ty, Bx, By;          // the grooves' direction, and the unevenness on top of the shape
        internal float Soft, Rough, Punch;
    }

    private static readonly float[] Bell = MakeBell();
    private static readonly (float X, float Y)[] Circle = MakeCircle();

    private readonly PlateLook _look;
    private readonly PlateShape _shape;
    private readonly float _scale, _exposure, _contrast;
    private readonly int _over, _rays;
    private readonly (float R, float G, float B) _metal, _plate, _ink, _accent, _edgeLight, _edgeDark;
    private readonly float _wide, _high, _line;   // the plate on whole pixels, and its edge, which is as thick as every other line
    private readonly bool _dark, _yellow;
    private readonly ParallelOptions _threads;

    internal int PixelWidth { get; }
    internal int PixelHeight { get; }

    internal ShutterMetal(PlateLook look, PlateShape shape, double scale, int threads)
    {
        _look = look;
        _shape = shape;
        _scale = (float)scale;
        // Points across a pixel, and rays from each. The rays of one pixel are spread as one set.
        (_over, _rays) = scale < 1.75 ? (4, 9) : scale < 2.75 ? (3, 14) : (2, 24);
        _threads = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, threads) };
        PixelWidth = (int)Math.Round(shape.Width * scale);
        PixelHeight = (int)Math.Round(shape.Height * scale);
        bool flat = look.Kind == PlateKind.Flat;
        (_wide, _high) = flat ? (shape.Width, shape.Height) : (PixelWidth / _scale, PixelHeight / _scale);
        _line = Max(1, (float)Math.Round(scale)) / _scale;
        (_edgeLight, _edgeDark) = (Light(look.EdgeLight), Light(look.EdgeDark));
        _dark = look.Kind == PlateKind.Enamel;
        (_plate, _ink, _accent) = (Light(look.Plate), Light(look.Ink), Light(look.Accent));
        _metal = look.Dots ? (.80f, .765f, .70f) : look.Kind switch { PlateKind.Enamel => (.80f, .81f, .82f), PlateKind.Satin => (.82f, .82f, .80f), _ => (.74f, .74f, .74f) };
        _exposure = look.Dots ? 1.02f : look.Kind switch { PlateKind.Enamel => 1f, PlateKind.Satin => 1.12f, _ => 1.05f };
        _contrast = look.Dots ? 1.3f : look.Kind switch { PlateKind.Enamel => 1f, PlateKind.Satin => .92f, _ => .85f };
        _yellow = _accent.R > .7f && _accent.G > .55f && _accent.B < .1f;
    }

    /// <summary>The plate without its lever.</summary>
    internal PlatePatch Plate() => Draw(0, 0, PixelWidth, PixelHeight, null, false);

    /// <summary>The release held down.</summary>
    internal PlatePatch Pressed()
    {
        float r = 29 * _shape.ReleaseScale;
        return Around(_shape.ReleaseX - r, _shape.ReleaseY - r, _shape.ReleaseX + r, _shape.ReleaseY + r, null, true);
    }

    /// <summary>The lever at a number of seconds, with the piece of the plate it lies on.</summary>
    internal PlatePatch Lever(double seconds)
    {
        float k = _shape.LeverScale, a = (float)(_shape.Angle(seconds) * Math.PI / 180);
        float x = _shape.LeverX + Cos(a) * 46.5f * k, y = _shape.LeverY + Sin(a) * 46.5f * k, near = 10 * k, tip = 6 * k, shade = 8;
        return Around(Min(_shape.LeverX - near, x - tip) - shade, Min(_shape.LeverY - near, y - tip) - shade,
            Max(_shape.LeverX + near, x + tip) + shade, Max(_shape.LeverY + near, y + tip) + shade, a, false);
    }

    private PlatePatch Around(float left, float top, float right, float bottom, float? lever, bool down)
    {
        int x = Math.Max(0, (int)Floor(left * _scale)), y = Math.Max(0, (int)Floor(top * _scale));
        return Draw(x, y, Math.Min(PixelWidth, (int)Ceiling(right * _scale)) - x, Math.Min(PixelHeight, (int)Ceiling(bottom * _scale)) - y, lever, down);
    }

    // ---- shapes ----

    private readonly struct Turned(float angle)
    {
        internal readonly float X = Cos(angle), Y = Sin(angle);
    }

    private static float Far(float x, float y) => Sqrt(x * x + y * y);
    private static float Unit(float v) => v < 0 ? 0 : v > 1 ? 1 : v;
    private static float Smooth(float from, float to, float v) { float t = Unit((v - from) / (to - from)); return t * t * (3 - 2 * t); }
    /// <summary>A quarter of a circle, from 0 at the edge to 1 where the edge ends.</summary>
    private static float Rounded(float t) { t = 1 - Unit(t); return Sqrt(Max(0, 1 - t * t)); }

    private const float Reach = 46.5f;
    private static float HalfWidth(float along) => 5.6f - 2.9f * Smooth(3, 27, along) + .75f * Smooth(27, 38, along);
    /// <summary>How far inside the arm's outline a point is.</summary>
    private static float InArm(float along, float across)
    {
        const float corner = 2;
        float x = along - (Reach - corner), y = Abs(across) - (HalfWidth(along) - corner);
        return corner - (Far(Max(x, 0), Max(y, 0)) + Min(Max(x, y), 0));
    }

    /// <summary>How far inside the plate's outline a point is.</summary>
    private float InPlate(float x, float y) => Min(Min(x, y), Min(_wide - x, _high - y));

    private Part PartAt(float x, float y, bool hasLever, Turned lever)
    {
        float dx = (x - _shape.ReleaseX) / _shape.ReleaseScale, dy = (y - _shape.ReleaseY) / _shape.ReleaseScale, r = Far(dx, dy);
        if (r < 42.4f)
            return r < 24.4f ? Part.Cap : r < 27.5f ? Part.Rim : r < 28.3f ? Part.Gap : r < 29.2f ? Part.Throat : r < 33.8f ? Part.Land : r < 35.7f ? Part.Ring : Part.Knurl;
        dx = (x - _shape.LeverX) / _shape.LeverScale;
        dy = (y - _shape.LeverY) / _shape.LeverScale;
        r = Far(dx, dy);
        float line = Line;
        if (hasLever && r < 47)
        {
            if (r < 8) return Far(dx + 4.1f * lever.Y, dy - 4.1f * lever.X) < 1.15f || Far(dx - 4.1f * lever.Y, dy + 4.1f * lever.X) < 1.15f ? Part.Hole : Part.Pivot;
            if (r < 9.4f) return Part.PivotRim;
            float along = dx * lever.X + dy * lever.Y, across = -dx * lever.Y + dy * lever.X;
            if (along > 0 && InArm(along, across) > 0) return Abs(across) < line && along is > 14.5f and < 31.5f ? Part.Line : Part.Arm;
        }
        if (r is > 50 and < 55)
        {
            // Counted from Off to the left.
            float seconds = (_shape.Turn - 90 - Atan2(dy, dx) * 180 / PI) / 18;
            seconds -= Floor(seconds / 20) * 20;
            float mark = Round(seconds);
            if (mark == 20) { mark = 0; seconds -= 20; }
            bool named = mark is 0 or 3 or 5 or 10;
            if (mark <= 10 && r < (named ? 55 : 52.6f) && Abs(seconds - mark) * 18 * PI / 180 * r < (named ? .5f : .35f)) return Part.Mark;
        }
        return _look.Dots && InDot(x, y) ? Part.Dot : Part.Plate;
    }

    private float Line => _dark ? .62f : .95f;

    /// <summary>Halftone dots growing toward the bottom right corner.</summary>
    private bool InDot(float x, float y)
    {
        float up = _shape.Height - 7 - y;
        int row = (int)Round(up / 5.6f);
        if (row is < 0 or > 6) return false;
        float left = _shape.Width - 7 - row % 2 * 3.2f - x;
        int column = (int)Round(left / 6.4f);
        float radius = 2.5f - (row + column) * .25f;
        return column is >= 0 and <= 8 && radius > .3f && Far(left - column * 6.4f, up - row * 5.6f) < radius;
    }

    /// <summary>The height of one part, which goes on past its own edge, so its slope is right there too.</summary>
    private float Height(Part part, float x, float y, Turned lever, bool down)
    {
        if (part <= Part.Dot)
        {
            if (_look.Kind == PlateKind.Flat) return 0;
            float edge = 1 - Unit(InPlate(x, y) / 1.4f);
            return -.55f * edge * edge;
        }
        bool timer = part < Part.Knurl;
        float k = timer ? _shape.LeverScale : _shape.ReleaseScale, dx = (x - (timer ? _shape.LeverX : _shape.ReleaseX)) / k, dy = (y - (timer ? _shape.LeverY : _shape.ReleaseY)) / k, r = Far(dx, dy);
        return k * part switch
        {
            Part.Arm or Part.Line => ArmHeight(part, dx * lever.X + dy * lever.Y, -dx * lever.Y + dy * lever.X),
            Part.PivotRim => 2.6f + 2.3f * Rounded(9.4f - r),
            Part.Pivot => 4.9f - .45f * Smooth(8, 7.6f, r) + .25f * (1 - r * r / (7.6f * 7.6f)),
            Part.Hole => 4.6f - 2.6f * Smooth(1.15f, .75f, Min(Far(dx + 4.1f * lever.Y, dy - 4.1f * lever.X), Far(dx - 4.1f * lever.Y, dy + 4.1f * lever.X))),
            Part.Knurl => 3.2f * Unit((42.4f - r) / 6.8f) + .63f * Diamond(dx, dy, r) * Smooth(42.4f, 41.2f, r) * Smooth(35.7f, 36.8f, r),
            Part.Ring => 3.4f + 2.7f * Rounded((35.7f - r) / 1.9f),
            Part.Land => 6.1f + .11f * (r - 33.8f) - .4f * Smooth(29.6f, 28.4f, r),
            Part.Throat => 4.7f + 1.4f * Sqrt(Max(0, 1 - (29.2f - r) / 1.2f * ((29.2f - r) / 1.2f))),
            Part.Gap => 1.6f,
            Part.Rim => 6.6f - (down ? 3.1f : 0) + 2 * Rounded((27.5f - r) / 2.1f),
            _ => 8.6f - (down ? 3.1f : 0) - 2.1f * (1 - r * r / (24.4f * 24.4f)) * Smooth(24.4f, 22.9f, r),
        };
    }

    private float ArmHeight(Part part, float along, float across)
    {
        float side = Unit(Abs(across) / HalfWidth(along)), crown = _look.Kind switch { PlateKind.Enamel => .35f, PlateKind.Satin => 1.5f, _ => 1.35f };
        float z = 2 + 1.25f * Rounded(InArm(along, across) / 1.15f) + crown * (1 - side * side);
        // The grip: five grooves near the end.
        if (along > 32)
            for (int i = 0; i < 5; i++) { float g = (along - (Reach - 6.2f - i * 1.65f)) / .42f; z -= .42f * Exp(-g * g); }
        return part == Part.Line ? z - .4f * Smooth(.62f, .3f, Abs(across)) : z;
    }

    /// <summary>The knurl: 1 on a diamond's face, 0 in the cuts between them.</summary>
    private static float Diamond(float dx, float dy, float r)
    {
        const int count = 72;
        float around = Atan2(dy, dx) * count / (2 * PI), outward = r * count / (2 * PI * 38.6f), a = around + outward, b = around - outward;
        a -= Floor(a);
        b -= Floor(b);
        return Smooth(.06f, .40f, 2 * Min(Abs(a - .5f), Abs(b - .5f)));
    }

    // ---- materials ----

    private Surface Material(Part part, float x, float y, Turned lever)
    {
        var s = new Surface { Tx = 1, Rough = 1, Punch = 1.18f, Across = .2f, Along = .2f };
        var (metal, accent) = (_metal, _accent);
        void Mirror(float by) => (s.R, s.G, s.B) = (metal.R * by, metal.G * by, metal.B * by);
        void Paint((float R, float G, float B) color, float by) => (s.Kr, s.Kg, s.Kb) = (color.R * by, color.G * by, color.B * by);
        void Spread(float across, float along) => (s.Across, s.Along) = (across, along);
        if (part == Part.Plate)
        {
            if (_look.Kind == PlateKind.Flat) { Paint(_plate, 1); return s; }
            float bump = _dark ? .037f : .036f;
            (s.Bx, s.By) = (Grain(x, y, 0) * bump, Grain(x, y, 1) * bump);
            if (_dark) { s.R = s.G = s.B = _look.Dots ? .013f : .022f; Paint(_plate, .5f); return s; }
            (s.R, s.G, s.B) = (_plate.R * .98f, _plate.G * .98f, _plate.B * .98f);
            Paint(_plate, .30f);
            Spread(.27f, .27f);
            return s;
        }
        if (part is Part.Mark or Part.Dot)
        {
            s.R = s.G = s.B = .02f;
            if (part == Part.Dot) Paint(Light(0xD7263D), .8f); else Paint(_ink, _dark ? 1.5f : .8f);
            return s;
        }

        bool timer = part < Part.Knurl;
        float k = timer ? _shape.LeverScale : _shape.ReleaseScale, dx = (x - (timer ? _shape.LeverX : _shape.ReleaseX)) / k, dy = (y - (timer ? _shape.LeverY : _shape.ReleaseY)) / k, r = Far(dx, dy) + 1e-4f;
        float ux = dx / r, uy = dy / r;
        if (part is not (Part.Arm or Part.Line)) (s.Tx, s.Ty) = (-uy, ux);
        // The tool's track on a turned face.
        void Track(float depth, int which)
        {
            float bump = (Waver(r * 5.3f + which * 97) + Waver(r * 11.7f + which * 197)) * .5f * depth;
            (s.Bx, s.By) = (bump * ux, bump * uy);
        }
        // The lever is dark chrome on a dark plate and bright satin on a light one, where a dark one looks like a smear.
        float tone = _dark ? .546f : _look.Kind == PlateKind.Satin ? 1.45f : 1.5f;
        if (timer && !_dark && part != Part.Line) (s.Soft, s.Rough, s.Punch) = (.34f, 1.15f, 1);
        if (!timer && part < Part.Rim) (s.Soft, s.Rough, s.Punch) = (.42f, 1.3f, 1);
        switch (part)
        {
            case Part.Arm:
                float along = dx * lever.X + dy * lever.Y, across = -dx * lever.Y + dy * lever.X, inside = InArm(along, across);
                // Its edge catches the light on a dark plate, and turns away from it on a light one.
                Mirror(_dark ? inside < .75f ? 1 : tone : inside < .34f ? .22f : tone);
                Spread(.2f, .045f);
                (s.Tx, s.Ty) = (lever.X, lever.Y);
                float brushed = Waver(across * 9.1f + 900) * (_dark ? .05f : .015f);
                (s.Bx, s.By) = (-brushed * lever.Y, brushed * lever.X);
                break;
            case Part.Line: s.R = s.G = s.B = .04f; Paint(accent, .95f); Spread(.12f, .12f); break;
            case Part.PivotRim: Mirror(!_dark && r > 9.05f ? .22f : tone); Spread(.05f, .05f); break;
            case Part.Pivot: Mirror(tone * .94f); Spread(.24f, .05f); Track(.06f, 1); break;
            case Part.Hole: Mirror(tone * .5f); Spread(.12f, .12f); break;
            case Part.Knurl: Mirror(1.08f * (.30f + .70f * Diamond(dx, dy, r))); Spread(.07f, .07f); break;
            case Part.Ring or Part.Throat: Mirror(1); Spread(.04f, .04f); break;
            case Part.Land: Mirror(.97f); Spread(.30f, .035f); Track(.0175f, 2); break;
            case Part.Gap: Mirror(.25f); break;
            default:
                var body = (R: Unit(accent.R * 1.12f + .015f), G: Unit(accent.G * 1.12f + .015f), B: Unit(accent.B * 1.12f + .015f));
                if (part == Part.Rim)
                {
                    (s.R, s.G, s.B, s.Coat) = (body.R * .92f + .05f, body.G * .92f + .05f, body.B * .92f + .05f, .045f);
                    Paint(accent, .10f);
                    Spread(.07f, .07f);
                }
                else
                {
                    (s.R, s.G, s.B, s.Coat) = (body.R, body.G, body.B, .03f);
                    Paint(accent, .16f);
                    Spread(.25f, .05f);
                    Track(.045f, 3);
                }
                break;
        }
        return s;
    }

    // ---- light ----

    private static float Panel(float x, float y, float halfWidth, float halfHeight, float edge) =>
        Smooth(halfWidth + edge, halfWidth - edge, Abs(x)) * Smooth(halfHeight + edge, halfHeight - edge, Abs(y));

    /// <summary>What a mirror pointing that way would show.</summary>
    private float Room(float x, float y, float z, float soft, float punch)
    {
        float light = .035f;
        if (z >= .04f)
        {
            x /= z;
            y /= z;
            light = .20f - .155f * Smooth(.15f, 1.2f, Far(x, y));
            float a = x + .47f, b = y + .55f;
            light += 5.2f * Panel(.7518f * a - .6594f * b, .6594f * a + .7518f * b, .50f, .27f, .09f);
            a = x - .92f;
            b = y - .22f;
            light += 2 * Panel(.9553f * a + .2955f * b, -.2955f * a + .9553f * b, .13f, .8f, .06f);
            light += .55f * Panel(x + .1f, y - 1.25f, .9f, .16f, .1f);
        }
        light = light * (1 - soft) + soft * (.34f + .22f * Min(light, 3));
        float power = _contrast * punch;
        return power == 1 ? light : Pow(light, power);
    }

    /// <summary>What is seen in a surface that faces one way, looked at from another.</summary>
    private float Seen(float nx, float ny, float nz, float vx, float vy, float vz, in Surface s)
    {
        float q = 1 / Sqrt(nx * nx + ny * ny + nz * nz);
        (nx, ny, nz) = (nx * q, ny * q, nz * q);
        float d = 2 * (nx * vx + ny * vy + nz * vz);
        return Room(d * nx - vx, d * ny - vy, d * nz - vz, s.Soft, s.Punch);
    }

    /// <summary>Film's shoulder: bright spots roll off instead of clipping.</summary>
    private static float Film(float c) => c * (1 + c / 2.6f) / (1 + c) * 1.32f;

    private (float R, float G, float B) Lit(Part part, float x, float y, float dent, Turned lever, bool down, uint noise, int first)
    {
        float r = Far(x - _shape.ReleaseX, y - _shape.ReleaseY) / _shape.ReleaseScale, shade = Exp(-1.89f * (_look.Kind == PlateKind.Flat ? .55f : 1) * dent);
        // Around a bright lever the usual shading is a gray cloud.
        if (!_dark && x < (_shape.LeverX + _shape.ReleaseX) / 2) shade = Pow(shade, .3f);
        if (part == Part.Plate && _look.Kind == PlateKind.Flat) return (_plate.R * shade, _plate.G * shade, _plate.B * shade);

        var s = Material(part, x, y, lever);
        const float step = .06f;
        float nx = -(Height(part, x + step, y, lever, down) - Height(part, x - step, y, lever, down)) / (2 * step) - s.Bx;
        float ny = -(Height(part, x, y + step, lever, down) - Height(part, x, y - step, lever, down)) / (2 * step) - s.By;
        float nz = 1 / Sqrt(nx * nx + ny * ny + 1);
        nx *= nz;
        ny *= nz;
        const float eye = 430;
        float vx = (_shape.Width / 2 - x) / eye, vy = (_shape.Height / 2 - y) / eye, vz = 1 / Sqrt(vx * vx + vy * vy + 1);
        vx *= vz;
        vy *= vz;
        float o1 = (noise & 65535) / 65536f, o2 = (noise >> 16) / 65536f, seen = 0, coat = 0;
        for (int i = 0; i < _rays; i++)
        {
            float a = o1 + (first + i) * .754877666f, b = o2 + (first + i) * .569840296f;
            a -= (int)a;
            b -= (int)b;
            float reach = Sqrt(-2 * Log(Max(a, 1e-3f)));
            var (cos, sin) = Circle[(int)(b * 1024) & 1023];
            float across = reach * cos * s.Across * s.Rough, along = reach * sin * s.Along * s.Rough;
            seen += Seen(nx - s.Ty * across + s.Tx * along, ny + s.Tx * across + s.Ty * along, nz, vx, vy, vz, s);
            if (i < 5 && s.Coat > 0) coat += Seen(nx + .05f * reach * cos, ny + .05f * reach * sin, nz, vx, vy, vz, s);
        }
        seen /= _rays;
        coat = coat / 5 * s.Coat;
        float sky = .30f + .95f * Unit(nx * -.42f + ny * -.5f + nz * .76f), bright = shade * _exposure;
        var c = (R: Film((s.R * seen + s.Kr * sky + coat) * bright), G: Film((s.G * seen + s.Kg * sky + coat) * bright), B: Film((s.B * seen + s.Kb * sky + coat) * bright));
        if (part < Part.Rim) return c;
        if (_yellow)
        {
            // Yellow in shadow is olive. A yellow release keeps its color there, and only the light moves over it.
            float v = Max(c.R, c.G), most = Max(_accent.R, _accent.G), keep = (.70f + .30f * Unit(v / .9f)) / most, over = Unit(v - .75f);
            c = (_accent.R * keep + over * .1f, _accent.G * keep + over * .1f, _accent.B * keep + over * .5f);
        }
        if (!down) return c;
        float deep = .62f + .22f * Smooth(27.5f, 12, r);
        return (c.R * deep, c.G * deep, c.B * deep);
    }

    // ---- pixels ----

    private PlatePatch Draw(int left, int top, int width, int height, float? turned, bool down)
    {
        // Around the piece too, or the shading at its edge would not know what is next to it.
        int over = _over, margin = (int)Ceiling(8 * _scale), x0 = Math.Max(0, left - margin), y0 = Math.Max(0, top - margin);
        int w = (Math.Min(PixelWidth, left + width + margin) - x0) * over, h = (Math.Min(PixelHeight, top + height + margin) - y0) * over;
        float unit = 1 / (_scale * over);
        var lever = new Turned(turned ?? 0);
        var parts = new Part[w * h];
        var heights = new float[w * h];
        Parallel.For(0, h, _threads, j =>
        {
            for (int i = 0; i < w; i++)
            {
                float x = (x0 * over + i + .5f) * unit, y = (y0 * over + j + .5f) * unit;
                var part = parts[j * w + i] = PartAt(x, y, turned != null, lever);
                heights[j * w + i] = Height(part, x, y, lever, down);
            }
        });
        // Where parts meet, less of the room gets in: how far a point lies under what is around it, near and far.
        var near = Blurred(heights, w, h, 1.4f);
        var middle = Blurred(heights, w, h, 3.4f);
        var far = Blurred(heights, w, h, 8);
        var pixels = new byte[width * height * 4];
        Parallel.For(0, height, _threads, row =>
        {
            for (int column = 0; column < width; column++)
            {
                float r = 0, g = 0, b = 0, solid = 0;
                uint noise = Mixed((uint)((top + row) * 8192 + left + column));
                for (int sub = 0; sub < over * over; sub++)
                {
                    int i = (left + column - x0) * over + sub % over, j = (top + row - y0) * over + sub / over, at = j * w + i;
                    float x = (x0 * over + i + .5f) * unit, y = (y0 * over + j + .5f) * unit;
                    if (InPlate(x, y) <= 0) continue;
                    float z = heights[at], dent = .179f * Max(0, near[at] - z) + .124f * Max(0, middle[at] - z) + .01f * Max(0, far[at] - z);
                    var c = Edge(x, y) ?? Lit(parts[at], x, y, dent, lever, down, noise, sub * _rays);
                    r += Unit(c.R);
                    g += Unit(c.G);
                    b += Unit(c.B);
                    solid++;
                }
                if (solid == 0) continue;
                int p = (row * width + column) * 4;
                (pixels[p], pixels[p + 1], pixels[p + 2], pixels[p + 3]) = (Shown(b / solid), Shown(g / solid), Shown(r / solid), (byte)(solid / (over * over) * 255 + .5f));
            }
        });
        return new PlatePatch(left, top, width, height, pixels);
    }

    /// <summary>The plate's raised edge: the theme's, or on a plate that is flat Windows 98's, or a line in high contrast.</summary>
    private (float R, float G, float B)? Edge(float x, float y)
    {
        if (_look.Kind != PlateKind.Flat)
            return InPlate(x, y) >= _line ? null : Min(x, y) < Min(_wide - x, _high - y) ? _edgeLight : _edgeDark;
        float right = _shape.Width - x, bottom = _shape.Height - y;
        if (!_look.Bevel) return Min(Min(x, y), Min(right, bottom)) < 1 ? _ink : null;
        return right < 1 || bottom < 1 ? (0, 0, 0) : right < 2 || bottom < 2 ? Light(0x808080) : x < 1 || y < 1 ? (1, 1, 1) : null;
    }

    /// <summary>Three box blurs, which are close to a round one.</summary>
    private float[] Blurred(float[] from, int w, int h, float reach)
    {
        int n = Math.Max(1, (int)(reach * _scale * _over / 1.8f));
        float share = 1f / (2 * n + 1);
        float[] across = new float[from.Length], both = new float[from.Length];
        for (int pass = 0; pass < 3; pass++)
        {
            var source = pass == 0 ? from : both;
            Parallel.For(0, h, _threads, y =>
            {
                int o = y * w;
                float sum = 0;
                for (int i = -n; i <= n; i++) sum += source[o + Math.Clamp(i, 0, w - 1)];
                for (int x = 0; x < w; x++)
                {
                    across[o + x] = sum * share;
                    sum += source[o + Math.Min(x + n + 1, w - 1)] - source[o + Math.Max(x - n, 0)];
                }
            });
            const int strip = 64;
            Parallel.For(0, (w + strip - 1) / strip, _threads, part =>
            {
                int start = part * strip, end = Math.Min(w, start + strip);
                Span<float> sums = stackalloc float[strip];
                sums.Clear();
                for (int i = -n; i <= n; i++)
                {
                    int o = Math.Clamp(i, 0, h - 1) * w;
                    for (int x = start; x < end; x++) sums[x - start] += across[o + x];
                }
                for (int y = 0; y < h; y++)
                {
                    int o = y * w, add = Math.Min(y + n + 1, h - 1) * w, drop = Math.Max(y - n, 0) * w;
                    for (int x = start; x < end; x++)
                    {
                        both[o + x] = sums[x - start] * share;
                        sums[x - start] += across[add + x] - across[drop + x];
                    }
                }
            });
        }
        return both;
    }

    // ---- numbers ----

    private static float[] MakeBell()
    {
        var random = new Random(1);
        var bell = new float[4096];
        for (int i = 0; i < bell.Length; i++) bell[i] = Sqrt(-2 * Log(1 - random.NextSingle())) * Cos(2 * PI * random.NextSingle());
        return bell;
    }

    private static (float, float)[] MakeCircle()
    {
        var circle = new (float, float)[1024];
        for (int i = 0; i < circle.Length; i++) circle[i] = (Cos(i * PI / 512), Sin(i * PI / 512));
        return circle;
    }

    private static uint Mixed(uint v)
    {
        v *= 2654435761;
        v ^= v >> 15;
        v *= 2246822519;
        return v ^ (v >> 13);
    }

    private static float Waver(float at)
    {
        float below = Floor(at);
        int i = (int)below;
        at -= below;
        return Bell[i & 4095] * (1 - at) + Bell[(i + 1) & 4095] * at;
    }

    /// <summary>The plate's grain, tied to the place, so a piece drawn on its own fits the rest.</summary>
    private static float Grain(float x, float y, uint which)
    {
        const float cell = .42f;
        x /= cell;
        y /= cell;
        int i = (int)x, j = (int)y;
        x -= i;
        y -= j;
        float At(int a, int b) => Bell[Mixed((uint)(b * 8192 + a) * 2 + which) & 4095];
        return (At(i, j) * (1 - x) + At(i + 1, j) * x) * (1 - y) + (At(i, j + 1) * (1 - x) + At(i + 1, j + 1) * x) * y;
    }

    private static (float R, float G, float B) Light(uint color)
    {
        static float Of(uint channel) => Pow((channel & 255) / 255f, 2.2f);
        return (Of(color >> 16), Of(color >> 8), Of(color));
    }

    private static byte Shown(float light) => (byte)(Pow(light, 1 / 2.2f) * 255 + .5f);
}
