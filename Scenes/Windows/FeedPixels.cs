using System.Numerics;
using System.Runtime.InteropServices;

namespace KillerShot.Scenes;

internal static class FeedPixels
{
    /// <summary>Screens and webcams leave anything at all in the fourth byte, and scenes read it as
    /// how opaque a pixel is.</summary>
    internal static void MakeOpaque(Span<byte> bgra)
    {
        var pixels = MemoryMarshal.Cast<byte, uint>(bgra);
        var opaque = new Vector<uint>(0xFF000000);
        int i = 0;
        for (; i <= pixels.Length - Vector<uint>.Count; i += Vector<uint>.Count)
            (new Vector<uint>(pixels[i..]) | opaque).CopyTo(pixels[i..]);
        for (; i < pixels.Length; i++) pixels[i] |= 0xFF000000;
    }

    /// <summary>The same for a window, except for its rounded corners, which stay see-through: in the
    /// rows of a corner, the pixels from the side up to the first opaque one. A row without one
    /// that close to the side is glass, not a corner.</summary>
    internal static void MakeOpaqueInside(Span<byte> bgra, int width, int height)
    {
        int corner = Math.Min(32, Math.Min(width, height) / 2);
        for (int y = 0; y < height; y++)
        {
            var row = bgra.Slice(y * width * 4, width * 4);
            int left = 0, right = 0;
            if (y < corner || y >= height - corner)
            {
                while (left < corner && row[left * 4 + 3] != 255) left++;
                while (right < corner && row[(width - 1 - right) * 4 + 3] != 255) right++;
                if (left == corner) left = 0;
                if (right == corner) right = 0;
            }
            MakeOpaque(row[(left * 4)..((width - right) * 4)]);
        }
    }
}
