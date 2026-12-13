namespace KillerShot.Scenes;

/// <summary>How one scene changes to the next.</summary>
internal enum SceneTransition { Fade, Slide, Cut }

internal static class SceneTransitions
{
    /// <summary>Draws the moment <paramref name="t"/> of the way (0 to 1) from one scene to the next.
    /// All three pictures are the same size.</summary>
    internal static void Blend(SceneTransition how, SceneFrame from, SceneFrame to, double t, SceneFrame target)
    {
        t = Math.Clamp(t, 0, 1);
        if (how == SceneTransition.Cut) t = 1;
        int row = target.Width * 4;
        if (how == SceneTransition.Slide)
        {
            int moved = (int)Math.Round(target.Width * t) * 4;
            Parallel.For(0, target.Height, y =>
            {
                Buffer.BlockCopy(from.Pixels, y * row + moved, target.Pixels, y * row, row - moved);
                Buffer.BlockCopy(to.Pixels, y * row, target.Pixels, y * row + row - moved, moved);
            });
            return;
        }
        uint amount = (uint)Math.Round(t * 256);
        Parallel.For(0, target.Height, y =>
        {
            var a = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(from.Pixels.AsSpan(y * row, row));
            var b = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(to.Pixels.AsSpan(y * row, row));
            var output = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(target.Pixels.AsSpan(y * row, row));
            for (int x = 0; x < output.Length; x++) output[x] = SceneCompositor.Mix(a[x], b[x], amount);
        });
    }
}
