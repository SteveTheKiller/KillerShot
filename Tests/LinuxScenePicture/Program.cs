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
        foreach (var action in Enum.GetValues(T("Capture.ShortcutAction")))
            Parts.RunStatic(settings, "SetShortcutText", action, "");   // nothing to grab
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
        var both = (Panel)Parts.Need(take.Parent);
        Say("the shutter and its timer are beside Record scene", both == record.Parent && both.Children.IndexOf(take) == both.Children.IndexOf(record) - 2);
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

        object page = Parts.Get(window, "_scenesPage");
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

        // The self timer is a button of its own beside the shutter, and nowhere else.
        var timer = (Button)Parts.Get(window, "_selfTimer");
        string Shown(Control on) => string.Concat(on.GetVisualDescendants().OfType<TextBlock>().Where(t => t.FontSize == 12).Select(t => t.Text));
        string TimerName() => Avalonia.Automation.AutomationProperties.GetName(timer) ?? "";
        Say("the self timer is right after the shutter", both.Children.IndexOf(timer) == both.Children.IndexOf(take) + 1);
        Say($"it is off at first and says so ({Shown(timer)}, {TimerName()})", Shown(timer) == "Off" && TimerName() == "Self timer, Off" && (int)Parts.GetStatic(settings, "SceneDelaySeconds") == 0);
        Say("the side panel has no delay", !((Panel)Parts.Get(page, "_settings")).GetVisualDescendants().OfType<ComboBox>().Any(c => c.Items.OfType<ComboBoxItem>().Any(i => i.Tag is 10)));
        MenuItem[] Choices()
        {
            timer.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Wait(100);
            return [.. ((ItemsControl)Parts.Get(window, "_timerMenu")).Items.OfType<MenuItem>()];
        }
        void Delay(int at)
        {
            var choices = Choices();
            string[] offered = [.. choices.Select(c => c.Header?.ToString() ?? "")];
            if (!offered.SequenceEqual(["Off", "3 s", "5 s", "10 s"])) Say($"it offers Off, 3, 5 and 10 seconds ({string.Join(", ", offered)})", false);
            choices[at].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            Parts.Set(Parts.Get(window, "_timerMenu"), "IsOpen", false);   // as a real click does
            Wait(400);
        }
        Delay(1);
        Say($"it shows what was picked ({Shown(timer)}, {TimerName()})", Shown(timer) == "3 s" && TimerName() == "Self timer, 3 s" && (int)Parts.GetStatic(settings, "SceneDelaySeconds") == 3);
        var now = Choices();
        Say("its menu checks the one that is on", now.Select(c => c.IsChecked).SequenceEqual([false, true, false, false]));
        Parts.Set(Parts.Get(window, "_timerMenu"), "IsOpen", false);
        Wait(100);

        // Called off.
        object modeBefore = Parts.GetStatic(settings, "LastMode");
        CtrlT();
        Wait(300);
        Say($"Ctrl+T starts the count on the stage ({Count()})", Count() == "3");
        Say($"the button calls it off meanwhile ({Name()})", Name() == "Cancel" && take.IsEnabled);
        Say("the timer can't be changed meanwhile", !timer.IsEnabled);
        var stage = (Control)Parts.Get(page, "Stage");
        var text = (TextBlock)Parts.Need(count.Child);
        Say($"the number is a quarter of the picture's height or more ({text.FontSize:0} of {stage.Bounds.Height:0})", text.FontSize >= stage.Bounds.Height / 4);
        var place = count.TranslatePoint(default, stage)!.Value;
        Say("it is in a corner, clear of the middle of the picture", place.X >= 0 && place.Y >= 0 && place.X + count.Bounds.Width < stage.Bounds.Width / 3);
        Say("nothing about it casts a shadow", new Control[] { count, take }.All(c => c.GetSelfAndVisualDescendants().All(v => v.Effect == null)));
        if (pictures != null) window.CaptureRenderedFrame()?.Save(Path.Combine(pictures, "count.png"), new PngBitmapEncoderOptions());
        Wait(1000);
        Say($"a second later it is one less ({Count()})", Count() == "2");
        Press(Key.Escape, PhysicalKey.Escape);
        Wait(100);
        Say("Escape calls it off and stays on the page", Count() == "" && Scenes() && Name() == "Take picture");
        Wait(3500);
        Say("and no picture comes", InAlbum() == 0);
        CtrlT(); Wait(300);
        CtrlT(); Wait(100);
        Say("so does the key again", Count() == "");
        CtrlT(); Wait(300);
        Parts.Run(window, "LeaveScenes"); Wait(3800);
        Say("so does leaving the page", InAlbum() == 0);
        Parts.Run(window, "ShowScenes"); Wait(1500);

        // Taken. The scene as the camera has it is read at the same time.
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
        var motion = app.GetTypes().Single(t => t.Name == "DesktopMotion");
        Parts.SetStatic(motion, "Reduced", true);
        CtrlT();
        Wait(200);
        Say("with animation off in the desktop nothing blinks", blinks == 1);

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
