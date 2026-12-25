using System.Buffers.Binary;
using System.IO;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace KillerShot.Scenes;

/// <summary>
/// Finds the people in a small picture. It runs Google's selfie segmentation model from the file that
/// third_party/selfie-segmenter/convert.py writes, which has the steps and their weights. Everything
/// happens on this computer. One thread at a time.
/// </summary>
internal sealed unsafe class PersonModel
{
    /// <summary>The picture and the mask are this many points wide and high.</summary>
    internal const int Side = 256;

    private enum Kind : byte { Convolution, Depthwise, Average, Scale, Add, Twice, Spread }
    private enum Follows : byte { Nothing, Relu, HardSwish, Sigmoid }
    private readonly record struct Layer(int Height, int Width, int Channels, int Buffer)
    {
        internal int Length => Height * Width * Channels;
    }
    private readonly record struct Step(Kind Kind, Follows Follows, int Kernel, int Stride, int From, int With, int To, int Weights, int Bias);

    private readonly Layer[] _layers;
    private readonly Step[] _steps;
    private readonly float[] _weights;
    // Layers that are never needed together share one of these.
    private readonly float[][] _buffers;
    private readonly float[] _gathered;

    internal PersonModel(ReadOnlySpan<byte> file)
    {
        static int Short(ReadOnlySpan<byte> bytes, int at) => BinaryPrimitives.ReadUInt16LittleEndian(bytes[at..]);
        if (!file.StartsWith("KSTM"u8) || Short(file, 4) != 1) throw new InvalidDataException("This is not a person model.");
        _layers = new Layer[Short(file, 6)];
        _buffers = new float[Short(file, 8)][];
        _steps = new Step[Short(file, 10)];
        int at = 12;
        for (int i = 0; i < _layers.Length; i++, at += 8)
            _layers[i] = new(Short(file, at), Short(file, at + 2), Short(file, at + 4), Short(file, at + 6));
        for (int i = 0; i < _steps.Length; i++, at += 20)
            _steps[i] = new((Kind)file[at], (Follows)file[at + 1], file[at + 2], file[at + 3], Short(file, at + 4), Short(file, at + 6), Short(file, at + 8),
                BinaryPrimitives.ReadInt32LittleEndian(file[(at + 12)..]), BinaryPrimitives.ReadInt32LittleEndian(file[(at + 16)..]));
        _weights = new float[(file.Length - at) / 2];
        for (int i = 0; i < _weights.Length; i++, at += 2) _weights[i] = (float)BinaryPrimitives.ReadHalfLittleEndian(file[at..]);
        for (int i = 0; i < _buffers.Length; i++) _buffers[i] = new float[_layers.Where(l => l.Buffer == i).Max(l => l.Length)];
        _gathered = new float[_steps.Where(s => s.Kind == Kind.Convolution && s.Kernel > 1)
            .Select(s => _layers[s.To].Width * s.Kernel * s.Kernel * _layers[s.From].Channels).DefaultIfEmpty().Max()];
    }

    /// <summary>The picture to look at: rows from the top, red, green and blue from 0 to 1 for each point. Run uses up what is in it.</summary>
    internal Span<float> Picture => _buffers[_layers[0].Buffer].AsSpan(0, _layers[0].Length);

    /// <summary>How sure the model is that each point shows a person, from 0 to 1. The next Run writes over it.</summary>
    internal ReadOnlySpan<float> Run()
    {
        foreach (var step in _steps) Do(step);
        var last = _layers[_steps[^1].To];
        return _buffers[last.Buffer].AsSpan(0, last.Length);
    }

    private void Do(Step step)
    {
        Layer from = _layers[step.From], to = _layers[step.To];
        fixed (float* input = _buffers[from.Buffer], output = _buffers[to.Buffer], weights = &_weights[step.Weights], bias = &_weights[step.Bias])
        {
            switch (step.Kind)
            {
                case Kind.Convolution when step.Kernel == 1: Points(input, from.Channels, output, to.Channels, to.Height * to.Width, weights, bias); break;
                case Kind.Convolution: Convolve(input, from, output, to, step.Kernel, step.Stride, weights, bias); break;
                case Kind.Depthwise: Depthwise(input, from, output, to, step.Kernel, step.Stride, weights, bias); break;
                case Kind.Average: Average(input, from, output); break;
                case Kind.Scale: fixed (float* by = _buffers[_layers[step.With].Buffer]) Scale(input, by, output, to); break;
                case Kind.Add: fixed (float* other = _buffers[_layers[step.With].Buffer]) Add(input, other, output, to.Length); break;
                case Kind.Twice: Twice(input, from, output); break;
                case Kind.Spread: Spread(input, from, output, weights, bias[0]); break;
            }
            Follow(step.Follows, output, to.Length);
        }
    }

    /// <summary>Where the kernel starts before the first point, so that the output covers the input evenly.</summary>
    private static int Before(int size, int made, int kernel, int stride) => Math.Max((made - 1) * stride + kernel - size, 0) / 2;

    /// <summary>Writes what the kernel covers for each point of a row side by side, which makes a convolution of single points of it.</summary>
    private void Convolve(float* input, Layer from, float* output, Layer to, int kernel, int stride, float* weights, float* bias)
    {
        int above = Before(from.Height, to.Height, kernel, stride), left = Before(from.Width, to.Width, kernel, stride), depth = from.Channels, inputs = kernel * kernel * depth;
        fixed (float* gathered = _gathered)
            for (int y = 0; y < to.Height; y++)
            {
                float* put = gathered;
                for (int x = 0; x < to.Width; x++)
                    for (int down = 0; down < kernel; down++)
                    {
                        int row = y * stride - above + down;
                        for (int across = 0; across < kernel; across++)
                        {
                            int column = x * stride - left + across;
                            bool inside = row >= 0 && row < from.Height && column >= 0 && column < from.Width;
                            float* get = input + (row * from.Width + column) * depth;
                            for (int c = 0; c < depth; c++) *put++ = inside ? get[c] : 0;
                        }
                    }
                Points(gathered, inputs, output + y * to.Width * to.Channels, to.Channels, to.Width, weights, bias);
            }
    }

    /// <summary>For each point, every output is the sum of all inputs times their weights. Most of the work is here. The weights come in
    /// blocks of 16 outputs, or 8 at the end, with one input after the other in a block.</summary>
    private static void Points(float* input, int inputs, float* output, int outputs, int count, float* weights, float* bias)
    {
        for (int first = 0; first < outputs; first += 16)
        {
            int wide = Math.Min(16, outputs - first), point = 0;
            float* block = weights + first * inputs;
            // A native build only takes the wide path when it asks right here, with these instructions by name.
            if (Avx.IsSupported && Fma.IsSupported)
            {
                Vector256<float> bias0 = Avx.LoadVector256(bias + first), bias1 = wide == 16 ? Avx.LoadVector256(bias + first + 8) : bias0;
                for (; point + 4 <= count; point += 4)
                {
                    float* a = input + point * inputs, b = a + inputs, c = b + inputs, d = c + inputs, put = output + point * outputs + first, w = block;
                    Vector256<float> a0 = bias0, b0 = bias0, c0 = bias0, d0 = bias0;
                    if (wide == 16)
                    {
                        Vector256<float> a1 = bias1, b1 = bias1, c1 = bias1, d1 = bias1;
                        for (int i = 0; i < inputs; i++, w += 16)
                        {
                            Vector256<float> w0 = Avx.LoadVector256(w), w1 = Avx.LoadVector256(w + 8);
                            var value = Avx.BroadcastScalarToVector256(a + i);
                            a0 = Fma.MultiplyAdd(value, w0, a0); a1 = Fma.MultiplyAdd(value, w1, a1);
                            value = Avx.BroadcastScalarToVector256(b + i);
                            b0 = Fma.MultiplyAdd(value, w0, b0); b1 = Fma.MultiplyAdd(value, w1, b1);
                            value = Avx.BroadcastScalarToVector256(c + i);
                            c0 = Fma.MultiplyAdd(value, w0, c0); c1 = Fma.MultiplyAdd(value, w1, c1);
                            value = Avx.BroadcastScalarToVector256(d + i);
                            d0 = Fma.MultiplyAdd(value, w0, d0); d1 = Fma.MultiplyAdd(value, w1, d1);
                        }
                        Avx.Store(put + 8, a1); Avx.Store(put + outputs + 8, b1); Avx.Store(put + 2 * outputs + 8, c1); Avx.Store(put + 3 * outputs + 8, d1);
                    }
                    else
                        for (int i = 0; i < inputs; i++, w += 8)
                        {
                            var w0 = Avx.LoadVector256(w);
                            a0 = Fma.MultiplyAdd(Avx.BroadcastScalarToVector256(a + i), w0, a0);
                            b0 = Fma.MultiplyAdd(Avx.BroadcastScalarToVector256(b + i), w0, b0);
                            c0 = Fma.MultiplyAdd(Avx.BroadcastScalarToVector256(c + i), w0, c0);
                            d0 = Fma.MultiplyAdd(Avx.BroadcastScalarToVector256(d + i), w0, d0);
                        }
                    Avx.Store(put, a0); Avx.Store(put + outputs, b0); Avx.Store(put + 2 * outputs, c0); Avx.Store(put + 3 * outputs, d0);
                }
            }
            // Processors without those instructions do all points here, and the others the last few.
            for (; point < count; point++)
            {
                float* get = input + point * inputs, put = output + point * outputs + first;
                for (int o = 0; o < wide; o += 8)
                {
                    Vector128<float> low = Vector128.Load(bias + first + o), high = Vector128.Load(bias + first + o + 4);
                    float* w = block + o;
                    for (int i = 0; i < inputs; i++, w += wide)
                    {
                        var value = Vector128.Create(get[i]);
                        low = Vector128.MultiplyAddEstimate(value, Vector128.Load(w), low);
                        high = Vector128.MultiplyAddEstimate(value, Vector128.Load(w + 4), high);
                    }
                    low.Store(put + o);
                    high.Store(put + o + 4);
                }
            }
        }
    }

    /// <summary>Every channel by itself, summed over the points around each one. Past an edge there is nothing to add.</summary>
    private static void Depthwise(float* input, Layer from, float* output, Layer to, int kernel, int stride, float* weights, float* bias)
    {
        int above = Before(from.Height, to.Height, kernel, stride), left = Before(from.Width, to.Width, kernel, stride), channels = from.Channels;
        for (int y = 0; y < to.Height; y++)
            for (int x = 0; x < to.Width; x++, output += channels)
            {
                int row = y * stride - above, column = x * stride - left;
                int top = Math.Max(0, -row), bottom = Math.Min(kernel, from.Height - row), start = Math.Max(0, -column), end = Math.Min(kernel, from.Width - column);
                for (int c = 0; c < channels; c += 8)
                {
                    if (Avx.IsSupported && Fma.IsSupported)
                    {
                        var sum = Avx.LoadVector256(bias + c);
                        for (int j = top; j < bottom; j++)
                        {
                            float* get = input + ((row + j) * from.Width + column + start) * channels + c, w = weights + (j * kernel + start) * channels + c;
                            for (int i = start; i < end; i++, get += channels, w += channels) sum = Fma.MultiplyAdd(Avx.LoadVector256(get), Avx.LoadVector256(w), sum);
                        }
                        Avx.Store(output + c, sum);
                        continue;
                    }
                    Vector128<float> low = Vector128.Load(bias + c), high = Vector128.Load(bias + c + 4);
                    for (int j = top; j < bottom; j++)
                    {
                        float* get = input + ((row + j) * from.Width + column + start) * channels + c, w = weights + (j * kernel + start) * channels + c;
                        for (int i = start; i < end; i++, get += channels, w += channels)
                        {
                            low = Vector128.MultiplyAddEstimate(Vector128.Load(get), Vector128.Load(w), low);
                            high = Vector128.MultiplyAddEstimate(Vector128.Load(get + 4), Vector128.Load(w + 4), high);
                        }
                    }
                    low.Store(output + c);
                    high.Store(output + c + 4);
                }
            }
    }

    private static void Average(float* input, Layer from, float* output)
    {
        new Span<float>(output, from.Channels).Clear();
        int points = from.Height * from.Width;
        for (int i = 0; i < points; i++, input += from.Channels)
            for (int c = 0; c < from.Channels; c += 4) (Vector128.Load(output + c) + Vector128.Load(input + c)).Store(output + c);
        for (int c = 0; c < from.Channels; c++) output[c] /= points;
    }

    private static void Scale(float* input, float* by, float* output, Layer to)
    {
        for (int end = to.Length, at = 0; at < end; at += to.Channels)
            for (int c = 0; c < to.Channels; c += 4) (Vector128.Load(input + at + c) * Vector128.Load(by + c)).Store(output + at + c);
    }

    private static void Add(float* input, float* other, float* output, int length)
    {
        for (int i = 0; i < length; i += 4) (Vector128.Load(input + i) + Vector128.Load(other + i)).Store(output + i);
    }

    /// <summary>Twice as wide and high. A new point lies a quarter of the way to the next old one, or on it at an edge.</summary>
    private static void Twice(float* input, Layer from, float* output)
    {
        static int Other(int at, int size) => Math.Clamp((at & 1) == 0 ? at / 2 - 1 : at / 2 + 1, 0, size - 1);
        int channels = from.Channels, stride = from.Width * channels;
        for (int y = 0; y < from.Height * 2; y++)
        {
            float* near = input + y / 2 * stride, far = input + Other(y, from.Height) * stride;
            for (int x = 0; x < from.Width * 2; x++, output += channels)
            {
                int here = x / 2 * channels, there = Other(x, from.Width) * channels;
                for (int c = 0; c < channels; c += 4)
                    (Vector128.Load(near + here + c) * 0.5625f + (Vector128.Load(near + there + c) + Vector128.Load(far + here + c)) * 0.1875f
                        + Vector128.Load(far + there + c) * 0.0625f).Store(output + c);
            }
        }
    }

    /// <summary>Makes a square of two by two points out of each one, with a single channel.</summary>
    private static void Spread(float* input, Layer from, float* output, float* weights, float bias)
    {
        int channels = from.Channels, wide = from.Width * 2;
        for (int y = 0; y < from.Height; y++)
            for (int x = 0; x < from.Width; x++, input += channels)
                for (int part = 0; part < 4; part++)
                {
                    var sum = Vector128<float>.Zero;
                    for (int c = 0; c < channels; c += 4) sum = Vector128.MultiplyAddEstimate(Vector128.Load(input + c), Vector128.Load(weights + part * channels + c), sum);
                    output[(y * 2 + part / 2) * wide + x * 2 + part % 2] = Vector128.Sum(sum) + bias;
                }
    }

    private static void Follow(Follows what, float* values, int length)
    {
        switch (what)
        {
            case Follows.Relu:
                for (int i = 0; i < length; i += 4) Vector128.Max(Vector128.Load(values + i), Vector128<float>.Zero).Store(values + i);
                break;
            case Follows.HardSwish:
                for (int i = 0; i < length; i += 4)
                {
                    var value = Vector128.Load(values + i);
                    (value * Vector128.Min(Vector128.Max(value + Vector128.Create(3f), Vector128<float>.Zero), Vector128.Create(6f)) * (1 / 6f)).Store(values + i);
                }
                break;
            case Follows.Sigmoid:
                for (int i = 0; i < length; i++) values[i] = 1 / (1 + MathF.Exp(-values[i]));
                break;
        }
    }
}
