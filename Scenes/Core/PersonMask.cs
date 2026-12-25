using System.Diagnostics;
using System.IO;
using System.Runtime.Intrinsics;

namespace KillerShot.Scenes;

/// <summary>
/// Follows the people in the pictures of one feed, and blurs or removes everything else. The model runs
/// beside the drawing thread. Whatever isn't known to be a person counts as background: before the first
/// mask, and for good when the model fails, that is the whole picture, so a room never shows by mistake.
/// </summary>
/// <param name="patience">How many milliseconds a picture waits for its own mask, where masks are that quick. Then the edge
/// stays on a person who moves.</param>
internal sealed class PersonMask(byte[]? file = null, double patience = 14)
{
    private const int Side = PersonModel.Side;
    // Where a mask takes longer than Slow, there are 15 of them a second, so the rest of the computer keeps some time.
    private const double Slow = 30, SlowPause = 1000.0 / 15;
    // When this long went by between two pictures, the person may be somewhere else. A scene without the effect was on, or the
    // camera stood still.
    private const double Gap = 500;

    private readonly object _gate = new();
    private PersonModel? _model;
    private float[] _mask = new float[Side * Side], _next = new float[Side * Side];
    private readonly float[] _picture = new float[Side * Side * 3];
    private Task _work = Task.CompletedTask;
    private long _seen = -1, _newest = -1, _newestAt, _version, _startedAt;
    private double _took = double.MaxValue;
    private bool _any, _broken;
    private int _gaps;

    /// <summary>Goes up with every new mask.</summary>
    internal long Version { get { lock (_gate) return _version; } }

    /// <summary>Looks at a picture of the feed, unless the model is still busy with an earlier one. Only the drawing thread calls this
    /// and the two methods that use the mask.</summary>
    internal void Look(SceneFrame frame, long picture)
    {
        if (picture != _newest)
        {
            long now = Stopwatch.GetTimestamp();
            if (_newest >= 0 && Stopwatch.GetElapsedTime(_newestAt, now).TotalMilliseconds > Gap) Forget();
            (_newest, _newestAt) = (picture, now);
        }
        if (picture == _seen || _broken || !_work.IsCompleted) return;
        if (_took is > Slow and < double.MaxValue && Stopwatch.GetElapsedTime(_startedAt).TotalMilliseconds < SlowPause) return;
        _seen = picture;
        // The feed goes on to fill its buffer, so the worker gets a small copy.
        Shrink(frame, _picture);
        _startedAt = Stopwatch.GetTimestamp();
        int gaps = _gaps;
        _work = Task.Run(() => Work(gaps));
        if (_took < patience) _work.Wait(TimeSpan.FromMilliseconds(patience));
    }

    /// <summary>Back to knowing nothing, so everything is background until the next mask.</summary>
    private void Forget()
    {
        lock (_gate)
        {
            _mask = new float[Side * Side];
            _any = false;
            _version++;
            _gaps++;
        }
    }

    private void Work(int gaps)
    {
        try
        {
            long start = Stopwatch.GetTimestamp();
            bool first = _model == null;
            _model ??= new PersonModel(file ?? ModelFile());
            _picture.CopyTo(_model.Picture);
            var sure = _model.Run();
            for (int i = 0; i < sure.Length; i++)
            {
                // Where the model wavers, the last mask counts too, or the edge would flicker.
                float now = sure[i], doubt = 1 - Math.Abs(now * 2 - 1);
                _next[i] = _any ? now + (_mask[i] - now) * doubt * 0.6f : now;
            }
            lock (_gate)
            {
                // A mask of a picture from before the gap is as old as the one that was forgotten.
                if (gaps == _gaps)
                {
                    (_mask, _next) = (_next, _mask);
                    _any = true;
                    _version++;
                }
            }
            // The first run also reads the model, and compiles it on Windows.
            if (!first) _took = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }
        catch (Exception error)
        {
            Trace.WriteLine($"KillerShot: the background can't be told from the person: {error}");
            // An old mask would let the room through as soon as the person moves.
            _broken = true;
            Forget();
        }
    }

    private static byte[] ModelFile()
    {
        using var stream = typeof(PersonMask).Assembly.GetManifestResourceStream("person-mask.bin") ?? throw new FileNotFoundException("The person model is missing.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>The whole picture squeezed into the model's square, each point the average of up to 16 of the picture's.</summary>
    private static void Shrink(SceneFrame frame, float[] small)
    {
        const int most = 4;
        int across = Math.Clamp(frame.Width / Side, 1, most), down = Math.Clamp(frame.Height / Side, 1, most);
        float share = 1f / (across * down * 255);
        Parallel.For(0, Side, y =>
        {
            for (int x = 0, to = y * Side * 3; x < Side; x++, to += 3)
            {
                int blue = 0, green = 0, red = 0;
                for (int j = 0; j < down; j++)
                    for (int i = 0; i < across; i++)
                    {
                        int row = (y * down + j) * frame.Height / (Side * down), column = (x * across + i) * frame.Width / (Side * across), at = (row * frame.Width + column) * 4;
                        blue += frame.Pixels[at];
                        green += frame.Pixels[at + 1];
                        red += frame.Pixels[at + 2];
                    }
                (small[to], small[to + 1], small[to + 2]) = (red * share, green * share, blue * share);
            }
        });
    }

    /// <summary>Makes everything but the people clear, so what is behind the source shows.</summary>
    internal void Remove(SceneFrame frame)
    {
        ForEachRow(frame, _mask, (row, keep, _) =>
        {
            for (int i = 0; i < keep.Length; i++)
            {
                int share = keep[i], at = i * 4;
                if (share == 256) continue;
                if (share == 0) { row.Slice(at, 4).Clear(); continue; }
                for (int c = at; c < at + 4; c++) row[c] = (byte)(row[c] * share >> 8);
            }
        });
    }

    /// <summary>Blurs everything but the people. The people are left out of the blur, or they would have a glow around them.</summary>
    internal void Blur(SceneFrame frame)
    {
        // At a quarter of the size, which looks the same once it is blurred and is much less work.
        const int part = 4;
        var small = new SceneFrame((frame.Width + part - 1) / part, (frame.Height + part - 1) / part);
        // The worker may finish a newer mask meanwhile. One picture gets one mask.
        float[] mask = _mask;
        var (_, columns, shares) = Columns(small.Width);
        Parallel.For(0, small.Height, y =>
        {
            Span<int> keep = stackalloc int[small.Width];
            Row(mask, (y + 0.5f) / small.Height, columns, shares, keep);
            int down = Math.Min(part, frame.Height - y * part);
            for (int x = 0; x < small.Width; x++)
            {
                int across = Math.Min(part, frame.Width - x * part), weight = 256 - keep[x], to = (y * small.Width + x) * 4;
                if (weight == 0) continue;
                for (int c = 0; c < 4; c++)
                {
                    int sum = 0;
                    for (int j = 0; j < down; j++)
                        for (int i = 0; i < across; i++) sum += frame.Pixels[((y * part + j) * frame.Width + x * part + i) * 4 + c];
                    small.Pixels[to + c] = (byte)(sum * weight / (across * down * 256));
                }
            }
        });
        SourceEffects.Blur(small, 70);
        // Behind the middle of a person nothing is known. The average of the rest stands in there.
        long blue = 0, green = 0, red = 0, alpha = 0;
        for (int i = 0; i < small.Pixels.Length; i += 4)
        {
            blue += small.Pixels[i];
            green += small.Pixels[i + 1];
            red += small.Pixels[i + 2];
            alpha += small.Pixels[i + 3];
        }
        const float little = 2;
        var usual = alpha == 0 ? Vector128<float>.Zero : Vector128.Create((float)blue, green, red, alpha) * (little / alpha);
        // The blurred colors at full strength. The fourth number is 1, so a point keeps its own alpha.
        var soft = new float[small.Pixels.Length];
        for (int i = 0; i < soft.Length; i += 4)
            ((Four(small.Pixels, i) + usual) * (1 / (small.Pixels[i + 3] + little))).WithElement(3, 1f).CopyTo(soft, i);
        ForEachRow(frame, mask, (row, keep, y) =>
        {
            float down = Math.Max(0, (y + 0.5f) / part - 0.5f);
            int top = Math.Min((int)down, small.Height - 1), bottom = Math.Min(top + 1, small.Height - 1);
            down -= top;
            // The row of soft colors at this height, with its last point twice.
            Span<float> across = stackalloc float[(small.Width + 1) * 4];
            for (int i = 0; i < small.Width * 4; i += 4)
                (Vector128.Create(soft, top * small.Width * 4 + i) * (1 - down) + Vector128.Create(soft, bottom * small.Width * 4 + i) * down).CopyTo(across[i..]);
            across.Slice((small.Width - 1) * 4, 4).CopyTo(across[(small.Width * 4)..]);
            for (int x = 0; x < keep.Length; x++)
            {
                int share = keep[x], at = x * 4, own = row[at + 3];
                if (share == 256 || own == 0) continue;
                float right = Math.Max(0, (x + 0.5f) / part - 0.5f);
                int left = (int)right;
                right -= left;
                var color = Vector128.Create<float>(across.Slice(left * 4, 4)) * (1 - right) + Vector128.Create<float>(across.Slice(left * 4 + 4, 4)) * right;
                var mixed = Vector128.ConvertToInt32(Four(row, at) * (share / 256f) + color * (own * (256 - share) / 256f) + Vector128.Create(0.5f));
                BitConverter.TryWriteBytes(row[at..], Vector128.Narrow(Vector128.Narrow(mixed, mixed), Vector128<short>.Zero).AsUInt32().ToScalar());
            }
        });
    }

    /// <summary>The four bytes of a point as numbers.</summary>
    private static Vector128<float> Four(ReadOnlySpan<byte> pixels, int at) =>
        Vector128.ConvertToSingle(Vector128.WidenLower(Vector128.WidenLower(Vector128.CreateScalar(BitConverter.ToUInt32(pixels.Slice(at, 4))).AsByte())).AsInt32());

    private delegate void OnRow(Span<byte> row, ReadOnlySpan<int> keep, int y);

    /// <summary>Hands over each row of the picture with how much of every point is a person, from 0 to 256.</summary>
    private static void ForEachRow(SceneFrame frame, float[] mask, OnRow change)
    {
        var (width, columns, shares) = Columns(frame.Width);
        Parallel.For(0, frame.Height, y =>
        {
            Span<int> keep = stackalloc int[width];
            Row(mask, (y + 0.5f) / frame.Height, columns, shares, keep);
            change(frame.Pixels.AsSpan(y * width * 4, width * 4), keep, y);
        });
    }

    /// <summary>For each point of a row, the mask's column to its left and the share of the one to its right.</summary>
    private static (int Width, int[] Columns, float[] Shares) Columns(int width)
    {
        var columns = new int[width];
        var shares = new float[width];
        for (int x = 0; x < width; x++)
        {
            float at = Math.Clamp((x + 0.5f) / width * Side - 0.5f, 0, Side - 1);
            columns[x] = Math.Min((int)at, Side - 2);
            shares[x] = at - columns[x];
        }
        return (width, columns, shares);
    }

    private static void Row(float[] mask, float down, int[] columns, float[] shares, Span<int> keep)
    {
        float at = Math.Clamp(down * Side - 0.5f, 0, Side - 1);
        int top = Math.Min((int)at, Side - 2);
        at -= top;
        Span<float> row = stackalloc float[Side];
        for (int i = 0; i < Side; i++) row[i] = mask[top * Side + i] * (1 - at) + mask[(top + 1) * Side + i] * at;
        for (int x = 0; x < keep.Length; x++)
        {
            float sure = row[columns[x]] * (1 - shares[x]) + row[columns[x] + 1] * shares[x];
            // The model's edge is a few points wide and has some of the room in it, so only its inner part counts.
            sure = Math.Clamp((sure - 0.4f) / 0.45f, 0, 1);
            keep[x] = (int)(sure * sure * (3 - 2 * sure) * 256 + 0.5f);
        }
    }
}
