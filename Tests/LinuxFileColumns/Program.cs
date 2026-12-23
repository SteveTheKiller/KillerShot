using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

// On Linux, dragging the edge of a column in Files makes that column wider, and never one that is hidden behind it. It
// drives the built Linux app without a display and opens no window. Run it on Linux:
//   dotnet LinuxFileColumns.dll <folder with KillerShot.dll>
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static readonly string[] Names = ["", "Name", "Location", "Size", "Modified", "Type", "Created"];
    private static Assembly _app = null!;
    private static int _failed;

    [STAThread]
    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", "unix:path=/nonexistent");
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
        _app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);

        string work = Directory.CreateTempSubdirectory("kst-columns").FullName;
        _app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", All) != null).GetMethod("UseFolder", All)!.Invoke(null, [work]);
        T("Services.CaptureLibrary").GetMethod("UseFolder", All)!.Invoke(null, [Path.Combine(work, "library")]);
        var type = T("App");
        var builder = ((AppBuilder)typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0)
            .MakeGenericMethod(type).Invoke(null, null)!).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)_app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", All) != null).GetProperty("Fonts", All)!.GetValue(null)!)
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        type.GetField("Args", All)!.SetValue(null, new[] { "--theme", "Dark" });
        // No desktop lifetime here, so the app's own start stops at its last step; the kit is loaded below.
        try { builder.SetupWithoutStarting(); }
        catch (InvalidOperationException) { }
        type.GetMethod("InitializeKit", All)!.Invoke(null, null);

        string files = Directory.CreateDirectory(Path.Combine(work, "files")).FullName;
        foreach (string file in new[] { "one.txt", "two.txt", "three.txt" }) File.WriteAllText(Path.Combine(files, file), file);
        var view = (Control)Activator.CreateInstance(T("Files.FilesView"))!;
        var window = (Window)Activator.CreateInstance(T("Shell.MainWindow").BaseType!)!;
        (window.Width, window.Height, window.Content) = (1200, 500, view);
        window.Show();
        var open = (Task)view.GetType().GetMethod("NavigateTo")!.Invoke(view, [files])!;
        for (int i = 0; i < 40 && !open.IsCompleted; i++) Settle();
        view.GetType().GetMethod("SetView", All)!.Invoke(view, [2]);
        Settle();

        object state = view.GetType().GetProperty("ViewState")!.GetValue(view)!;
        double Width(int column) => (double)state.GetType().GetMethod("GetColumnWidth")!.Invoke(state, [column])!;
        // The header's own grid, whose columns are the ones on screen.
        var header = ((Control)view.GetType().GetField("DetailsHeader", All)!.GetValue(view)!).GetSelfAndVisualDescendants().OfType<Grid>()
            .First(g => g.ColumnDefinitions.Count > 6);

        void Drag(int column)
        {
            var before = Enumerable.Range(1, 6).Select(Width).ToArray();
            var edge = header.TranslatePoint(new Point(header.ColumnDefinitions.Take(column + 1).Sum(c => c.ActualWidth) - 1, header.Bounds.Height / 2), window)!.Value;
            window.MouseMove(edge);
            window.MouseDown(edge, MouseButton.Left);
            window.MouseMove(edge + new Point(40, 0), RawInputModifiers.LeftMouseButton);
            window.MouseUp(edge + new Point(40, 0), MouseButton.Left);
            Settle();
            var changed = Enumerable.Range(1, 6).Where(c => Math.Abs(Width(c) - before[c - 1]) > 1).Select(c => $"{Names[c]} by {Width(c) - before[c - 1]:0}").ToArray();
            Say($"dragging {Names[column]}'s edge makes {Names[column]} wider" + (changed is [var one] && one.StartsWith(Names[column]) ? "" : $", but it changed {(changed.Length == 0 ? "nothing" : string.Join(" and ", changed))}"),
                changed is [var only] && only.StartsWith(Names[column]) && Width(column) > before[column - 1]);
        }

        // Location only shows in search results, and Created is off until it's picked.
        foreach (int column in new[] { 1, 3, 4, 5 }) Drag(column);
        state.GetType().GetProperty("TypeVisible")!.SetValue(state, false);
        state.GetType().GetProperty("CreatedVisible")!.SetValue(state, true);
        Settle();
        Drag(4);
        Drag(6);

        Directory.Delete(work, true);
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed == 0 ? 0 : 1;
    }

    private static Type T(string name) => _app.GetType("KillerShot." + name, true)!;

    private static void Settle()
    {
        var frame = new DispatcherFrame();
        DispatcherTimer.RunOnce(() => frame.Continue = false, TimeSpan.FromMilliseconds(200));
        Dispatcher.UIThread.PushFrame(frame);
    }

    private static void Say(string what, bool good)
    {
        Console.WriteLine($"{(good ? "PASS" : "FAIL")} {what}");
        if (!good) _failed++;
    }
}
