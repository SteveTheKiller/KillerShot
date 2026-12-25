using System.Collections.Concurrent;
using System.Diagnostics;
using KillerShot.Scenes;

internal static class Program
{
    private static int _failed;

    private static int Main()
    {
        SetAndGivenBack();
        LeftAlone();
        RefusedOrFailed();
        QuitWaits();
        ShownAgain();
        Saved();
        Numbers();
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed;
    }

    private static void SetAndGivenBack()
    {
        var cameras = new Cameras();
        using var feeds = new SceneFeeds(cameras.Open);
        var fix = new Dictionary<string, double> { ["cam"] = -6 };
        feeds.Use([Shows("cam")], fix);
        Wait(() => cameras.Log.Contains("cam -6"));
        Say("a fixed exposure is set when the webcam opens", cameras.Said("cam open, cam -6"), cameras.All);
        fix["cam"] = -8;
        feeds.Use([Shows("cam")], fix);
        Wait(() => cameras.Log.Contains("cam -8"));
        Say("a new value reaches it without opening it again", cameras.Said("cam open, cam -6, cam -8"), cameras.All);
        fix.Remove("cam");
        feeds.Use([Shows("cam")], fix);
        Wait(() => cameras.Log.Contains("cam auto"));
        Say("automatic hands it back at once", cameras.Said("cam open, cam -6, cam -8, cam auto"), cameras.All);
        fix["cam"] = -5;
        feeds.Use([Shows("cam")], fix);
        Wait(() => cameras.Log.Contains("cam -5"));
        feeds.Use([], fix);
        Wait(() => cameras.Log.Contains("cam close"));
        Say("closing hands it back before the webcam goes", cameras.All.EndsWith("cam -5, cam auto, cam close"), cameras.All);
    }

    private static void LeftAlone()
    {
        var cameras = new Cameras();
        using var feeds = new SceneFeeds(cameras.Open);
        feeds.Use([Shows("cam")], new() { ["another"] = -6 });
        Wait(() => cameras.Last?.State == FeedState.Live);
        feeds.Use([], []);
        Wait(() => cameras.Log.Contains("cam close"));
        Say("a webcam on automatic is never touched", cameras.Said("cam open, cam close"), cameras.All);
    }

    private static void RefusedOrFailed()
    {
        var cameras = new Cameras { Refuses = true };
        using (var feeds = new SceneFeeds(cameras.Open))
        {
            feeds.Use([Shows("cam")], new() { ["cam"] = -6 });
            Wait(() => cameras.Last?.State == FeedState.Live);
            Say("a webcam that refuses still shows its picture", cameras.Last?.State == FeedState.Live, cameras.Last?.State.ToString() ?? "");
        }
        cameras = new Cameras();
        using (var feeds = new SceneFeeds(cameras.Open))
        {
            feeds.Use([Shows("cam")], new() { ["cam"] = -6 });
            Wait(() => cameras.Log.Contains("cam -6"));
            cameras.Last!.Unplugged = true;
            Wait(() => cameras.Log.Contains("cam close"));
            cameras.Last.Unplugged = false;
            Wait(() => cameras.Log.Count(l => l == "cam -6") == 2);
            Say("one that was unplugged gets it again", cameras.Log.Count(l => l == "cam -6") == 2, cameras.All);
        }
    }

    private static void QuitWaits()
    {
        foreach (bool closedJustBefore in new[] { false, true })
        {
            var cameras = new Cameras { FrameTakes = 200 };
            var feeds = new SceneFeeds(cameras.Open);
            feeds.Use([Shows("cam")], new() { ["cam"] = -6 });
            Wait(() => cameras.Log.Contains("cam -6"));
            // Quitting stops the picture first, and that already closes the webcam.
            if (closedJustBefore) feeds.Use([], []);
            feeds.Dispose();
            Say("quitting waits until it is handed back" + (closedJustBefore ? ", also when it was closing already" : ""), cameras.Log.Contains("cam auto"), cameras.All);
        }
        var free = new Cameras { FrameTakes = 1000 };
        var others = new SceneFeeds(free.Open);
        others.Use([Shows("cam")], []);
        Wait(() => free.Log.Contains("cam open"));
        var watch = Stopwatch.StartNew();
        others.Dispose();
        Say("quitting does not wait for a webcam on automatic", watch.ElapsedMilliseconds < 500, watch.ElapsedMilliseconds + " ms");
    }

    private static void ShownAgain()
    {
        var cameras = new Cameras { FrameTakes = 200 };
        using var feeds = new SceneFeeds(cameras.Open);
        var fix = new Dictionary<string, double> { ["cam"] = -6 };
        feeds.Use([Shows("cam")], fix);
        Wait(() => cameras.Log.Contains("cam -6"));
        feeds.Use([], fix);
        feeds.Use([Shows("cam")], fix);
        Wait(() => cameras.Log.Count(l => l == "cam -6") == 2);
        Say("hidden and shown at once, it ends up fixed", cameras.Said("cam open, cam -6, cam auto, cam close, cam open, cam -6"), cameras.All);
    }

    private static void Saved()
    {
        string file = Path.Combine(Directory.CreateTempSubdirectory("kst-exposure").FullName, "scenes.json");
        try
        {
            var set = new SceneSet();
            set.Exposures["cam"] = -6.5;
            set.Save(file);
            Say("it is saved with the scenes", SceneSet.Load(file).Exposures.TryGetValue("cam", out double kept) && kept == -6.5, File.ReadAllText(file));
            foreach (string old in new[] { "{\"Scenes\":[]}", "{\"Scenes\":[],\"Exposures\":null}" })
            {
                File.WriteAllText(file, old);
                Say("a file without any loads: " + old, SceneSet.Load(file).Exposures is { Count: 0 }, "");
            }
        }
        finally { Directory.Delete(Path.GetDirectoryName(file)!, true); }
    }

    private static void Numbers()
    {
        var windows = new CameraExposure(-11, -2, 1, -6);
        Say("a value goes to the webcam's nearest step", windows.Nearest(-6.4) == -6 && windows.Nearest(-20) == -11 && windows.Nearest(5) == -2, $"{windows.Nearest(-6.4)} {windows.Nearest(-20)} {windows.Nearest(5)}");
        // Linux counts in tenths of a millisecond: 156 is 1/64 of a second, which Windows calls -6.
        Say("Linux's numbers mean the same", CameraExposure.ToTenths(-6) == 156 && CameraExposure.ToTenths(0) == 10000, $"{CameraExposure.ToTenths(-6)}");
        var linux = CameraExposure.FromTenths(3, 2047, 156);
        Say("Linux's range", CameraExposure.ToTenths(linux.Least) == 3 && CameraExposure.ToTenths(linux.Most) == 2047 && Math.Abs(linux.Usual + 6) < 0.01, linux.ToString());
        Say("a range from zero has an end", double.IsFinite(CameraExposure.FromTenths(0, 100, 0).Least), "endless");
    }

    private static Scene Shows(string camera) => new() { Sources = [new SceneSource { Kind = SourceKind.Webcam, Target = camera }] };

    private static void Wait(Func<bool> done)
    {
        for (var watch = Stopwatch.StartNew(); !done() && watch.ElapsedMilliseconds < 4000;) Thread.Sleep(5);
    }

    private static void Say(string what, bool ok, string found)
    {
        Console.WriteLine(ok ? "ok   " + what : $"FAIL {what} ({found})");
        if (!ok) _failed++;
    }

    /// <summary>Webcams that write down what happens to them.</summary>
    private sealed class Cameras
    {
        internal readonly ConcurrentQueue<string> Log = new();
        internal bool Refuses;
        internal int FrameTakes = 5;
        internal Camera? Last;
        internal string All => string.Join(", ", Log);
        internal bool Said(string all) => All == all;
        internal SceneFeed Open(SceneSource source) => Last = new Camera(source.Target, this) { RetryAfter = TimeSpan.FromMilliseconds(20) };
    }

    private sealed class Camera(string name, Cameras all) : SceneFeed
    {
        internal volatile bool Unplugged;
        private byte _shade;

        protected override void Open() => all.Log.Enqueue(name + " open");
        protected override void Close() => all.Log.Enqueue(name + " close");
        protected override CameraExposure? ReadExposure() => new(-11, -2, 1, -6);

        protected override void SetExposure(double? value)
        {
            if (all.Refuses) throw new InvalidOperationException("no");
            all.Log.Enqueue(name + " " + (value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "auto"));
        }

        protected override bool Read()
        {
            Thread.Sleep(all.FrameTakes);
            if (Unplugged) throw new SceneFeedException(FeedProblem.Missing);
            Array.Fill(Begin(2, 2).Pixels, ++_shade);
            return Publish();
        }
    }
}
