namespace KillerShot.Scenes;

/// <summary>One effect a source can have. The Scenes page shows a row for each entry in
/// SourceEffects.All: a check box when it only goes from 0 to 1, otherwise a slider.</summary>
/// <param name="Name">What a saved scene calls it. Never change one that has shipped.</param>
/// <param name="Apply">Changes the picture it is given, at the strength it is given.</param>
internal sealed record SourceEffect(string Name, double Least, double Most, Action<SceneFrame, double> Apply)
{
    internal bool IsSwitch => Least == 0 && Most == 1;

    /// <summary>What an effect does that treats the people in the picture differently from the rest. It has no Apply then.</summary>
    internal Action<PersonMask, SceneFrame>? AroundPeople { get; init; }

    /// <summary>It only changes colors, so it also works on what KillerShot draws itself: text and the built-in wallpaper.</summary>
    internal bool OnlyColors { get; init; }

    /// <summary>The page offers it for this source. A screen has nobody in it, and all of it would count as background.</summary>
    internal bool Suits(SceneSource source) => source.IsDrawn ? OnlyColors
        : AroundPeople == null || source.Kind is SourceKind.Webcam or SourceKind.Picture;
}

/// <summary>
/// The effects, in the order they run. They change a source before it goes into the picture, so an
/// effect on the webcam never touches the screen behind it. To add one, add a line to the list.
/// </summary>
internal static class SourceEffects
{
    internal static readonly IReadOnlyList<SourceEffect> All =
    [
        // These two come first, so the others change the picture that is left.
        new("BackgroundBlur", 0, 1, Nothing) { AroundPeople = (people, frame) => people.Blur(frame) },
        new("BackgroundRemove", 0, 1, Nothing) { AroundPeople = (people, frame) => people.Remove(frame) },
        new("GreenScreen", 0, 1, RemoveGreen),
        new("Brightness", -100, 100, (frame, amount) => Recolor(frame, value => value + amount * 2.55)) { OnlyColors = true },
        new("Contrast", -100, 100, (frame, amount) => Recolor(frame, value => 128 + (value - 128) * (1 + amount / 100))) { OnlyColors = true },
        new("Blur", 0, 100, Blur),
    ];

    /// <summary>One of the source's effects has to know where the people are.</summary>
    internal static bool NeedsPeople(SceneSource source) => All.Any(e => e.AroundPeople != null && Strength(source, e) != 0);

    private static double Strength(SceneSource source, SourceEffect effect) =>
        source.Effects.TryGetValue(effect.Name, out double amount) && double.IsFinite(amount) ? Math.Clamp(amount, effect.Least, effect.Most) : 0;

    private static void Nothing(SceneFrame frame, double amount) { }

    /// <summary>The source's picture with its effects. Without any it is the same picture, not a copy.</summary>
    /// <param name="reuse">A picture to write the result into when it has the right size.</param>
    /// <param name="people">Where the people are, for a source that NeedsPeople.</param>
    internal static SceneFrame Apply(SceneSource source, SceneFrame frame, SceneFrame? reuse = null, PersonMask? people = null)
    {
        SceneFrame? changed = null;
        foreach (var effect in All)
        {
            double amount = Strength(source, effect);
            // One that a source had while it was a picture stays out once the wallpaper is back.
            if (amount == 0 || source.IsDrawn && !effect.OnlyColors) continue;
            if (changed == null)
            {
                changed = reuse?.Width == frame.Width && reuse.Height == frame.Height ? reuse : new SceneFrame(frame.Width, frame.Height);
                Buffer.BlockCopy(frame.Pixels, 0, changed.Pixels, 0, frame.Pixels.Length);
            }
            // Without a mask everything counts as background, which is the safe way to be wrong.
            if (effect.AroundPeople != null) effect.AroundPeople(people ??= new PersonMask(), changed);
            else effect.Apply(changed, amount);
        }
        return changed ?? frame;
    }

    private static void Recolor(SceneFrame frame, Func<double, double> change)
    {
        var table = new byte[256];
        for (int i = 0; i < 256; i++) table[i] = (byte)Math.Clamp(Math.Round(change(i)), 0, 255);
        int row = frame.Width * 4;
        Parallel.For(0, frame.Height, y =>
        {
            var pixels = frame.Pixels.AsSpan(y * row, row);
            for (int i = 0; i < pixels.Length; i += 4)
            {
                int alpha = pixels[i + 3];
                if (alpha == 0) continue;
                for (int c = i; c < i + 3; c++)
                    pixels[c] = alpha == 255 ? table[pixels[c]] : (byte)(table[Math.Min(255, pixels[c] * 255 / alpha)] * alpha / 255);
            }
        });
    }

    /// <summary>Removes a green backdrop. What counts is how far green stands above the other two
    /// colors for the pixel's own brightness, so shadows on the cloth go too and gray never does.</summary>
    private static void RemoveGreen(SceneFrame frame, double amount)
    {
        const double starts = 0.15, gone = 0.35;
        int row = frame.Width * 4;
        Parallel.For(0, frame.Height, y =>
        {
            var pixels = frame.Pixels.AsSpan(y * row, row);
            for (int i = 0; i < pixels.Length; i += 4)
            {
                int blue = pixels[i], green = pixels[i + 1], red = pixels[i + 2], other = Math.Max(blue, red);
                if (green <= other) continue;
                // The 24 keeps the noise in near-black pixels from reading as a strong green.
                double greenness = (green - other) / (double)(green + 24);
                if (greenness <= starts) continue;
                double keep = Math.Clamp((gone - greenness) / (gone - starts), 0, 1);
                // What is left at an edge loses its green tint along with part of its alpha.
                pixels[i] = (byte)(blue * keep);
                pixels[i + 1] = (byte)(other * keep);
                pixels[i + 2] = (byte)(red * keep);
                pixels[i + 3] = (byte)(pixels[i + 3] * keep);
            }
        });
    }

    /// <summary>Three box blurs in a row, which is close to a Gaussian and costs the same at any strength.</summary>
    internal static void Blur(SceneFrame frame, double amount)
    {
        int radius = (int)Math.Round(Math.Min(frame.Width, frame.Height) * amount / 100 * 0.04);
        Soften(frame, Math.Max(1, radius));
    }

    /// <summary>Blurs by a number of pixels: three passes that each reach this far.</summary>
    internal static void Soften(SceneFrame frame, int radius)
    {
        byte[] other = System.Buffers.ArrayPool<byte>.Shared.Rent(frame.Pixels.Length);
        for (int pass = 0; pass < 3; pass++)
        {
            BlurAcross(frame.Pixels, other, frame.Width, frame.Height, radius);
            BlurDown(other, frame.Pixels, frame.Width * 4, frame.Height, radius);
        }
        System.Buffers.ArrayPool<byte>.Shared.Return(other);
    }

    // Both keep a running sum: the next pixel comes in, the last one goes out. Past an edge the
    // edge pixel repeats. The sums are divided by multiplying with 65536 / count.

    private static void BlurAcross(byte[] from, byte[] to, int width, int height, int radius)
    {
        int count = radius * 2 + 1, share = 65536 / count;
        Parallel.For(0, height, y =>
        {
            var source = from.AsSpan(y * width * 4, width * 4);
            var target = to.AsSpan(y * width * 4, width * 4);
            for (int c = 0; c < 4; c++)
            {
                int first = source[c], last = source[c + (width - 1) * 4];
                int sum = first * (radius + 1);
                for (int i = 1; i <= radius; i++) sum += i < width ? source[c + i * 4] : last;
                for (int i = 0; i < width; i++)
                {
                    target[c + i * 4] = (byte)(sum * share + 65535 >> 16);
                    int enters = i + radius + 1, leaves = i - radius;
                    sum += (enters < width ? source[c + enters * 4] : last) - (leaves >= 0 ? source[c + leaves * 4] : first);
                }
            }
        });
    }

    /// <summary>Works down strips a few hundred bytes wide, so each row it needs is still in the cache.</summary>
    private static void BlurDown(byte[] from, byte[] to, int stride, int height, int radius)
    {
        const int strip = 512;
        int count = radius * 2 + 1, share = 65536 / count;
        Parallel.For(0, (stride + strip - 1) / strip, index =>
        {
            int left = index * strip, wide = Math.Min(strip, stride - left);
            ReadOnlySpan<byte> Row(int y) => from.AsSpan(Math.Clamp(y, 0, height - 1) * stride + left, wide);
            Span<int> sums = stackalloc int[wide];
            sums.Clear();
            for (int y = -radius; y <= radius; y++)
            {
                var row = Row(y);
                for (int x = 0; x < sums.Length; x++) sums[x] += row[x];
            }
            for (int y = 0; y < height; y++)
            {
                var target = to.AsSpan(y * stride + left, wide);
                ReadOnlySpan<byte> enters = Row(y + radius + 1), leaves = Row(y - radius);
                for (int x = 0; x < sums.Length; x++)
                {
                    target[x] = (byte)(sums[x] * share + 65535 >> 16);
                    sums[x] += enters[x] - leaves[x];
                }
            }
        });
    }
}
