using System.Diagnostics;
using System.Runtime.Intrinsics.X86;
using KillerShot.Scenes;

// PersonMask                      runs the checks
// PersonMask --pictures <folder>  writes the drawn pictures, 256 by 256 with three bytes a pixel, for recording new masks
// PersonMask --time               how long one mask takes on this computer
// PersonMask --run <model file> <picture> <out>  what a model file makes of a picture, as 32-bit numbers
internal static class Program
{
    private static int _failed;

    private static int Main(string[] args)
    {
        if (args is ["--pictures", var folder])
        {
            foreach (bool sure in new[] { true, false }) File.WriteAllBytes(Path.Combine(folder, Name(sure) + ".rgb"), Drawn(sure));
            return 0;
        }
        if (args is ["--run", var file, var picture, var result])
        {
            var model = new PersonModel(File.ReadAllBytes(file));
            Fill(model, File.ReadAllBytes(picture));
            File.WriteAllBytes(result, System.Runtime.InteropServices.MemoryMarshal.AsBytes(model.Run()).ToArray());
            return 0;
        }
        if (args is ["--time"]) { Time(); return 0; }

        Console.WriteLine($"AVX2 {Avx2.IsSupported}, FMA {Fma.IsSupported}");
        ModelMatches();
        HidesWithoutMask();
        ForgetsAnOldMask();
        HidesTheRoom();
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed;
    }

    private static void Check(string what, bool ok, string found)
    {
        Console.WriteLine(ok ? "ok   " + what : $"FAIL {what} ({found})");
        if (!ok) _failed++;
    }

    private static string Name(bool sure) => sure ? "clear" : "unsure";

    /// <summary>A head and shoulders. With hair and some shade the model is sure of it. Without them it is in doubt about 2,900 points,
    /// which shows a small mistake in the numbers much better.</summary>
    private static byte[] Drawn(bool sure)
    {
        var picture = new byte[PersonModel.Side * PersonModel.Side * 3];
        for (int y = 0, at = 0; y < PersonModel.Side; y++)
            for (int x = 0; x < PersonModel.Side; x++, at += 3)
            {
                var (red, green, blue) = Color(x - 128, y, sure);
                (picture[at], picture[at + 1], picture[at + 2]) = ((byte)red, (byte)green, (byte)blue);
            }
        return picture;
    }

    /// <summary>In whole numbers only, so every computer draws the same.</summary>
    private static (int, int, int) Color(int x, int y, bool sure)
    {
        if (IsHead(x, y) || IsNeck(x, y))
        {
            if (sure && y < 78) return (60, 40, 25);
            if (Math.Abs(y - 92) < 4 && Math.Abs(x) is > 9 and < 21) return (40, 30, 30);
            if (Math.Abs(y - 122) < 3 && Math.Abs(x) < 12) return (150, 60, 60);
            int shade = sure ? Math.Max(0, x) : 0;
            return (224 - shade, 172 - shade, 140 - shade);
        }
        if (IsBody(x, y)) return sure ? (200 - Math.Max(0, x) / 2, 200 - Math.Max(0, x) / 2, 210 - Math.Max(0, x) / 2) : (200, 60, 40);
        return (60, 90 + y / 4, 60 + (x + 128) / 8);
    }

    private static bool IsPerson(int x, int y) => IsHead(x, y) || IsNeck(x, y) || IsBody(x, y);
    private static bool IsHead(int x, int y) => x * x * 2500 + (y - 96) * (y - 96) * 1444 < 1444 * 2500;
    private static bool IsNeck(int x, int y) => Math.Abs(x) < 20 && y is > 130 and < 175;
    private static bool IsBody(int x, int y) => x * x + (y - 256) * (y - 256) < 96 * 96;

    private static void Fill(PersonModel model, byte[] picture)
    {
        for (int i = 0; i < picture.Length; i++) model.Picture[i] = picture[i] / 255f;
    }

    private static byte[] Resource(string name)
    {
        using var stream = typeof(Program).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException(name + " is missing.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    // What Google's own LiteRT 2.5.0 made of the drawn pictures: the mask's average over each block of 16 by 16 points, from 0 to 255.
    private const string Clear =
        "00000000000000000000000000000000000000000000000000000000000000000000000000000005060000000000000000000000000062f3f668000000000000"
        + "000000000016f6fffffa1d0000000000000000000049ffffffff5d000000000000000000004affffffff5c0000000000000000000018f9fffffd250000000000"
        + "00000000000074ffff8300000000000000000000000031ffff40000000000000000000000469c9ffffd271080000000000000014c9ffffffffffffd41e000000"
        + "000004caffffffffffffffffd70b0000000069ffffffffffffffffffff7900000000c3ffffffffffffffffffffd600000001eefffffffffffffffffffffa0100";
    private const string Unsure =
        "00000000000000000000000000000000000000000000000000000000000000000000000000000002030000000000000000000000000059c7d763000000000000"
        + "000000000013f5fffff91d0000000000000000000045fffdf6ef570000000000000000000047ffffffca570000000000000000000014eaf6fbfa240000000000"
        + "0000000000004eccf08600000000000000000000000029ffff3d000000000000000000000246beffffc95d05000000000000000e75c1feffffffffc814000000"
        + "0000028ab7f8ffffffffffffc9060000000061ddfcffffffffffffffff7200000000bdffffffffffffffffffffd500000000d3fdfffffffffffffffffffe0000";

    private static void ModelMatches()
    {
        var model = new PersonModel(Resource("person-mask.bin"));
        foreach (bool sure in new[] { true, false })
        {
            byte[] recorded = Convert.FromHexString(sure ? Clear : Unsure);
            Fill(model, Drawn(sure));
            var mask = model.Run();
            double worst = 0;
            for (int block = 0; block < 256; block++)
            {
                double sum = 0;
                for (int y = 0; y < 16; y++)
                    for (int x = 0; x < 16; x++) sum += mask[(block / 16 * 16 + y) * PersonModel.Side + block % 16 * 16 + x];
                worst = Math.Max(worst, Math.Abs(sum / 256 * 255 - recorded[block]));
            }
            // The recorded numbers are rounded, so half a step is as close as it gets.
            Check($"the {Name(sure)} picture's mask is Google's", worst < 0.55, $"up to {worst:0.00} of 255 away");
        }
    }

    // A camera picture: the drawn person in front of sharp stripes, which a blur wipes out.
    private const int Wide = 640, High = 360;

    private static SceneFrame CameraPicture(bool person)
    {
        var frame = new SceneFrame(Wide, High);
        for (int y = 0, at = 0; y < High; y++)
            for (int x = 0; x < Wide; x++, at += 4)
            {
                int across = x * 256 / Wide - 128, down = y * 256 / High;
                var (red, green, blue) = Color(across, down, true);
                if (!person || !IsPerson(across, down)) (red, green, blue) = x / 4 % 2 == 0 ? (40, 80, 60) : (90, 170, 100);
                (frame.Pixels[at], frame.Pixels[at + 1], frame.Pixels[at + 2], frame.Pixels[at + 3]) = ((byte)blue, (byte)green, (byte)red, 255);
            }
        return frame;
    }

    /// <summary>How much of the stripes is left, from 0 to 1, over the points that are well away from the person or well inside.</summary>
    private static double Stripes(SceneFrame frame, bool atPerson)
    {
        double sum = 0;
        int count = 0;
        for (int y = 4; y < High - 4; y++)
            for (int x = 8; x < Wide - 8; x++)
            {
                if (!Well(x, y, atPerson)) continue;
                sum += Math.Abs(frame.Pixels[(y * Wide + x + 4) * 4 + 1] - frame.Pixels[(y * Wide + x) * 4 + 1]) / 90.0;
                count++;
            }
        return sum / count;
    }

    /// <summary>The share of these points that let through what is behind the source.</summary>
    private static double Gone(SceneFrame frame, bool atPerson)
    {
        double sum = 0;
        int count = 0;
        for (int y = 4; y < High - 4; y++)
            for (int x = 8; x < Wide - 8; x++)
                if (Well(x, y, atPerson)) { sum += 1 - frame.Pixels[(y * Wide + x) * 4 + 3] / 255.0; count++; }
        return sum / count;
    }

    private static bool Same(SceneFrame frame, SceneFrame original)
    {
        for (int y = 4; y < High - 4; y++)
            for (int x = 8; x < Wide - 8; x++)
                if (Well(x, y, true) && !frame.Pixels.AsSpan((y * Wide + x) * 4, 4).SequenceEqual(original.Pixels.AsSpan((y * Wide + x) * 4, 4))) return false;
        return true;
    }

    private static bool Well(int x, int y, bool atPerson)
    {
        foreach (var (right, down) in new[] { (0, 0), (-8, 0), (8, 0), (0, -8), (0, 8) })
            if (IsPerson((x + right * 2) * 256 / Wide - 128, (y + down) * 256 / High) != atPerson) return false;
        return true;
    }

    /// <summary>A camera that shows what the test gives it.</summary>
    private sealed class PretendCamera : SceneFeed
    {
        private SceneFrame? _next;
        internal void Show(SceneFrame picture) => Volatile.Write(ref _next, picture);
        protected override void Open() { }
        protected override void Close() { }
        protected override bool Read()
        {
            if (Interlocked.Exchange(ref _next, null) is not { } picture) return false;
            Buffer.BlockCopy(picture.Pixels, 0, Begin(picture.Width, picture.Height).Pixels, 0, picture.Pixels.Length);
            Publish();
            return true;
        }
    }

    private static SceneSource Source(string effect) => new() { Kind = SourceKind.Webcam, Target = "camera", Effects = { [effect] = 1 } };

    /// <summary>Asks for the source's picture as the drawing thread does, until it is as wanted. Every picture on the way is looked at too.</summary>
    private static SceneFrame? Until(SceneFeeds feeds, SceneSource source, Func<SceneFrame, bool> wanted, Action<SceneFrame> each)
    {
        SceneFrame? frame = null;
        for (var watch = Stopwatch.StartNew(); watch.ElapsedMilliseconds < 20000; Thread.Sleep(5))
        {
            frame = feeds.FrameOf(source);
            if (frame == null) continue;
            each(frame);
            if (wanted(frame)) return frame;
        }
        return frame;
    }

    private static void HidesWithoutMask()
    {
        var picture = CameraPicture(true);
        Check("the camera picture has stripes", Stripes(picture, false) > 0.9, $"{Stripes(picture, false):0.00}");
        foreach (byte[]? broken in new[] { null, new byte[100] })
        {
            string when = broken == null ? "before the first mask" : "with a broken model";
            var person = broken == null ? new PersonMask() : new PersonMask(broken);
            if (broken != null) for (int i = 0; i < 20; i++) { person.Look(picture, i + 1); Thread.Sleep(5); }
            var blurred = CameraPicture(true);
            person.Blur(blurred);
            Check(when + ", all of the picture is blurred", Stripes(blurred, false) < 0.05 && !Same(blurred, picture), $"stripes {Stripes(blurred, false):0.00}");
            var removed = CameraPicture(true);
            person.Remove(removed);
            Check(when + ", nothing of the picture shows", removed.Pixels.All(b => b == 0), "some of it does");
        }
    }

    /// <summary>A scene without the effect was on for a while, or the camera stood still. The person has left since.</summary>
    private static void ForgetsAnOldMask()
    {
        // Without waiting for the mask, as on a slow computer. A fast one would have the new mask in time and hide the mistake.
        var person = new PersonMask(patience: 0);
        SceneFrame there = CameraPicture(true), room = CameraPicture(false);
        person.Look(there, 1);
        for (var watch = Stopwatch.StartNew(); person.Version == 0 && watch.ElapsedMilliseconds < 20000;) Thread.Sleep(1);
        long first = person.Version;
        Thread.Sleep(700);
        person.Look(there, 1);
        var still = CameraPicture(true);
        person.Remove(still);
        Check("a picture that stands still keeps its mask", person.Version == first && Same(still, there), $"version {first}, then {person.Version}");
        person.Look(room, 2);
        person.Remove(room);
        Check("after a pause, the old mask shows nothing of a new picture", room.Pixels.All(b => b == 0), $"{1 - Gone(room, true):P0} of where the person was shows the room");
    }

    private static void HidesTheRoom()
    {
        var picture = CameraPicture(true);
        var camera = new PretendCamera();
        using var feeds = new SceneFeeds(_ => camera);
        SceneSource blur = Source("BackgroundBlur"), remove = Source("BackgroundRemove"), both = Source("BackgroundBlur"), plain = Source("Brightness");
        both.Effects["BackgroundRemove"] = 1;
        plain.Effects.Clear();
        feeds.Use([new Scene { Sources = { blur, remove, both, plain } }]);
        camera.Show(picture);

        double most = 0;
        var shown = Until(feeds, blur, frame => Same(frame, picture), frame => most = Math.Max(most, Stripes(frame, false)));
        Check("the background is blurred and the person isn't", shown != null && Same(shown, picture) && Stripes(shown, false) < 0.05, shown == null ? "no picture" : $"stripes {Stripes(shown, false):0.00}, person {(Same(shown, picture) ? "as it was" : "changed")}");
        Check("no picture on the way there showed the room", most < 0.05, $"stripes up to {most:0.00}");

        // The camera sends nothing new now, and the other source has never asked before.
        var first = feeds.FrameOf(remove);
        Check("another source of the same camera has its person at once", first != null && Same(first, picture), first == null ? "no picture" : $"{Gone(first, true):0.00} of the person is gone");
        Check("a removed background lets what is behind through", first != null && Gone(first, false) > 0.995, first == null ? "no picture" : $"{Gone(first, false):0.000}");
        var second = feeds.FrameOf(both);
        Check("with both, the background is gone", second != null && Gone(second, false) > 0.995, second == null ? "no picture" : $"{Gone(second, false):0.000}");
        Check("a source without them shows its picture as it is", feeds.FrameOf(plain) is { } same && same.Pixels.AsSpan().SequenceEqual(picture.Pixels), "it doesn't");

        // The person leaves, and only the room is there.
        camera.Show(CameraPicture(false));
        var empty = Until(feeds, remove, frame => Gone(frame, true) > 0.995, _ => { });
        Check("when the person leaves, nothing is left", empty != null && Gone(empty, true) > 0.995 && Gone(empty, false) > 0.995, empty == null ? "no picture" : $"{Gone(empty, true):0.000}");
    }

    private static void Time()
    {
        var model = new PersonModel(Resource("person-mask.bin"));
        Fill(model, Drawn(true));
        Time($"a mask, AVX2 {Avx2.IsSupported}", () => model.Run());
        // A full HD camera picture.
        var small = CameraPicture(true);
        var frame = new SceneFrame(1920, 1080);
        for (int y = 0; y < 1080; y++)
            for (int x = 0; x < 1920; x++) small.Pixels.AsSpan((y / 3 * Wide + x / 3) * 4, 4).CopyTo(frame.Pixels.AsSpan((y * 1920 + x) * 4));
        var person = new PersonMask();
        person.Look(frame, 1);
        while (person.Version == 0) Thread.Sleep(1);
        Time("blurring the background of 1920 by 1080", () => person.Blur(frame));
        Time("removing it", () => person.Remove(frame));
    }

    private static void Time(string what, Action work)
    {
        for (int i = 0; i < 40; i++) work();
        var all = new double[60];
        for (int i = 0; i < all.Length; i++) { long start = Stopwatch.GetTimestamp(); work(); all[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds; }
        Array.Sort(all);
        Console.WriteLine($"{what}: {all[0]:0.0} ms at best, {all[30]:0.0} ms in the middle");
    }
}
