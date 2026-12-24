using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

// One notch of the mouse wheel moves a list or a page as far on Linux as on Windows: 40 pixels for each line the desktop is set
// to, 120 with nothing set. A touchpad, which sends parts of a notch, keeps its own distance. It drives the built Linux app
// without a display and opens no window. Run it on Linux:
//   dotnet LinuxWheel.dll <folder with KillerShot.dll>
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]), work = Directory.CreateTempSubdirectory("kst-wheel").FullName;
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", "unix:path=/nonexistent");
        Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", work);   // not this computer's own wheel setting
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
        var app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);
        Parts.RunStatic(app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", All) != null), "UseFolder", work);
        var type = Parts.Need(app.GetType("KillerShot.App"));
        var configure = typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0);
        var builder = ((AppBuilder)Parts.Need(configure.MakeGenericMethod(type).Invoke(null, null))).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)Parts.GetStatic(app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", All) != null), "Fonts"))
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        Parts.SetStatic(type, "Args", new[] { "--theme", "Dark" });
        // No desktop lifetime here, so the app's own start stops at its last step; the kit is loaded below.
        try { builder.SetupWithoutStarting(); }
        catch (InvalidOperationException) { }
        Parts.RunStatic(type, "InitializeKit");

        // A page with a small list inside it, an ordinary list, a strip that only goes sideways and a text box.
        static Control Tall(double height) => new Border { Height = height, Background = Avalonia.Media.Brushes.Gray };
        var inner = new ScrollViewer { Height = 200, Content = Tall(500) };
        var page = new ScrollViewer { Content = new StackPanel { Children = { inner, Tall(3000) } } };
        var list = new ListBox { ItemsSource = Enumerable.Range(0, 500).Select(i => "row " + i).ToArray() };
        var strip = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = new Border { Width = 4000, Background = Avalonia.Media.Brushes.Gray } };
        var box = new TextBox { AcceptsReturn = true, Text = string.Join('\n', Enumerable.Range(0, 200)) };
        var grid = new UniformGrid { Columns = 4, Children = { page, list, strip, box } };
        var window = new Window { Width = 800, Height = 400, Content = grid };
        window.Show();
        Settle();
        ScrollViewer View(Control of) => of.GetVisualDescendants().OfType<ScrollViewer>().First();
        void Wheel(double x, double y, double notches, RawInputModifiers keys = RawInputModifiers.None) { window.MouseWheel(new Point(x, y), new Vector(0, notches), keys); Settle(); }

        Wheel(100, 300, -1);
        Moved("a page, one notch down", page.Offset.Y, 120);
        Wheel(100, 300, -2);
        Moved("two notches at once", page.Offset.Y, 360);
        Wheel(100, 300, 1);
        Moved("one back up", page.Offset.Y, 240);
        Wheel(100, 300, -0.5);
        Moved("half a notch, from a touchpad, keeps its own distance", page.Offset.Y, 265);
        Wheel(100, 300, -1, RawInputModifiers.Control);
        Moved("with Ctrl it is left as it was", page.Offset.Y, 315);
        page.Offset = default;
        Settle();

        Wheel(100, 100, -1);
        Moved("a view inside a page moves by itself", inner.Offset.Y, 120);
        Moved("and the page doesn't", page.Offset.Y, 0);
        Wheel(100, 100, -5);
        Moved("it stops at its end", inner.Offset.Y, 300);
        Wheel(100, 100, -1);
        Moved("and then the page goes on", page.Offset.Y, 120);

        Wheel(300, 200, -1);
        Moved("a list", View(list).Offset.Y, 120);
        Wheel(500, 200, -1);
        Moved("a strip that only goes sideways goes sideways", strip.Offset.X, 120);
        double before = View(box).Offset.Y;
        Wheel(700, 200, -1);
        Moved("a text box keeps its own distance", View(box).Offset.Y - before, 50);

        window.Close();
        Directory.Delete(work, true);
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed == 0 ? 0 : 1;
    }

    private static void Settle() { for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); } }

    private static void Moved(string what, double to, double wanted)
    {
        bool good = Math.Abs(to - wanted) < 0.6;
        Console.WriteLine($"{(good ? "PASS" : "FAIL")} {what}: {to:0.#}" + (good ? "" : $", not {wanted}"));
        if (!good) _failed++;
    }
}
