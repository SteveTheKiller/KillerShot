using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

// On Linux, dragging the edge of a column in Files makes that column wider, and never one that is hidden behind it, and the
// gray words of a row can be read under the pointer. It drives the built Linux app without a display and opens no window.
// Run it on Linux:
//   dotnet LinuxFileColumns.dll <folder with KillerShot.dll> [folder for pictures]
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static readonly string[] Names = ["", "Name", "Location", "Size", "Modified", "Type", "Created"];
    private static Assembly? _app;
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
        Parts.RunStatic(_app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", All) != null), "UseFolder", work);
        Parts.RunStatic(T("Services.CaptureLibrary"), "UseFolder", Path.Combine(work, "library"));
        var type = T("App");
        var configure = typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0);
        var builder = ((AppBuilder)Parts.Need(configure.MakeGenericMethod(type).Invoke(null, null))).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)Parts.GetStatic(_app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", All) != null), "Fonts"))
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        Parts.SetStatic(type, "Args", new[] { "--theme", "Dark" });
        // No desktop lifetime here, so the app's own start stops at its last step; the kit is loaded below.
        try { builder.SetupWithoutStarting(); }
        catch (InvalidOperationException) { }
        Parts.RunStatic(type, "InitializeKit");

        string files = Directory.CreateDirectory(Path.Combine(work, "files")).FullName;
        foreach (string file in new[] { "one.txt", "two.txt", "three.txt" }) File.WriteAllText(Path.Combine(files, file), file);
        var view = (Control)Parts.Need(Activator.CreateInstance(T("Files.FilesView")));
        var window = (Window)Parts.Need(Activator.CreateInstance(Parts.Need(T("Shell.MainWindow").BaseType)));
        (window.Width, window.Height, window.Content) = (1200, 500, view);
        window.Show();
        var open = (Task)Parts.Need(Parts.Run(view, "NavigateTo", files));
        for (int i = 0; i < 40 && !open.IsCompleted; i++) Settle();
        Parts.Run(view, "SetView", 2);
        Settle();

        object state = Parts.Get(view, "ViewState");
        double Width(int column) => (double)Parts.Need(Parts.Run(state, "GetColumnWidth", column));
        // The header's own grid, whose columns are the ones on screen.
        var header = ((Control)Parts.Get(view, "DetailsHeader")).GetSelfAndVisualDescendants().OfType<Grid>()
            .First(g => g.ColumnDefinitions.Count > 6);

        void Drag(int column)
        {
            var before = Enumerable.Range(1, 6).Select(Width).ToArray();
            var edge = header.TranslatePoint(new Point(header.ColumnDefinitions.Take(column + 1).Sum(c => c.ActualWidth) - 1, header.Bounds.Height / 2), window)
                ?? throw new InvalidOperationException("The header isn't in the window.");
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
        Parts.Set(state, "TypeVisible", false);
        Parts.Set(state, "CreatedVisible", true);
        Settle();
        Drag(4);
        Drag(6);

        // Under the pointer a row is bright, so its gray words take the color of the name. 98SE's rows aren't, and theirs stay gray.
        foreach (var (theme, turns) in new[] { ("Dark", true), ("SE98", false) })
        {
            Parts.RunStatic(T("Services.ThemeManager"), "Apply", Enum.Parse(T("Services.Theme"), theme));
            Settle();
            var row = view.GetVisualDescendants().OfType<ListBoxItem>().First(i => !i.IsSelected && i.IsEffectivelyVisible && i.Bounds.Height > 0);
            var words = row.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && Grid.GetColumn(t) > 1 && !string.IsNullOrEmpty(t.Text)).ToArray();
            string Colors() => string.Join(" ", words.Select(w => $"{w.Text}={(w.Foreground as Avalonia.Media.ISolidColorBrush)?.Color}"));
            string text = $"{(Application.Current?.FindResource("TextBrush") as Avalonia.Media.ISolidColorBrush)?.Color}";
            window.MouseMove(new Point(window.Width - 2, window.Height - 2));
            Settle();
            string away = Colors();
            window.MouseMove(words[0].TranslatePoint(new Point(4, words[0].Bounds.Height / 2), window) ?? throw new InvalidOperationException("The row isn't in the window."));
            Settle();
            string over = Colors();
            if (args.Length > 1) window.CaptureRenderedFrame()?.Save(Path.Combine(Directory.CreateDirectory(args[1]).FullName, $"hover-{theme}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            Say($"{theme}: {words.Length} gray words are gray away from the pointer ({away})", words.Length > 1 && !away.Contains(text));
            Say($"{theme}: under it they {(turns ? "take the name's color" : "stay as they are")} ({over})",
                turns ? words.All(w => $"{(w.Foreground as Avalonia.Media.ISolidColorBrush)?.Color}" == text) : over == away);
        }

        Directory.Delete(work, true);
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed == 0 ? 0 : 1;
    }

    private static Type T(string name) => Parts.Need(_app?.GetType("KillerShot." + name), name);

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
