namespace KillerShot.Scenes;

/// <summary>Turns a picture into NV12, the layout webcams deliver: full-size brightness, then color
/// at half size. BT.709 studio range, as HD video uses.</summary>
internal static unsafe class Nv12
{
    /// <param name="nv12">Width * Height * 3 / 2 bytes. Both sizes are even.</param>
    internal static void From(SceneFrame frame, byte[] nv12)
    {
        fixed (byte* target = nv12) From(frame, target);
    }

    internal static void From(SceneFrame frame, byte* nv12)
    {
        int width = frame.Width, height = frame.Height;
        Parallel.For(0, height / 2, pair =>
        {
            fixed (byte* pixels = frame.Pixels)
            {
                byte* upper = pixels + (long)pair * 2 * width * 4, lower = upper + width * 4;
                byte* bright = nv12 + (long)pair * 2 * width, brightBelow = bright + width;
                byte* color = nv12 + (long)height * width + (long)pair * width;
                for (int x = 0; x < width; x += 2, upper += 8, lower += 8)
                {
                    bright[x] = Brightness(upper);
                    bright[x + 1] = Brightness(upper + 4);
                    brightBelow[x] = Brightness(lower);
                    brightBelow[x + 1] = Brightness(lower + 4);
                    int b = upper[0] + upper[4] + lower[0] + lower[4], g = upper[1] + upper[5] + lower[1] + lower[5], r = upper[2] + upper[6] + lower[2] + lower[6];
                    // Sums of four pixels, so two more bits to shift out than for brightness.
                    color[x] = (byte)((-6596 * r - 22189 * g + 28785 * b + (128 << 18) + (1 << 17)) >> 18);
                    color[x + 1] = (byte)((28785 * r - 26145 * g - 2640 * b + (128 << 18) + (1 << 17)) >> 18);
                }
            }
        });
    }

    private static byte Brightness(byte* bgr) => (byte)((11966 * bgr[2] + 40254 * bgr[1] + 4064 * bgr[0] + (16 << 16) + (1 << 15)) >> 16);
}

/// <summary>
/// Writes pictures into the memory shared with the camera, which Windows runs in its own service.
/// There are three slots. A frame always goes into the slot after the newest one, and a slot's
/// counter is odd while it is being written, so the camera can tell a finished picture.
/// </summary>
internal sealed unsafe class CameraFrameWriter(byte* memory, int width, int height)
{
    internal const int Slots = 3, HeaderBytes = 4096;
    internal static long SizeFor(int width, int height) => HeaderBytes + (long)width * height * 3 / 2 * Slots;

    /// <param name="clock">Milliseconds since Windows started. The camera shows a blank picture once it is two seconds old.</param>
    internal void Write(SceneFrame frame, long clock)
    {
        if (frame.Width != width || frame.Height != height) throw new ArgumentException("The picture is not the camera's size.", nameof(frame));
        ref int latest = ref *(int*)(memory + 4);
        int slot = (int)((uint)Volatile.Read(ref latest) % Slots + 1) % Slots;
        ref int counter = ref *(int*)(memory + 8 + slot * 4);
        // A sender that died half way leaves the counter odd. Starting from the even number below it
        // keeps odd meaning busy.
        int before = Volatile.Read(ref counter) & ~1;
        Interlocked.Exchange(ref counter, before + 1);
        Nv12.From(frame, memory + HeaderBytes + (long)width * height * 3 / 2 * slot);
        Interlocked.Exchange(ref counter, before + 2);
        Interlocked.Exchange(ref latest, slot);
        Interlocked.Exchange(ref *(long*)(memory + 24), clock);
        Interlocked.Increment(ref *(int*)(memory + 32));
    }
}
