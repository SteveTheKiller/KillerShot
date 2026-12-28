using System.Collections;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;

// Take picture on the Scenes page: it counts down on the stage, Escape calls it off, and the picture in the album is the
// scene as the camera sends it, without the count in it. It starts the whole built Linux app without a display and opens
// no window. Run it on Linux:
//   dotnet LinuxScenePicture.dll <folder with KillerShot.dll> [folder for pictures]
internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static int _failed;

    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        string? pictures = args.Length > 1 ? Directory.CreateDirectory(args[1]).FullName : null;
        string home = Directory.CreateTempSubdirectory("kst-still").FullName;
        // Before the app reads them: this run's own folders, and no desktop to ask for anything.
        foreach (string name in new[] { "HOME", "XDG_CONFIG_HOME", "XDG_DATA_HOME", "XDG_CACHE_HOME", "XDG_RUNTIME_DIR" })
            Environment.SetEnvironmentVariable(name, Directory.CreateDirectory(Path.Combine(home, name)).FullName);
        Environment.SetEnvironmentVariable("WAYLAND_DISPLAY", null);
        Environment.SetEnvironmentVariable("XDG_SESSION_TYPE", "x11");
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", "unix:path=/nonexistent");
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            File.Exists(Path.Combine(folder, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(folder, name.Name + ".dll")) : null;
        var app = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "KillerShot.dll"));
        Type T(string name) => Parts.Need(app.GetType("KillerShot." + name), name);
        UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);

        Parts.RunStatic(app.GetTypes().Single(t => t.Name == "Settings" && t.GetMethod("UseFolder", All) != null),
            "UseFolder", Directory.CreateDirectory(Path.Combine(home, "settings")).FullName);
        var library = T("Services.CaptureLibrary");
        Parts.RunStatic(library, "UseFolder", Path.Combine(home, "library"));
        var settings = T("Services.CaptureSettings");
        foreach (var each in Enum.GetValues(T("Capture.ShortcutAction")))
            Parts.RunStatic(settings, "SetShortcutText", each, "");   // nothing to grab
        Parts.SetStatic(settings, "CopyToClipboard", false);
        Parts.SetStatic(settings, "PlaySound", false);
        Parts.SetStatic(T("App"), "Args", new[] { "--theme", "Dark" });
        var configure = typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethod && m.GetParameters().Length == 0);
        var builder = ((AppBuilder)Parts.Need(configure.MakeGenericMethod(T("App")).Invoke(null, null))).UseSkia().UseHarfBuzz()
            .With((Avalonia.Media.FontManagerOptions)Parts.GetStatic(app.GetTypes().Single(t => t.Name == "Program" && t.GetProperty("Fonts", All) != null), "Fonts"))
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        builder.SetupWithLifetime(new ClassicDesktopStyleApplicationLifetime());
        var window = (Window)Parts.Get(Parts.Need(Application.Current), "EditorWindow");
        (window.Width, window.Height) = (1400, 790);
        window.Activate();
        Wait(600);
        Parts.Run(window, "ShowScenes");
        Wait(300);

        var take = (Button)Parts.Get(window, "_takePicture");
        var record = (Button)Parts.Get(window, "_recordScene");
        string Name() => Avalonia.Automation.AutomationProperties.GetName(take) ?? "";
        object page = Parts.Get(window, "_scenesPage");
        var plate = (Control)Parts.Get(page, "Plate");
        var side = (Border)Parts.Get(page, "_side");
        var timer = (Slider)Parts.Get(window, "_selfTimer");
        Rect On(Control part, Visual of) => new(part.TranslatePoint(default, of)!.Value, part.Bounds.Size);
        Say("the shutter and the self timer are on one plate, and neither is in the toolbar",
            take.GetVisualAncestors().Contains(plate) && timer.GetVisualAncestors().Contains(plate) && !((Visual)Parts.Need(record.Parent)).IsVisualAncestorOf(take));
        Say("Record scene is the gray button beside Start camera, with nothing in it of another color",
            Equals(record.Background, window.FindResource("SecondaryFaceBrush")) && record.GetVisualDescendants().OfType<TextBlock>().ToList() is { Count: > 0 } words
            && words.All(t => Equals(t.Foreground, window.FindResource("SecondaryTextBrush"))));
        var foot = On(plate, side);
        Say($"the plate is at the foot of the side panel ({foot})", foot is { Width: 248, Height: 144 } && Math.Abs(side.Bounds.Height - foot.Bottom - 14) < 1);
        Say("without a scene there is nothing to take", !take.IsEnabled && Name() == "Take picture");

        // A scene with a picture that is one color on the left and another on the right.
        string file = Path.Combine(home, "halves.png");
        Halves(file);
        object studio = Parts.Get(window, "Studio"), set = Parts.Get(studio, "Set");
        Parts.Run(set, "AddPicture", file, true);
        var source = ((IEnumerable)Parts.Get(Parts.Get(set, "Current"), "Sources")).Cast<object>().Single();
        Parts.Set(source, "Place", T("Scenes.SceneRect").GetField("Full", All)!.GetValue(null));
        Parts.Set(Parts.Get(set, "Current"), "Name", "Me at my desk");
        Parts.Run(studio, "Edited");
        Wait(1500);
        Say("with one there is", take.IsEnabled);

        // The prompt before a scene is deleted. There is no way back, so Enter answers Cancel; a click on Delete deletes it.
        object kept = Parts.Get(set, "Current");
        Parts.Run(set, "AddPicture", file, true);
        object extra = Parts.Get(set, "Current");
        int SceneCount() => ((IList)Parts.Get(set, "Scenes")).Count;
        string asked = "nothing asked";
        void Delete(Action<Window> answer)
        {
            using (DispatcherTimer.Run(() =>
            {
                var prompt = window.OwnedWindows.FirstOrDefault(w => w.GetType().Name == "ConfirmDialog");
                if (prompt == null) return true;
                var delete = (Button)Parts.Get(prompt, "OkButton");
                asked = $"{delete.Content} {(Same(delete.FindResource("PrimaryButtonFaceBrush"), window.FindResource("DangerFillFaceBrush")) ? "red" : "not red")}";
                answer(prompt);
                return false;
            }, TimeSpan.FromMilliseconds(200)))
                Parts.Run(window, "DeleteScene", extra);
        }
        Delete(prompt =>
        {
            prompt.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            bool answered = !prompt.IsVisible || (bool)Parts.Get(prompt, "_leaving");   // gone, or fading out
            asked += (bool)Parts.Get(prompt, "Confirmed") ? ", Enter said yes" : answered ? ", Enter said no" : ", Enter did nothing";
            if (!answered) prompt.Close();
        });
        window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");   // the prompt is gone by now
        Say($"deleting a scene asks first, and Enter keeps the scene ({asked}, {SceneCount()} scenes)", asked == "Delete red, Enter said no" && SceneCount() == 2);
        if (SceneCount() == 2)
            Delete(prompt => ((Button)Parts.Get(prompt, "OkButton")).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)));
        Say($"Delete deletes it and leaves the other one ({SceneCount()} left)", SceneCount() == 1 && ReferenceEquals(Parts.Get(set, "Current"), kept));
        if (SceneCount() == 2) Parts.Run(set, "Remove", Parts.Get(extra, "Id"));
        Parts.Run(studio, "Edited");
        Wait(500);
        static bool Same(object? one, object? other) => one is Avalonia.Media.ISolidColorBrush a && other is Avalonia.Media.ISolidColorBrush b ? a.Color == b.Color : one != null && Equals(one, other);

        var count = (Border)Parts.Get(page, "_count");
        string Count() => count.IsEffectivelyVisible ? ((TextBlock)Parts.Need(count.Child)).Text ?? "" : "";
        int InAlbum() => (int)Parts.GetStatic(library, "Count");
        bool Scenes() => (bool)Parts.Get(window, "_scenesShown");
        void Press(Key key, PhysicalKey where, RawInputModifiers with = RawInputModifiers.None, string? text = null)
        {
            window.KeyPress(key, with, where, text);
            window.KeyRelease(key, with, where, text);
        }
        void CtrlT() => Press(Key.T, PhysicalKey.T, RawInputModifiers.Control, "t");

        // The lever is a real control: a name, a value, and the arrow keys.
        int Delayed() => (int)Parts.GetStatic(settings, "SceneDelaySeconds");
        double Lever() => (double)Parts.Get(plate, "At");
        string TimerName() => Avalonia.Automation.AutomationProperties.GetName(timer) ?? "";
        void Arrow(Key key) { timer.Focus(); Press(key, key == Key.Up ? PhysicalKey.ArrowUp : PhysicalKey.ArrowDown); Wait(100); }
        void Delay(int seconds)
        {
            for (int i = 0; i < 4 && Delayed() > seconds; i++) Arrow(Key.Down);
            for (int i = 0; i < 4 && Delayed() < seconds; i++) Arrow(Key.Up);
        }
        string[] figures = [.. ((IEnumerable)Parts.Get(plate, "Figures")).Cast<string>()];
        Say($"the face says what its numbers are ({string.Join(", ", figures)})", figures.SequenceEqual(["Off", "3", "5", "10 seconds"]));
        Say($"the lever is on Off at first and says so ({TimerName()})", timer.Value == 0 && Lever() == 0 && TimerName() == "Self timer, Off" && Delayed() == 0);
        Say("the side panel has no other delay", !((Panel)Parts.Get(page, "_settings")).GetVisualDescendants().OfType<ComboBox>().Any(c => c.Items.OfType<ComboBoxItem>().Any(i => i.Tag is 10)));
        var stops = new List<int>();
        for (int i = 0; i < 4; i++) { Arrow(Key.Up); stops.Add(Delayed()); }
        for (int i = 0; i < 3; i++) { Arrow(Key.Down); stops.Add(Delayed()); }
        Say($"the arrow keys go through its stops and no further ({string.Join(", ", stops)})", stops.SequenceEqual([3, 5, 10, 10, 5, 3, 0]));
        void Click(double x, double y)
        {
            var at = plate.TranslatePoint(new Point(x, y), window)!.Value;
            window.MouseMove(at);
            window.MouseDown(at, MouseButton.Left);
            window.MouseUp(at, MouseButton.Left);
            Wait(100);
        }
        Click(35, 74);
        Say($"a click by 5 sets 5 ({Delayed()})", Delayed() == 5 && Lever() == 5);
        Click(80, 118);
        Say($"a click by 10 sets 10 ({Delayed()})", Delayed() == 10 && Lever() == 10);
        Click(118, 72);
        Say($"a click beside the scale changes nothing ({Delayed()})", Delayed() == 10);
        Delay(3);
        Say($"its name has the time it is set to ({TimerName()})", TimerName() == "Self timer, 3 s" && timer.Value == 3 && Lever() == 3);
        var reader = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(timer);
        Say("a screen reader can set it", reader is Avalonia.Automation.Provider.IRangeValueProvider);
        if (reader is Avalonia.Automation.Provider.IRangeValueProvider range)
        {
            range.SetValue(5); Wait(100);
            Say($"and that counts ({Delayed()})", Delayed() == 5);
            range.SetValue(3); Wait(100);
        }

        // Drawn as lit metal, in the accent.
        void Drawn() { for (int i = 0; i < 100 && !(bool)Parts.Get(plate, "Drawn"); i++) Wait(100); }
        Drawn();
        Say("the plate is drawn", (bool)Parts.Get(plate, "Drawn"));
        var shot = window.CaptureRenderedFrame()!;
        if (pictures != null) shot.Save(Path.Combine(pictures, "plate.png"), new PngBitmapEncoderOptions());
        var cap = Average(shot, On(plate, window).TopLeft + new Point(184, 66), 12);
        Say($"the release has the accent's color, teal ({cap})", cap.G > cap.R * 2 && cap.B > cap.R * 2);
        double tall = window.Height;
        window.Height = 460; Wait(400);
        foot = On(plate, side);
        Say($"in a short window the plate is low ({foot})", foot is { Width: 248, Height: 82 } && Math.Abs(side.Bounds.Height - foot.Bottom - 14) < 1);
        Drawn();
        if (pictures != null) window.CaptureRenderedFrame()?.Save(Path.Combine(pictures, "low.png"), new PngBitmapEncoderOptions());
        Click(88, 31);
        Say($"and its lever works there ({Delayed()})", Delayed() == 5);
        window.Height = tall; Wait(400);
        Delay(3);

        // Called off.
        object modeBefore = Parts.GetStatic(settings, "LastMode");
        // A key press here returns once the window has nothing left to do, which can take two seconds with a scene that is
        // live. So the count is long enough for that, and what it shows is noted as it happens.
        Delay(10);
        var counted = System.Diagnostics.Stopwatch.StartNew();
        var numbers = new List<(string Text, long At)>();
        ((TextBlock)Parts.Need(count.Child)).PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBlock.TextProperty) numbers.Add((e.NewValue as string ?? "", counted.ElapsedMilliseconds));
        };
        CtrlT();
        Wait(300);
        Say("Ctrl+T starts the count on the stage", Count() != "" && numbers is [("10", < 500), ..]);
        Say($"the button calls it off meanwhile ({Name()})", Name() == "Cancel" && take.IsEnabled);
        Arrow(Key.Down);
        Say($"the timer can't be changed meanwhile, and keeps the keyboard ({Delayed()})", Delayed() == 10 && timer.Value == 10 && timer.IsFocused);
        var stage = (Control)Parts.Get(page, "Stage");
        var text = (TextBlock)Parts.Need(count.Child);
        Say($"the number is a quarter of the picture's height or more ({text.FontSize:0} of {stage.Bounds.Height:0})", text.FontSize >= stage.Bounds.Height / 4);
        var place = count.TranslatePoint(default, stage)!.Value;
        Say("it is in a corner, clear of the middle of the picture", place.X >= 0 && place.Y >= 0 && place.X + count.Bounds.Width < stage.Bounds.Width / 3);
        Say("nothing about it casts a shadow", new Control[] { count, plate }.All(c => c.GetSelfAndVisualDescendants().All(v => v.Effect == null)));
        if (pictures != null) window.CaptureRenderedFrame()?.Save(Path.Combine(pictures, "count.png"), new PngBitmapEncoderOptions());
        for (int i = 0; i < 100 && numbers.Count < 3; i++) Wait(20);
        Say($"every second it is one less ({string.Join(", ", numbers)})", numbers is [_, ("9", > 800 and < 1500), ("8", > 1800 and < 2500), ..]);
        int left = int.TryParse(Count(), out int shown) ? shown : 0;
        double at = Lever();
        Say($"and the lever runs back with it ({at:0.0} at {left})", left > 0 && at < 10 && at >= left - 1 && at <= left);
        Press(Key.Escape, PhysicalKey.Escape);
        Wait(100);
        Say($"Escape calls it off, stays on the page and puts the lever back ({Lever()})", Count() == "" && Scenes() && Name() == "Take picture" && Lever() == 10);
        CtrlT(); Wait(300);
        CtrlT(); Wait(100);
        Say("so does the key again", Count() == "");
        CtrlT(); Wait(300);
        Parts.Run(window, "LeaveScenes"); Wait(10800);
        Say("so does leaving the page, and none of them took a picture", InAlbum() == 0);
        Parts.Run(window, "ShowScenes"); Wait(1500);

        // Taken. The scene as the camera has it is read at the same time.
        Delay(3);
        CtrlT();
        Wait(3600);
        for (int i = 0; i < 40 && InAlbum() == 0; i++) Wait(100);
        Say("after the count the picture is in the album, and the page still shows", InAlbum() == 1 && Count() == "" && Scenes());
        Check("the picture");
        Say("the next Print Screen is what it was", Equals(modeBefore, Parts.GetStatic(settings, "LastMode")));
        Say($"the footer says so ({((TextBlock)Parts.Get(window, "StatusText")).Text})", ((TextBlock)Parts.Get(window, "StatusText")).Text == "Picture taken");

        Delay(0);
        var blink = (Control)Parts.Get(page, "_blink");
        bool Blinks() => blink.IsEffectivelyVisible && blink.Opacity > 0;
        // Counted as it happens, because a frame can take longer here than the whole blink.
        int blinks = 0;
        blink.PropertyChanged += (_, e) => { if (e.Property == Visual.IsVisibleProperty && Blinks()) blinks++; };
        CtrlT();
        Wait(20);
        Say($"the stage blinks once like a shutter ({blinks})", blinks == 1);
        Say("with the timer off no count shows", Count() == "");
        for (int i = 0; i < 40 && InAlbum() == 1; i++) Wait(50);
        Say("and the picture is there at once", InAlbum() == 2);
        Check("that picture");
        Wait(500);
        Say("the blink is over", !Blinks());
        Parts.SetStatic(app.GetTypes().Single(t => t.Name == "Anim"), "Enabled", false);
        CtrlT();
        Wait(200);
        Say("with animations off nothing blinks", blinks == 1);
        Wait(500);
        Delay(3);
        CtrlT();
        var seen = new HashSet<double>();
        for (int i = 0; i < 24; i++) { Wait(100); seen.Add(Lever()); }
        Say($"and the lever goes by whole seconds ({string.Join(", ", seen)})", seen.All(at => at == Math.Round(at)) && seen.Contains(2));
        Press(Key.Escape, PhysicalKey.Escape);
        Wait(100);

        // Space is the shutter too, except where it already means something.
        void Space() { Press(Key.Space, PhysicalKey.Space, RawInputModifiers.None, " "); Wait(100); }
        string Tip() => ToolTip.GetTip(take)?.ToString() ?? "";
        Delay(10);
        int had = InAlbum();
        stage.Focus();
        Space();
        Say("Space on the stage starts the count", Count() != "");
        Press(Key.Escape, PhysicalKey.Escape); Wait(100);
        Say("and Escape calls it off", Count() == "" && Scenes());
        var row = ((ListBox)Parts.Get(page, "_rows")).GetVisualDescendants().OfType<ListBoxItem>().First();
        var sidebar = (Control)Parts.Get(window, "_sceneSidebar");
        ListBoxItem SceneRow(int at) => ((ListBox)Parts.Get(sidebar, "_list")).GetVisualDescendants().OfType<ListBoxItem>().ElementAt(at);
        object? marked() => Parts.Try(plate, "Marked");
        CheckBox Box() => ((Panel)Parts.Get(page, "_settings")).GetVisualDescendants().OfType<CheckBox>().First(c => c.IsEffectivelyVisible && c.IsEffectivelyEnabled);
        void ClickOn(Control part, double x = .5, double y = .5)
        {
            part.BringIntoView(); Wait(100);
            var at = part.TranslatePoint(new Point(part.Bounds.Width * x, part.Bounds.Height * y), window)!.Value;
            window.MouseMove(at); window.MouseDown(at, MouseButton.Left); window.MouseUp(at, MouseButton.Left); Wait(150);
        }
        void Shoots(string what, bool also = true)
        {
            Space();
            Say($"Space takes the picture after a click on {what}", Count() != "" && also);
            Press(Key.Escape, PhysicalKey.Escape); Wait(100);
        }
        ClickOn(row); Shoots("a source");
        ClickOn(SceneRow(0)); Shoots("a scene");
        ClickOn(row);
        var box = Box();
        bool? was = box.IsChecked;
        ClickOn(box);
        bool? flipped = Box().IsChecked;
        Space();
        Say($"Space takes the picture after a click on a checkbox, and leaves the box alone ({was}, {flipped}, {Box().IsChecked})", Count() != "" && was != flipped && Box().IsChecked == flipped);
        Press(Key.Escape, PhysicalKey.Escape); Wait(100);
        if (Box().IsChecked != was) ClickOn(Box());
        ClickOn(row);
        Click(80, 118);
        Say("a click on the dial leaves the keyboard where it is", !timer.IsFocused && row.IsFocused && marked() == null);
        Shoots("the dial");
        ClickOn(take);
        Say("a click on the release takes the picture and marks nothing", Count() != "" && marked() == null);
        Space();
        Say("Space during the count calls it off and starts no other", Count() == "");

        // With the keyboard the same controls keep Space.
        bool TabTo(Func<bool> there)
        {
            for (int i = 0; i < 60 && !there(); i++) { Press(Key.Tab, PhysicalKey.Tab); Wait(30); }
            return there();
        }
        stage.Focus();
        Say("Tab gets to a checkbox", TabTo(() => window.FocusManager!.GetFocusedElement() is CheckBox));
        if (window.FocusManager!.GetFocusedElement() is CheckBox tabbed)
        {
            was = tabbed.IsChecked;
            Space();
            Say("where Space works the box", tabbed.IsChecked != was && Count() == "");
            Space();
        }
        Say("Tab gets to the lever, and marks it", TabTo(() => timer.IsFocused) && ReferenceEquals(marked(), timer));
        Space();
        Say("Space on the lever is not the shutter", timer.IsFocused && Count() == "");
        // The mark goes around the lever at every stop and through none of the words.
        void Marks(string name)
        {
            Drawn();
            foreach (bool low in new[] { false, true })
            {
                window.Height = low ? 460 : tall; Wait(400); Drawn();
                foreach (int stop in new[] { 0, 3, 5, 10 })
                {
                    timer.Value = stop; Wait(300);
                    var texts = ((IEnumerable)Parts.Get(plate, "_figures")).Cast<TextBlock>().ToList();
                    var with = window.CaptureRenderedFrame()!;
                    if (pictures != null) with.Save(Path.Combine(pictures, $"mark-{name}-{(low ? "low" : "tall")}-{stop}.png"), new PngBitmapEncoderOptions());
                    Parts.Set(plate, "Marked", null); Wait(150);
                    var without = window.CaptureRenderedFrame()!;
                    Parts.Set(plate, "Marked", timer); Wait(100);
                    var hit = texts.Where(t => Different(with, without, On(t, window), onLetters: true) > 0).Select(t => t.Text).ToList();
                    Say($"{name}, {(low ? "low" : "tall")}, at {stop}: the lever's mark shows and touches no word ({string.Join(", ", hit)})", Different(with, without, On(plate, window)) > 40 && hit.Count == 0);
                }
            }
            window.Height = tall; Wait(400);
        }
        Marks("dark");
        // In 98SE it's dots.
        var apply = T("Services.ThemeManager").GetMethods(All).First(m => m.Name == "Apply" && m.GetParameters() is [{ ParameterType.Name: "Theme" }, ..]);
        void Themed(string theme)
        {
            var parameters = apply.GetParameters();
            apply.Invoke(null, [Enum.Parse(parameters[0].ParameterType, theme), .. parameters.Skip(1).Select(p => p.DefaultValue)]);
            Wait(400); Drawn();
        }
        Themed("SE98");
        Marks("98SE");
        Themed("Dark");
        Delay(10);
        Say("Tab gets to the release, and marks it", TabTo(() => take.IsFocused) && ReferenceEquals(marked(), take));
        if (pictures != null) window.CaptureRenderedFrame()?.Save(Path.Combine(pictures, "mark-release.png"), new PngBitmapEncoderOptions());
        Space();
        Say("Space on the release presses it once", take.IsFocused && Count() != "");
        Press(Key.Escape, PhysicalKey.Escape); Wait(100);
        // The other theme made the list's rows again.
        ClickOn(((ListBox)Parts.Get(page, "_rows")).GetVisualDescendants().OfType<ListBoxItem>().First());
        Say("a click anywhere takes the mark away", marked() == null);

        // The numbers go to the scenes.
        object first = Parts.Get(set, "Current");
        Parts.Run(set, "AddPicture", file, true); Parts.Run(studio, "Edited"); Wait(500);
        object second = Parts.Get(set, "Current");
        bool On1() => ReferenceEquals(Parts.Get(set, "Current"), first);
        bool On2() => ReferenceEquals(Parts.Get(set, "Current"), second);
        void Digit(int digit, bool pad = false, RawInputModifiers with = RawInputModifiers.None)
        {
            Press((pad ? Key.NumPad0 : Key.D0) + digit, (pad ? PhysicalKey.NumPad0 : PhysicalKey.Digit0) + digit, with, digit.ToString()); Wait(150);
        }
        stage.Focus();
        Digit(1); Say("1 goes to the first scene", On1());
        Digit(2); Say("2 goes to the second", On2());
        Digit(9); Say("9 does nothing without a ninth", On2());
        Digit(1, pad: true); Say("so do the keys of the number pad", On1());
        ClickOn(SceneRow(1)); Digit(1); Say("after a click on a scene", On1());
        ClickOn(((ListBox)Parts.Get(page, "_rows")).GetVisualDescendants().OfType<ListBoxItem>().First()); Digit(2); Say("on a source", On2());
        Click(80, 118); Digit(1); Say("and on the dial", On1());
        Digit(2, with: RawInputModifiers.Control | RawInputModifiers.Alt); Say("Ctrl+Alt+2 still works", On2());
        Digit(1, with: RawInputModifiers.Shift); Say("Shift+1 does not", On2());
        var words2 = SceneRow(1).GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Say($"the list of scenes shows the number ({string.Join(" | ", words2)})", words2.Contains("2") && !words2.Any(t => t?.Contains("Ctrl") == true));
        if (pictures != null) window.CaptureRenderedFrame()?.Save(Path.Combine(pictures, "numbers.png"), new PngBitmapEncoderOptions());
        var typing = new TextBox();
        ((Panel)Parts.Get(page, "Actions")).Children.Add(typing);
        Wait(100);
        // A key press without a display types nothing, so what counts is that the text box gets the key.
        bool got = false;
        typing.KeyDown += (_, e) => got |= e is { Key: Key.Space, Handled: false };
        typing.Focus(); Space();
        Say("a text box gets it instead", typing.IsFocused && got && Count() == "");
        Digit(1);
        Say("and the numbers", typing.IsFocused && On2());
        Click(80, 118);
        Say("a click on the dial ends the typing", !typing.IsFocused && stage.IsFocused);
        Parts.Run(set, "Remove", Parts.Get(second, "Id")); Parts.Run(studio, "Edited"); Wait(300);
        ((Panel)Parts.Get(page, "Actions")).Children.Remove(typing);
        stage.Focus();
        Press(Key.Space, PhysicalKey.Space, RawInputModifiers.Shift, " "); Wait(100);
        Say("Shift+Space is not the shutter", Count() == "");
        Say($"the button's tooltip has both keys ({Tip().ReplaceLineEndings(" ")})", Tip().Contains("Space") && Tip().Contains("Ctrl+T"));

        // From anywhere: a key of its own, whatever KillerShot's window is doing.
        var action = Enum.GetValues(T("Capture.ShortcutAction")).Cast<object>().FirstOrDefault(a => a.ToString() == "ScenePicture");
        Say("the scene's picture has a system-wide key", action != null);
        if (action != null)
        {
            var keys = ((IEnumerable)Parts.GetStatic(settings, "Defaults")).Cast<object>().ToDictionary(p => Parts.Get(p, "Key"), p => (string)Parts.Get(p, "Value"));
            string key = keys.GetValueOrDefault(action) ?? "";
            Say($"it is set from the start, to one no other capture has ({key})", key != "" && keys.Values.Count(k => k == key) == 1);
            // One key, which a hand finds without looking. With Ctrl the same key is another one, Break.
            bool Works(string text)
            {
                object?[] parsed = [text, null];
                return (bool)T("Services.Shortcut").GetMethod("TryParse", All)!.Invoke(null, parsed)! && !(bool)T("Services.Shortcut").GetMethod("IsReserved", All, [T("Services.Shortcut")])!.Invoke(null, [parsed[1]])!;
            }
            Say("it is a key of its own", key == "Pause" && Works("Pause") && Works("Shift+Pause") && !Works("Ctrl+Pause"));
            Parts.RunStatic(settings, "SetShortcutText", action, "Pause");
            Say($"and a lone Pause is kept ({Parts.RunStatic(settings, "ShortcutText", action)})", Parts.RunStatic(settings, "ShortcutText", action) is "Pause");
            object?[] pause = ["Pause", null];
            T("Services.Shortcut").GetMethod("TryParse", All)!.Invoke(null, pause);
            var portal = app.GetTypes().Single(t => t.Name == "GlobalShortcutsPortal");
            Say("the desktop is asked for it by its own name", Parts.RunStatic(portal, "Trigger", pause[1]) is "Pause"
                && Parts.RunStatic(portal, "Readable", "Press <Shift>Pause") is "Shift+Pause" && Parts.RunStatic(portal, "Readable", "Pause drücken") is "Pause");
            Parts.RunStatic(settings, "SetShortcutText", action, "Ctrl+Alt+Shift+F11");
            Parts.Run(window, "OnKeysChanged");
            Say($"the tooltip has it as well ({Tip().ReplaceLineEndings(" ")})", Tip().Contains("Ctrl+Alt+Shift+F11"));
            Parts.Run(window, "BuildShortcutsList");
            var listed = ((Control)Parts.Get(window, "KsListHost")).GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? t.Inlines?.Text ?? "").ToList();
            Say("the F1 list has all three", listed.Contains("Space / Ctrl+T") && listed.Contains("Ctrl+Alt+Shift+F11") && listed.Contains("Take a picture of the scene"));
            Parts.Run(window, "BuildShortcutRows");
            Say("Capture Settings can change it", ((Grid)Parts.Get(window, "ShortcutRows")).Children.OfType<Button>().Any(b => Equals(b.Tag, action)));
            Say("a desktop's own shortcut can ask for it", Parts.RunStatic(T("App"), "CommandArgument", (object)new[] { "--capture", "scene" }) is "capture-scene"
                && ((IEnumerable)Parts.Need(Parts.RunStatic(T("App"), "ShortcutCommands"))).Cast<object>().Any(c => c.ToString()!.Contains("--capture scene")));
            Parts.RunStatic(settings, "SetShortcutText", action, "");
            Parts.Run(window, "OnKeysChanged");
            Say("a key that is off is not in the tooltip", !Tip().Contains("F11"));

            void Anywhere() { Parts.Run(Parts.Need(Application.Current), "TestRunRemoteCommand", "capture-scene"); Wait(100); }
            // The count on the screen, for when the page isn't in front.
            object card = Parts.Get(Parts.Need(Application.Current), "ShutterCard");
            bool Up() => (bool)Parts.Get(card, "IsShown");
            string Number() => (string)Parts.Get(card, "Number");
            Anywhere();
            Say("on the page it starts the count that is set", Count() != "");
            Say("which the page in front shows itself", !Up());
            Anywhere();
            Say("and calls it off", Count() == "" && InAlbum() == had);
            void Lands(string what)
            {
                had++;
                for (int i = 0; i < 80 && InAlbum() < had; i++) Wait(100);
                Say($"{what} ({InAlbum()} of {had})", InAlbum() == had);
                had = InAlbum();
            }
            Delay(0);
            Parts.Run(window, "LeaveScenes"); Wait(300);
            Say("nothing keeps the scene live with the page closed", !(bool)Parts.Get(studio, "Running"));
            Anywhere();
            Lands("over the album it takes the picture");
            Say("and stays on the album", !Scenes());
            Say("a blink on the screen says so", Up() && Number() == "");
            Wait(2500);
            Say("and goes by itself", !Up());
            Check("the picture from the album");
            Parts.SetStatic(settings, "SceneDelaySeconds", 3);
            window.WindowState = WindowState.Minimized; Wait(200);
            Anywhere();
            Say($"the count is on the screen ({Number()})", Up() && Number() == "3");
            Wait(1200);
            Say($"it goes down and holds the picture back ({Number()})", Up() && Number() is "2" or "1" && InAlbum() == had);
            Say("it takes no keyboard", !((Window)Parts.Get(card, "Window")).IsActive);
            Lands("then it is taken with the window minimized");
            Check("the picture with the count on the screen");
            Wait(2500);
            Anywhere(); Anywhere();
            Say("the same key calls it off and the count goes at once", !Up() && !(bool)Parts.Get(Parts.Get(Parts.Need(Application.Current), "Shutter"), "CountingDown"));
            // Wayland hands a new window the keyboard whether it wants it or not, and lets nobody take Escape from another program.
            Anywhere(); Wait(200);
            ((Window)Parts.Get(card, "Window")).KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Wait(100);
            Say("Escape calls it off where the desktop gives the card the keyboard", !Up() && !(bool)Parts.Get(Parts.Get(Parts.Need(Application.Current), "Shutter"), "CountingDown"));
            if (Up()) { Anywhere(); Wait(100); }
            window.WindowState = WindowState.Normal;
            window.Hide(); Wait(200);
            Anywhere();
            Lands("and with KillerShot only in the tray");
            Say("and the window stays away", !window.IsVisible);
            Wait(300);
            Say("and the scene is let go again", !(bool)Parts.Get(studio, "Running"));

            // A window that goes away takes its own count with it, but not one from the key.
            window.Show(); Parts.Run(window, "ShowScenes"); Wait(500);
            CtrlT(); Wait(200);
            window.Hide(); Wait(4500);
            Say($"a count from the page ends with its window ({InAlbum()} of {had})", InAlbum() == had);
            Parts.RunStatic(settings, "SetShortcutText", action, "");
            window.Show(); Parts.Run(window, "ShowScenes"); Wait(300);
            Anywhere();
            window.Hide();
            Lands("one from the key goes on");

            // Nothing to take: it opens the page that makes a scene.
            window.Show(); Parts.Run(window, "LeaveScenes");
            ((IList)Parts.Get(set, "Scenes")).Clear();
            Parts.Run(studio, "Edited"); Wait(200);
            Anywhere();
            Say("without a scene it opens the Scenes page", Scenes() && Count() == "");
        }

        Directory.Delete(home, true);
        Console.WriteLine(_failed == 0 ? "PASS" : $"{_failed} FAILED");
        return _failed == 0 ? 0 : 1;

        void Check(string what)
        {
            var item = ((IEnumerable)Parts.Need(library.GetMethod("Items", All)).Invoke(null, [null])!).Cast<object>().MaxBy(i => (long)Parts.Get(i, "Id"));
            var image = (Bitmap)Parts.Need(library.GetMethod("LoadImage", All, [typeof(long)])).Invoke(null, [Parts.Get(Parts.Need(item), "Id")])!;
            int width = image.PixelSize.Width, height = image.PixelSize.Height;
            byte[] sent = new byte[1920 * 1080 * 4], kept = new byte[width * height * 4];
            Parts.Run(studio, "CopyTo", sent);
            Say($"{what} is read as blue, green, red and alpha ({image.Format})", image.Format == Avalonia.Platform.PixelFormat.Bgra8888);
            var into = GCHandle.Alloc(kept, GCHandleType.Pinned);
            image.CopyPixels(new PixelRect(image.PixelSize), into.AddrOfPinnedObject(), kept.Length, width * 4);
            into.Free();
            int different = 0;
            if (width == 1920 && height == 1080)
                for (int i = 0; i < sent.Length; i++) if (i % 4 != 3 && Math.Abs(sent[i] - kept[i]) > 1) different++;
            Say($"{what} is the scene as the camera sends it ({width} x {height}, {different} different)", width == 1920 && height == 1080 && different == 0);
            Say($"{what} can't be seen through", Enumerable.Range(0, width * height).All(i => kept[i * 4 + 3] == 255));
            Say($"{what} is filed under the scene's name ({Parts.Get(item!, "Mode")})", (string)Parts.Get(item!, "Mode") == "scene"
                && item!.GetType().GetProperties(All).Any(p => Equals(p.GetValue(item), "Me at my desk")));
        }
    }

    /// <summary>The color of a small square, as the window shows it.</summary>
    private static (int R, int G, int B) Average(Bitmap picture, Point at, int size)
    {
        byte[] pixels = new byte[size * size * 4];
        var into = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        picture.CopyPixels(new PixelRect((int)at.X, (int)at.Y, size, size), into.AddrOfPinnedObject(), pixels.Length, size * 4);
        into.Free();
        int Sum(int channel) => Enumerable.Range(0, size * size).Sum(i => pixels[i * 4 + channel]) / (size * size);
        bool blueFirst = picture.Format == Avalonia.Platform.PixelFormat.Bgra8888;
        return (Sum(blueFirst ? 2 : 0), Sum(1), Sum(blueFirst ? 0 : 2));
    }

    /// <summary>How many pixels of a place differ between two pictures, everywhere or only on the letters of the second: what isn't like the corner.</summary>
    private static int Different(Bitmap one, Bitmap other, Rect at, bool onLetters = false)
    {
        var place = new PixelRect((int)at.X, (int)at.Y, (int)Math.Ceiling(at.Width), (int)Math.Ceiling(at.Height));
        byte[] Read(Bitmap picture)
        {
            byte[] pixels = new byte[place.Width * place.Height * 4];
            var into = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            picture.CopyPixels(place, into.AddrOfPinnedObject(), pixels.Length, place.Width * 4);
            into.Free();
            return pixels;
        }
        byte[] a = Read(one), b = Read(other);
        return Enumerable.Range(0, a.Length / 4).Count(i => (!onLetters || Math.Abs(b[i * 4 + 1] - b[1]) > 45) && !a.AsSpan(i * 4, 4).SequenceEqual(b.AsSpan(i * 4, 4)));
    }

    private static void Halves(string file)
    {
        var picture = new WriteableBitmap(new PixelSize(640, 360), new Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Opaque);
        using (var locked = picture.Lock())
            for (int y = 0; y < 360; y++)
                for (int x = 0; x < 640; x++)
                    Marshal.WriteInt32(locked.Address, y * locked.RowBytes + x * 4, unchecked((int)(x < 320 ? 0xFF2060C0 : 0xFFC07020)));
        picture.Save(file, new PngBitmapEncoderOptions());
    }

    /// <summary>Lets the app run for a while, as it does with a display.</summary>
    private static void Wait(int milliseconds)
    {
        var frame = new DispatcherFrame();
        using var draw = DispatcherTimer.Run(() => { AvaloniaHeadlessPlatform.ForceRenderTimerTick(); return true; }, TimeSpan.FromMilliseconds(16));
        DispatcherTimer.RunOnce(() => frame.Continue = false, TimeSpan.FromMilliseconds(milliseconds));
        Dispatcher.UIThread.PushFrame(frame);
    }

    private static void Say(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) _failed++;
    }
}
