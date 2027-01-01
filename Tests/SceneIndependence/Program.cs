using System.Collections;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// One source that has nothing to show must not hide the others. A scene has a screen that is not there and, in front of it, a
// source that works: a picture file stands in for the webcam, so no camera is turned on and no screen is read. It draws in
// memory and opens no window. It also checks how a scene finds its monitor again. Run it on Windows:
//   dotnet SceneIndependence.dll <folder with KillerShot.dll> [folder for pictures]
internal static class Program
{
    private const string NoScreen = @"\\.\DISPLAY9999";
    private const int Wide = 640, High = 360;
    private static int _failed;
    private static string? _pictures;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 1) _pictures = Directory.CreateDirectory(args[1]).FullName;
        string folder = Path.GetFullPath(args[0]), home = Directory.CreateTempSubdirectory("kst-scene").FullName;
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
        var app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        Type T(string name) => Parts.Need(app.GetType(name), name);
        try
        {
            foreach (string kind in new[] { "Screen", "Window", "Region", "Webcam", "Picture" })
                foreach (string shape in new[] { "Rectangle", "Rounded", "Circle" })
                    Scene(T, home, kind, shape);
            Scene(T, home, "Screen", "Rounded", pickedLater: true);
            Monitors(T);
        }
        finally { Directory.Delete(home, true); }
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed;
    }

    private static void Scene(Func<string, Type> T, string home, string missing, string shape, bool pickedLater = false)
    {
        string red = Path.Combine(home, "red.png"), set = Path.Combine(home, "scenes.json");
        Save(red, Colors.Red);
        string gone = missing switch { "Screen" => NoScreen, "Region" => "900000,900000,10,10", "Picture" => Path.Combine(home, "none.png"), _ => "nothing there" };
        string Source(string id, string kind, string target, string how, string place) =>
            $$"""{"Id":"{{id}}","Kind":"{{kind}}","Target":{{System.Text.Json.JsonSerializer.Serialize(target)}},"Shape":"{{how}}","Place":{{place}}}""";
        const string all = """{"X":0,"Y":0,"Width":1,"Height":1}""", corner = """{"X":0.6,"Y":0.5,"Width":0.3,"Height":0.4}""";
        File.WriteAllText(set, $$"""{"Scenes":[{"Id":"one","Name":"One","Sources":[{{Source("back", missing, gone, "Rectangle", all)}},{{Source("front", "Picture", pickedLater ? red + ".none" : red, shape, corner)}}]}],"CurrentId":"one"}""");

        using var studio = (IDisposable)Parts.Need(Activator.CreateInstance(T("KillerShot.Scenes.SceneStudio"), BindingFlags.Instance | BindingFlags.NonPublic, null, [set], null));
        var scene = Parts.Get(Parts.Get(studio, "Set"), "Current");
        var sources = ((IList)Parts.Get(scene, "Sources")).Cast<object>().ToList();
        var me = new object();
        string State(object source) => Parts.Run(studio, "FeedOf", source) is { } feed ? Parts.Get(feed, "State").ToString()! : "";
        Parts.Run(studio, "Watch", me, true);
        try
        {
            string what = $"{missing} missing, {shape} in front" + (pickedLater ? ", picked while the other still has nothing" : "");
            if (pickedLater)
            {
                Wait(3, () => State(sources[0]) == "Failed" && State(sources[1]) == "Failed");
                Say(what + ": neither shows at first", State(sources[0]) == "Failed" && State(sources[1]) == "Failed", State(sources[0]) + ", " + State(sources[1]));
                Parts.Run(studio, "ThumbOf", scene);
                // What the page's Change button does.
                Parts.Set(sources[1], "Target", red);
                Parts.Run(studio, "Edited");
            }
            Wait(3, () => State(sources[0]) == "Failed" && State(sources[1]) == "Live");
            Say($"{what}: the one in front runs", State(sources[0]) == "Failed" && State(sources[1]) == "Live", State(sources[0]) + ", " + State(sources[1]));

            // What the page lays over the live picture.
            var stage = (FrameworkElement)Parts.Need(Activator.CreateInstance(T("KillerShot.Shell.SceneStage"), true));
            var ask = T("KillerShot.Shell.SceneStage").GetProperty("MessageOf", BindingFlags.Instance | BindingFlags.NonPublic)!;
            ask.SetValue(stage, Message(ask.PropertyType, source => State(source) == "Live" ? null : "Not found"));
            // The page tells it how much room it has, and it draws nothing outside of that.
            Parts.Set(stage, "Area", new Rect(0, 0, Wide, High));
            Parts.Run(stage, "Show", scene, null);
            stage.Measure(new Size(Wide, High));
            stage.Arrange(new Rect(0, 0, Wide, High));
            var seen = Draw(Wide, High, draw =>
            {
                draw.DrawImage((ImageSource)Parts.Get(studio, "Picture"), new Rect(0, 0, Wide, High));
                draw.DrawRectangle(new VisualBrush(stage) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, Wide, High) }, null, new Rect(0, 0, Wide, High));
            });
            Look(what + ", on the page", seen, 0x23262A);

            // The small picture in the list.
            Wait(4, () => At((BitmapSource)Parts.Run(studio, "ThumbOf", scene)!, 0.75, 0.7) == 0xFF0000);
            Look(what + ", in the list", (BitmapSource)Parts.Run(studio, "ThumbOf", scene)!, null);
        }
        finally { Parts.Run(studio, "Watch", me, false); }
    }

    private static void Look(string what, BitmapSource picture, int? plate)
    {
        if (_pictures != null)
        {
            var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
            using var stream = File.Create(Path.Combine(_pictures, what.Replace(", ", " ") + ".png"));
            encoder.Save(stream);
        }
        int front = At(picture, 0.75, 0.7), back = At(picture, 0.1, 0.1);
        Say($"{what}: the one in front shows", front == 0xFF0000, $"{front:x6}");
        Say($"{what}: the rest says that it is missing", plate == null ? back != 0 && back != 0xFF0000 : back == plate, $"{back:x6}");
    }

    /// <summary>A scene keeps the monitor itself. Windows gives out new numbers, so a number can go missing or mean another one.</summary>
    private static void Monitors(Func<string, Type> T)
    {
        var feed = T("KillerShot.Scenes.ScreenFeed");
        bool Fits(string target, string device, string number) => (bool)Parts.RunStatic(feed, "Fits", target, device, number)!;
        const string mine = @"\\?\DISPLAY#AAA0001#5&1&0&UID1#{e6f07b5f}", other = @"\\?\DISPLAY#AAA0001#5&1&0&UID2#{e6f07b5f}";
        Say("a monitor is found again under a new number", Fits(mine, mine, @"\\.\DISPLAY7"), "not found");
        Say("another of the same model is not taken for it", !Fits(mine, other, @"\\.\DISPLAY1"), "taken");
        Say("a number saved before still finds its monitor", Fits(@"\\.\DISPLAY7", mine, @"\\.\DISPLAY7"), "not found");
        Say("and only that one", !Fits(@"\\.\DISPLAY7", mine, @"\\.\DISPLAY8"), "found another");

        // This PC's own monitors, by name and place only.
        var monitors = ((IEnumerable)Parts.RunStatic(T("KillerShot.Capture.FrozenDesktop"), "EnumerateMonitors")!).Cast<object>().ToList();
        foreach (var monitor in monitors)
        {
            string name = (string)Parts.RunStatic(feed, "NameOf", monitor)!, number = (string)Parts.RunStatic(feed, "NumberOf", monitor)!;
            Say(number + " is kept as itself, not as its number", name.StartsWith(@"\\?\"), name);
            foreach (string kept in new[] { name, number })
                Say(number + " is found by what a scene keeps", monitors.Where(m => (bool)Parts.RunStatic(feed, "Is", m, kept)!).SequenceEqual([monitor]), kept);
        }
        Say("a monitor that is gone is not found", !monitors.Exists(m => (bool)Parts.RunStatic(feed, "Is", m, mine)!), "found");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 100; i++) foreach (var monitor in monitors) Parts.RunStatic(feed, "Is", monitor, mine);
        Say($"looking for one takes {watch.Elapsed.TotalMilliseconds / 100:0.00} ms", watch.ElapsedMilliseconds < 1000, "too slow");
    }

    // A Func of the app's own source type, which this test can only name while it runs.
    private static Delegate Message(Type type, Func<object, string?> answer)
    {
        var source = System.Linq.Expressions.Expression.Parameter(type.GetGenericArguments()[0]);
        return System.Linq.Expressions.Expression.Lambda(type, System.Linq.Expressions.Expression.Invoke(System.Linq.Expressions.Expression.Constant(answer), source), source).Compile();
    }

    private static void Wait(double seconds, Func<bool> done)
    {
        for (var until = DateTime.UtcNow.AddSeconds(seconds); DateTime.UtcNow < until && !done(); Thread.Sleep(10)) Turn();
        // The picture on the page is one turn behind.
        for (int i = 0; i < 10; i++) { Turn(); Thread.Sleep(20); }
    }

    private static void Turn()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () => frame.Continue = false);
        Dispatcher.PushFrame(frame);
    }

    private static RenderTargetBitmap Draw(int width, int height, Action<DrawingContext> what)
    {
        var visual = new DrawingVisual();
        using (var draw = visual.RenderOpen()) what(draw);
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        return bitmap;
    }

    private static void Save(string file, Color color)
    {
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(Draw(320, 180, d => d.DrawRectangle(new SolidColorBrush(color), null, new Rect(0, 0, 320, 180)))) } };
        using var stream = File.Create(file);
        encoder.Save(stream);
    }

    private static int At(BitmapSource picture, double x, double y)
    {
        var pixel = new int[1];
        picture.CopyPixels(new Int32Rect((int)(picture.PixelWidth * x), (int)(picture.PixelHeight * y), 1, 1), pixel, 4, 0);
        return pixel[0] & 0xFFFFFF;
    }

    private static void Say(string what, bool ok, string found)
    {
        Console.WriteLine(ok ? "ok   " + what : $"FAIL {what} ({found})");
        if (!ok) _failed++;
    }
}
