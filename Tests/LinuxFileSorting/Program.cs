using System.Collections;
using System.Collections.Specialized;
using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;

// On Linux, Files shows its rows in the order that was picked and only the ones the filter lets through, and a file that
// changes on disk moves to its new place. This PC lists the disks people use. It drives the built Linux app without a display and opens no window. Run it on Linux:
//   dotnet LinuxFileSorting.dll <folder with KillerShot.dll>
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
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

        string work = Directory.CreateTempSubdirectory("kst-sorting").FullName;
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

        // The order on disk, by name, by size and by date all differ.
        string files = Directory.CreateDirectory(Path.Combine(work, "files")).FullName;
        Directory.CreateDirectory(Path.Combine(files, "zoo"));
        foreach (var (name, size, day) in new[] { ("cherry.png", 100, 2), ("apple.txt", 300, 3), ("banana.jpg", 200, 1) })
        {
            File.WriteAllBytes(Path.Combine(files, name), new byte[size]);
            File.SetLastWriteTime(Path.Combine(files, name), new DateTime(2026, 5, day, 12, 0, 0));
        }
        var view = (Control)Parts.Need(Activator.CreateInstance(T("Files.FilesView")));
        var window = (Window)Parts.Need(Activator.CreateInstance(Parts.Need(T("Shell.MainWindow").BaseType)));
        (window.Width, window.Height, window.Content) = (1200, 500, view);
        window.Show();
        var open = (Task)Parts.Need(Parts.Run(view, "NavigateTo", files));
        for (int i = 0; i < 40 && !open.IsCompleted; i++) Settle();
        Parts.Run(view, "SetView", 2);
        Settle();
        var list = (ListBox)Parts.Get(view, "ResultsList");

        Sorted("name, up", 1, true, "zoo apple.txt banana.jpg cherry.png");
        Sorted("name, down", 1, false, "zoo cherry.png banana.jpg apple.txt");
        Sorted("size, up", 3, true, "zoo cherry.png banana.jpg apple.txt");
        Sorted("date, newest first", 4, false, "zoo apple.txt cherry.png banana.jpg");
        Parts.Run(view, "SetFoldersFirst", false);
        Sorted("name, up, with folders among the files", 1, true, "apple.txt banana.jpg cherry.png zoo");
        Parts.Run(view, "SetFoldersFirst", true);

        Parts.Run(view, "SetFilter", "an");
        Shows("the filter \"an\"", "banana.jpg");
        Parts.Run(view, "SetFilter", "");
        Shows("no filter again", "zoo apple.txt banana.jpg cherry.png");

        // What is selected stays selected, wherever its row goes.
        list.SelectedItem = list.Items.Cast<object>().Single(row => (string)Parts.Get(row, "FileName") == "cherry.png");
        Sorted("name, down, with cherry.png selected", 1, false, "zoo cherry.png banana.jpg apple.txt");
        Selected("after sorting");
        // Black on 98SE's navy can't be read, and some accents have it the other way round.
        for (int look = 0; look < 3; look++)
        {
            Parts.Run(view, "SetView", look);
            Settle();
            var inks = list.GetRealizedContainers().Single(c => list.SelectedItem == c.DataContext).GetVisualDescendants().OfType<TextBlock>()
                .Where(text => text.IsEffectivelyVisible && text.Text is { Length: > 0 }).Select(text => $"{text.Foreground}").Distinct().ToArray();
            string ink = $"{window.FindResource("SelectionFg")}", plain = $"{window.FindResource("TextBrush")}";
            Say($"in view {look} the selected file's words have the selection's color ({string.Join(' ', inks)}, not {plain})", inks.Length == 1 && inks[0] == ink && ink != plain);
        }
        Parts.Run(view, "SetView", 2);
        Settle();

        // The folder is watched, so what happens on disk shows in its place.
        Sorted("size, up, before a file grows", 3, true, "zoo cherry.png banana.jpg apple.txt");
        File.WriteAllBytes(Path.Combine(files, "cherry.png"), new byte[900]);
        Shows("size, up, once a file grew", "zoo banana.jpg apple.txt cherry.png", 25);
        Selected("after it grew");
        File.WriteAllBytes(Path.Combine(files, "date.gif"), new byte[250]);
        Shows("size, up, once a file was added", "zoo banana.jpg date.gif apple.txt cherry.png", 25);

        Disks();
        Rows();
        Crowd();
        Fades(args.Length > 1 ? Directory.CreateDirectory(args[1]).FullName : null);
        Say("the table control, which nothing here shows, isn't in the app", !File.Exists(Path.Combine(folder, "Avalonia.Controls.DataGrid.dll")));

        window.Close();
        Directory.Delete(work, true);
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed == 0 ? 0 : 1;

        void Sorted(string what, int column, bool up, string expected)
        {
            Parts.Run(view, "SetSort", column, up);
            Shows(what, expected);
        }
        void Disks()
        {
            var there = (Task)Parts.Need(Parts.Run(view, "NavigateTo", ":ThisPC:"));
            for (int i = 0; i < 40 && !there.IsCompleted; i++) Settle();
            Settle();
            var rows = list.Items.Cast<object>().Select(row => (Path: (string)Parts.Get(row, "FilePath"), Name: (string)Parts.Get(row, "FileName"))).ToArray();
            string[] other = [.. rows.Select(r => r.Path).Where(p => p != "/" && !new[] { "/mnt", "/media/", "/run/media/" }.Any(p.StartsWith))];
            Say($"This PC has the system's disk by name ({rows.FirstOrDefault(r => r.Path == "/").Name})", rows.Count(r => r.Path == "/" && r.Name != "/") == 1);
            Say($"and none of the kernel's own mounts ({rows.Length} rows, {other.Length} of those: {string.Join(' ', other.Take(4))})", other.Length == 0);
        }
        // Files come, go, change and are filtered at random. After each step the view has to match a list worked out from
        // nothing, and so does a copy that only follows what the view announces, as the list on screen does.
        void Rows()
        {
            var random = new Random(202);
            Type entry = T("Files.FileEntry"), sorting = T("Files.Sorting");
            object browse = Parts.Need(Activator.CreateInstance(T("Files.BrowseState")));
            var results = (IList)Parts.Get(browse, "Results");
            var sorted = (IList)Parts.Need(Parts.RunStatic(Parts.Need(_app?.GetType("System.Windows.Data.CollectionViewSource")), "GetDefaultView", results));
            List<object> copy = [];
            string wrong = "";
            ((INotifyCollectionChanged)sorted).CollectionChanged += (_, e) =>
            {
                if (e.Action == NotifyCollectionChangedAction.Add) copy.Insert(e.NewStartingIndex, Parts.Need(e.NewItems?[0]));
                else if (e.Action == NotifyCollectionChangedAction.Remove) copy.RemoveAt(e.OldStartingIndex);
                else copy = [.. sorted.Cast<object>()];
            };
            int column = 0, steps = 0;
            bool up = true, foldersFirst = false, grouped = false;
            string filter = "";
            for (; steps < 3000 && wrong.Length == 0; steps++)
            {
                object? some = results.Count > 0 ? results[random.Next(results.Count)] : null;
                int step = some == null ? 0 : random.Next(20);
                if (some == null || step < 9)
                {
                    object added = Parts.Need(Activator.CreateInstance(entry));
                    Parts.Set(added, "FileName", "f" + random.Next(10, 60));
                    Parts.Set(added, "IsDirectory", random.Next(5) == 0);
                    Parts.Set(added, "Seq", steps);
                    Change(added);
                    results.Insert(random.Next(3) == 0 ? random.Next(results.Count + 1) : results.Count, added);
                }
                else if (step < 14) results.Remove(some);
                else if (step < 18)
                {
                    Change(some);
                    Parts.Run(sorted, "Place", some);
                }
                else if (step == 18)
                {
                    (column, up, foldersFirst, grouped) = (new[] { 0, 1, 3, 4, 6 }[random.Next(5)], random.Next(2) == 0, random.Next(2) == 0, random.Next(3) == 0);
                    Parts.Set(browse, "SortIndex", column);
                    Parts.Set(browse, "SortAsc", up);
                    Parts.Set(browse, "FoldersOnTop", foldersFirst);
                    Parts.Set(browse, "GroupDates", grouped);
                    Parts.RunStatic(sorting, "ApplySort", browse);
                }
                else
                {
                    Parts.Set(browse, "FilterText", filter = new[] { "", "1", "f2" }[random.Next(3)]);
                    Parts.RunStatic(sorting, "ApplyFilter", browse);
                }
                object[] expected = Expected();
                string now = $"at step {steps}, column {column}, up {up}, folders first {foldersFirst}, grouped {grouped}, filter \"{filter}\"";
                if (!expected.SequenceEqual(sorted.Cast<object>())) wrong = ", but the order is wrong " + now;
                else if (!expected.SequenceEqual(copy)) wrong = ", but what the view announced leads to another list " + now;
            }
            Say($"files that come, go and change are in order after each of {steps} steps, {results.Count} files at the end{wrong}", wrong.Length == 0 && results.Count > 100);

            void Change(object row)
            {
                DateTime Day() => new DateTime(2026, 12, 24).AddDays(-random.Next(30));
                Parts.Run(row, "ApplyMetadata", (long)random.Next(8), Day(), Day());
            }
            object[] Expected()
            {
                string? group = grouped ? column switch { 4 => "ModifiedGroup", 6 => "CreatedGroup", _ => null } : null;
                string? key = column switch { 1 => "FileName", 3 => "SizeBytes", 4 => "Modified", 6 => "Created", _ => up ? null : "Seq" };
                IComparable Key(object row) => key == null ? 0 : (IComparable)Parts.Get(row, key);
                var rows = results.Cast<object>().Where(row => ((string)Parts.Get(row, "FileName")).Contains(filter))
                    .OrderBy(row => foldersFirst && group == null && !(bool)Parts.Get(row, "IsDirectory"));
                rows = up ? rows.ThenBy(Key) : rows.ThenByDescending(Key);
                return [.. group == null ? rows : rows.GroupBy(row => (int)Parts.Get(row, group)).SelectMany(day => day)];
            }
        }
        // An archive unpacked into a full folder: thousands of files at once, all with one date.
        void Crowd()
        {
            Type entry = T("Files.FileEntry");
            object browse = Parts.Need(Activator.CreateInstance(T("Files.BrowseState")));
            var results = (IList)Parts.Get(browse, "Results");
            var sorted = (IList)Parts.Need(Parts.RunStatic(Parts.Need(_app?.GetType("System.Windows.Data.CollectionViewSource")), "GetDefaultView", results));
            object[] files = [.. Enumerable.Range(0, 22000).Select(i =>
            {
                object row = Parts.Need(Activator.CreateInstance(entry));
                Parts.Set(row, "FileName", "f" + i);
                Parts.Run(row, "ApplyMetadata", 1L, new DateTime(2026, 12, 24), new DateTime(2026, 12, 24));
                return row;
            })];
            var there = (IList)Parts.Need(Activator.CreateInstance(typeof(List<>).MakeGenericType(entry)));
            foreach (object row in files.Take(20000)) there.Add(row);
            Parts.Run(browse, "ReplaceResults", there);
            Parts.Set(browse, "SortIndex", 4);
            Parts.RunStatic(T("Files.Sorting"), "ApplySort", browse);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (object row in files.Skip(20000)) results.Add(row);
            long took = clock.ElapsedMilliseconds;
            Say($"2000 files with one date join 20000 others without a wait ({took} ms)", took < 1500 && files.SequenceEqual(sorted.Cast<object>()));
        }
        // A list that goes on fades there, sideways in the view with columns of names, and is whole at its ends.
        void Fades(string? pictures)
        {
            string many = Directory.CreateDirectory(Path.Combine(work, "many")).FullName;
            for (int i = 0; i < 300; i++) File.WriteAllText(Path.Combine(many, $"a file with a name {i:000}.txt"), "");
            var there = (Task)Parts.Need(Parts.Run(view, "NavigateTo", many));
            for (int i = 0; i < 40 && !there.IsCompleted; i++) Settle();
            for (int look = 0; look < 3; look++)
            {
                Parts.Run(view, "SetView", look);
                Settle();
                var scroll = list.GetVisualDescendants().OfType<ScrollViewer>().First();
                Vector most = new(Math.Max(0, scroll.Extent.Width - scroll.Viewport.Width), Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height));
                foreach (var (name, part) in new[] { ("start", 0.0), ("middle", .5), ("end", 1.0) })
                {
                    scroll.Offset = most * part;
                    Settle();
                    if (pictures != null) window.CaptureRenderedFrame()?.Save(Path.Combine(pictures, $"files {look} {name}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
                    var mask = scroll.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ScrollContentPresenter>().First().OpacityMask as Avalonia.Media.ILinearGradientBrush;
                    bool before = mask?.GradientStops[0].Color.A == 0, after = mask?.GradientStops[^1].Color.A == 0, sideways = mask?.EndPoint.Point.X > 0;
                    Say($"in view {look} at its {name} the list fades only where it goes on ({most.X:0}, {most.Y:0})", most.X + most.Y > 60 && before == (part > 0) && after == (part < 1) && sideways == most.X > most.Y);
                }
            }
        }
        void Selected(string when)
        {
            string picked = string.Join(' ', ((IList)Parts.Get(view, "SelectedRows")).Cast<object>().Select(row => (string)Parts.Get(row, "FileName")));
            Say($"cherry.png is selected {when} ({picked})", picked == "cherry.png");
        }
        void Shows(string what, string expected, int tries = 1)
        {
            string shown = "";
            for (int i = 0; i < tries && shown != expected; i++)
            {
                Settle();
                shown = string.Join(' ', list.GetRealizedContainers().Where(c => c.IsVisible).OrderBy(c => c.Bounds.Y).Select(c => (string)Parts.Get(Parts.Need(c.DataContext), "FileName")));
            }
            Say($"{what}: {shown}" + (shown == expected ? "" : $", not {expected}"), shown == expected);
        }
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
