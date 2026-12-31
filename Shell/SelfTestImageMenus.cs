using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShot.Editor;
using KillerShot.Services;
using KillerFamily.Layout;
using KillerShot.Controls;

namespace KillerShot.Shell;

internal static class SelfTestImageMenus
{
    internal static bool TryRun(string[] args)
    {
        if (args.Length < 2 || (args[0] != "--selftest-image-menus" && args[0] != "--selftest-rail")) return false;
        _ = RunAsync(Path.GetFullPath(args[1]), args.Contains("--show"), args[0] == "--selftest-rail");
        return true;
    }

    private static async Task RunAsync(string folder, bool show, bool railOnly)
    {
        int code = 1;
        MainWindow? window = null;
        string? reportPath = null;
        var report = new List<string>
        {
            "H1: The old left-edge assertion assumes a hidden album pane; the restored pane places the rail between the pane and body.",
            "H2: The album inherited the editor's top side; public side and orientation checks distinguish this from the expected inset.",
            "H3: A delayed layout leaves stale positions; settled bounds must preserve pane, rail, body ordering and visible chevron.",
            "H4: The exact rail-order fixture predates Search and New collection; both controls must participate in reversal."
        };
        try
        {
            if (Directory.Exists(folder)) throw new InvalidOperationException("Use a new image-menu test folder.");
            Directory.CreateDirectory(folder);
            reportPath = Path.Combine(folder, "image-menu-report.txt");
            Settings.UseFolder(Path.Combine(folder, "settings"));
            if (railOnly)
            {
                Settings.SetBool("RailAtRight", false);
                Settings.SetBool("LibraryRailAtRight", true);
            }
            CaptureLibrary.UseFolder(Path.Combine(folder, "library"));
            CaptureLibrary.BackgroundWork = false;
            App.InitializeKit();
            LocaleManager.Apply(Locale.EnUS);
            var pixels = new byte[640 * 400 * 4];
            for (int i = 0; i < pixels.Length; i += 4) { pixels[i] = 110; pixels[i + 1] = 65; pixels[i + 2] = 35; pixels[i + 3] = 255; }
            var image = BitmapSource.Create(640, 400, 96, 96, PixelFormats.Bgra32, null, pixels, 640 * 4);
            image.Freeze();
            if (!CaptureLibrary.OpenAuto()) throw new InvalidOperationException("The scratch library did not open.");
            for (int i = 0; i < 12; i++) CaptureLibrary.AddNow(image, DateTime.Now.AddMinutes(-i), "window", "Picture " + i, null);
            var doc = new EditorDocument(image);
            App.Instance.SetDocument(doc);
            window = new MainWindow { ShowActivated = false, Left = -20000, Top = -20000, Width = 1100, Height = 800, WindowStartupLocation = WindowStartupLocation.Manual };
            window.Show();
            await Task.Delay(200);
            if (!railOnly) CheckImageTransfers(window, image, folder, report);
            if (railOnly)
            {
                var icons = (StackPanel)window.FindName("RailStack");
                foreach (var side in new[] { DockSide.Left, DockSide.Right })
                {
                    window.TestNavigationDock.DockTo(side);
                    foreach (bool minimized in new[] { false, true })
                    {
                        window.TestNavigationDock.IsMinimized = minimized;
                        window.UpdateLayout();
                        var toggle = Visuals(window.TestNavigationDock).OfType<Button>().Single(button =>
                            button.Parent is Grid parent && parent.Children.Contains(icons));
                        Point t = toggle.TranslatePoint(new Point(), window), i = icons.TranslatePoint(new Point(), window);
                        if (t.Y + toggle.ActualHeight >= i.Y)
                            throw new InvalidOperationException("Rail ends are swapped: " + side + ", minimized=" + minimized);
                        var snapshot = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                        snapshot.Render((Visual)window.Content);
                        ImageOutput.SavePng(snapshot, Path.Combine(folder, side + "-" + minimized + ".png"));
                        report.Add("Fixed rail ends: " + side + ", minimized=" + minimized + " PASS");
                    }
                }
                var railCard = window.TestNavigationDock.RailArea.ContextMenu ?? throw new InvalidOperationException("The rail has no card.");
                railCard.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
                if (SelfTestCards.Find(railCard, LocaleManager.Loc("Str_Rail_Flip")) != null)
                    throw new InvalidOperationException("The rail-flip command is still present.");
                App.Instance.SetDocument(null);
                await Task.Delay(100);
                if (window.TestStripDock.Side != DockSide.Right)
                    throw new InvalidOperationException("A saved flip still moves the library rail.");
                report.Add("Removed menu command and ignored saved flip preferences PASS");
                code = 0;
                return;
            }
            if (SystemParameters.HighContrast)
            {
                var frame = (FrameworkElement)window.FindName("FrameHost");
                var bitmap = new RenderTargetBitmap((int)Math.Ceiling(frame.ActualWidth), (int)Math.Ceiling(frame.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(frame);
                var pixel = new byte[4];
                bitmap.CopyPixels(new Int32Rect(bitmap.PixelWidth / 2, 0, 1, 1), pixel, 4, 0);
                var expected = SystemColors.WindowTextColor;
                if (pixel[0] != expected.B || pixel[1] != expected.G || pixel[2] != expected.R || pixel[3] != 255)
                    throw new InvalidOperationException("The contrast theme must draw the outer app border in Windows text color.");
                ImageOutput.SavePng(bitmap, Path.Combine(folder, "contrast-window.png"));
                report.Add("Windows contrast theme: visible outer app border PASS");
            }
            window.TestStripDock.DockTo(DockSide.Top);
            window.UpdateLayout();
            var contentPane = (FrameworkElement)window.FindName("ContentPane");
            double leftGutter = contentPane.TranslatePoint(new Point(), window.TestStripDock).X;
            if (Math.Abs(leftGutter) > .01)
                throw new InvalidOperationException("The editor must not add a second gutter beside the collection sidebar; actual=" + leftGutter);
            report.Add("Editor keeps the collection sidebar without a duplicate inner gutter PASS");
            foreach (var side in new[] { DockSide.Top, DockSide.Left, DockSide.Right, DockSide.Bottom })
            {
                var resizeHost = side is DockSide.Left or DockSide.Right ? window.TestNavigationDock : window.TestStripDock;
                resizeHost.DockTo(side);
                await Task.Delay(300);   // a moved pane slides open over 180 ms
                window.UpdateLayout();
                var resizePane = (FrameworkElement)resizeHost.Pane!;
                var handle = Visuals(resizeHost).OfType<GridSplitter>().Single(splitter =>
                {
                    DependencyObject? ancestor = VisualTreeHelper.GetParent(splitter);
                    while (ancestor != null && ancestor is not DockHost) ancestor = VisualTreeHelper.GetParent(ancestor);
                    return ReferenceEquals(ancestor, resizeHost);
                });
                var center = handle.TranslatePoint(new Point(handle.ActualWidth / 2, handle.ActualHeight / 2), window);
                var hit = window.InputHitTest(center) as DependencyObject;
                while (hit != null && hit is not GridSplitter) hit = VisualTreeHelper.GetParent(hit);
                if (!ReferenceEquals(hit, handle)) throw new InvalidOperationException(side + " resize handle is covered by " + window.InputHitTest(center)?.GetType().Name
                    + "; hit=" + (window.InputHitTest(center) as FrameworkElement)?.Name + "; bounds=" + center + " " + handle.RenderSize + "; enabled=" + handle.IsEnabled + "; visible=" + handle.IsVisible + ".");
                double before = resizeHost.IsHorizontal ? resizePane.ActualHeight : resizePane.ActualWidth;
                handle.Focus();
                handle.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(handle), 0,
                    resizeHost.IsHorizontal ? Key.Down : Key.Right) { RoutedEvent = Keyboard.KeyDownEvent });
                window.UpdateLayout();
                double after = resizeHost.IsHorizontal ? resizePane.ActualHeight : resizePane.ActualWidth;
                if (Math.Abs(after - before) < 1) throw new InvalidOperationException(side + $" resize handle cannot resize its pane (width {before:0.#}, min {resizePane.MinWidth:0.#}, max {resizePane.MaxWidth:0.#}, host {resizeHost.ActualWidth:0.#}, minimized {resizeHost.IsMinimized}).");
            }
            window.TestStripDock.DockTo(DockSide.Top);
            window.TestNavigationDock.DockTo(DockSide.Left);
            report.Add("Resize handles: hit target and working pane resize on all four edges PASS");
            var rail = (StackPanel)window.FindName("RailStack");
            // Placement lives on the sidebar's and the carousel's own right-click cards, as in KillerPDF and
            // KillerNotes; a rail button for it was a second home.
            if (rail.Children.OfType<Button>().Any(button =>
                System.Windows.Automation.AutomationProperties.GetName(button) == LocaleManager.Loc("Str_Dock_Menu")))
                throw new InvalidOperationException("Strip position belongs to the sidebar and carousel cards, not a rail button.");
            report.Add("Rail: no strip position button PASS");
            if (window.FindName("FooterStripControls") != null)
                throw new InvalidOperationException("Carousel placement belongs to the carousel card, not footer buttons.");
            report.Add("Footer: no carousel placement buttons PASS");
            var leftBar = (Panel)window.FindName("LeftBar");
            var rightBar = (Panel)window.FindName("RightBar");
            if (leftBar.ActualHeight > 50 || rightBar.Children.Count == 0)
                throw new InvalidOperationException("The toolbar must have one row with annotations on the right.");
            report.Add("Toolbar: one row with file actions left and annotations right PASS");
            if (leftBar.Children.OfType<Button>().Any(b => b.IsVisible && b.Name is "RecentBtn" or "SaveAsBtn" or "FitBtn" or "ActualSizeBtn" or "CollectionPickerBtn"))
                throw new InvalidOperationException("The compact toolbar must group file actions and leave collection and zoom in the footer.");
            // The toolbar carries the collection dropdown, so the footer shows only the count and status.
            var collectionPicker = (Button)window.FindName("CollectionPickerBtn");
            if (collectionPicker.IsVisible)
                throw new InvalidOperationException("The footer must not repeat the toolbar's collection dropdown.");
            if (window.TestStrip!.TestCarousel.TranslatePoint(new Point(), window.TestStrip).Y > 8)
                throw new InvalidOperationException("The carousel must start immediately below its top padding, without a caption row.");
            report.Add("Compact toolbar: grouped file actions, no footer collection picker and no carousel header PASS");
            var librarySettings = window.FindName("LibrarySettingsButton") as Button;
            if (librarySettings == null || !librarySettings.IsVisible)
                throw new InvalidOperationException("Library settings must be available in the title bar.");
            var buttonPosition = librarySettings.TranslatePoint(new Point(), window);
            if (buttonPosition.Y >= 40 || buttonPosition.X <= window.ActualWidth / 2)
                throw new InvalidOperationException("Library settings must be on the right of the title bar.");
            string keepBefore = CaptureLibrary.Keep;
            window.TestUseModelessAlbums();
            librarySettings.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            // The album manager opens as its own window, like the KillerNotes and Killendar
            // database dialogs; give it time to lay out on a busy machine.
            for (int wait = 0; wait < 40 && !(window.TestAlbumsOpen && ((FrameworkElement)window.FindName("LibraryKeepCombo")).IsVisible); wait++)
                await Task.Delay(50);
            if (!window.TestAlbumsOpen || !((FrameworkElement)window.FindName("LibraryKeepCombo")).IsVisible
                || Window.GetWindow((FrameworkElement)window.FindName("LibraryKeepCombo")) is not AlbumsDialog
                || window.CaptureSettingsOpen)
                throw new InvalidOperationException("The title-bar button must open the album manager window.");
            window.TestCloseAlbums();
            if (CaptureLibrary.Keep != keepBefore) throw new InvalidOperationException("Opening library settings changed retention.");
            report.Add("Library settings: right title-bar button, album manager window and unchanged retention PASS");
            var editor = (EditorCanvas)window.FindName("Editor");
            var stage = (FrameworkElement)window.FindName("EditorStage");
            var menu = stage.ContextMenu ?? throw new InvalidOperationException("Right-clicking the editor has no context menu.");
            // What a right-click raises: the card rebuilds from the editor's current state.
            void Open() => _ = new SelfTestContextMenus.ContextMenuEventArgsProbe(stage);
            // Tiles carry their command id on Uid; the tiles they open carry it as their Id.
            Button Tile(string id) => SelfTestCards.Tiles(menu).Single(t => t.Uid == id);
            KillerFamily.Controls.CardTile Option(string tile, string id) => (ShotCards.GetFlyoutTiles(Tile(tile)) ?? []).Single(t => t.Id == id);
            string Keys(Button tile) => System.Windows.Automation.AutomationProperties.GetAcceleratorKey(tile);
            Open();
            SelfTestCards.CheckCard(menu, "picture");
            // Every tile shows a glyph; the header is the picture's name, not an action.
            var blank = SelfTestCards.Tiles(menu).Where(t => string.IsNullOrEmpty(t.Content as string)).Select(SelfTestCards.Name).ToArray();
            if (blank.Length > 0) throw new InvalidOperationException("Tiles without a glyph: " + string.Join(", ", blank));
            if (Keys(Tile("copy")) != "Ctrl+C" || Keys(Tile("saveas")) != "Ctrl+Shift+S"
                || !Tile("copy").IsEnabled || Tile("undo").IsEnabled || Tile("redo").IsEnabled)
                throw new InvalidOperationException($"The card's tiles, shortcuts or initial edit states are wrong (copy '{Keys(Tile("copy"))}' {Tile("copy").IsEnabled}, saveas '{Keys(Tile("saveas"))}', undo {Tile("undo").IsEnabled}, redo {Tile("redo").IsEnabled}).");
            doc.Add(new ShapeAnnotation(ShapeKind.Rectangle, new Point(20, 20), new Point(120, 100), Colors.Red, 4));
            Open();
            SelfTestCards.Click(Tile("undo"));
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
            if (doc.State.Items.Count != 0 || !doc.CanRedo) throw new InvalidOperationException("Menu Undo did not undo the mark.");
            Open();
            SelfTestCards.Click(Tile("redo"));
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
            if (doc.State.Items.Count != 1) throw new InvalidOperationException("Menu Redo did not restore the mark.");
            Open();
            Option("tools", "pen").Run!();
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
            Open();
            if (editor.Tool != ToolKind.Pen || Option("tools", "pen") is not { Checked: true, Keys: "P" } || ShotCards.GetFlyoutTiles(Tile("tools"))!.Count(t => t.Checked == true) != 1)
                throw new InvalidOperationException("The Tools tiles did not select the Pen tool and fill it alone.");
            double previousZoom = editor.Zoom;
            Option("zoom", "zoomin").Run!();
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
            if (editor.Zoom <= previousZoom) throw new InvalidOperationException("Menu Zoom in did not zoom the image.");
            Open();
            Option("zoom", "actualsize").Run!();
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
            if (Math.Abs(editor.Zoom - 1) > .001) throw new InvalidOperationException("Menu 100% did not restore actual size.");
            // The Image tile opens the Image button's own tiles, and Resize's sizes work from there.
            async Task<ContextMenu> Opened(Action open, string what, params ContextMenu[] under)
            {
                open();
                for (int wait = 0; wait < 40; wait++)
                {
                    await Task.Delay(50);
                    if (PresentationSource.CurrentSources.Cast<PresentationSource>().Where(s => s.RootVisual != null).SelectMany(s => Visuals(s.RootVisual))
                        .OfType<ContextMenu>().FirstOrDefault(m => m.IsOpen && !under.Contains(m)) is { } found) return found;
                }
                throw new InvalidOperationException(what + " did not open.");
            }
            // Line width opens as tiles that each show a line that thick. Text sizes, from the same button, stay a list.
            async Task CheckLineWidth()
            {
                var widthButton = (Button)window!.FindName("WidthBtn");
                var (toolBefore, widthBefore, themeBefore) = (editor.Tool, editor.StrokeWidth, ThemeManager.Current);
                double[] widths = [2, 4, 6, 10, 16];
                string Pixels(double value) => string.Format(LocaleManager.Loc("Str_Menu_Pixels"), value);
                editor.StrokeWidth = 4;
                foreach (var theme in new[] { Theme.Dark, Theme.Light, Theme.SE98 })
                {
                    ThemeManager.Apply(theme);
                    await Task.Delay(200);
                    var card = await Opened(() => SelfTestCards.Click(widthButton), "Line width");
                    await Task.Delay(300);
                    var tiles = SelfTestCards.Tiles(card).ToArray();
                    if (!tiles.Select(SelfTestCards.Name).SequenceEqual(widths.Select(Pixels)) || SelfTestCards.Title(card) != LocaleManager.Loc("Str_Menu_StrokeWidth"))
                        throw new InvalidOperationException($"{theme}: Line width opens [{string.Join(", ", tiles.Select(SelfTestCards.Name))}].");
                    if (!tiles.Where(SelfTestCards.IsOn).Select(SelfTestCards.Name).SequenceEqual([Pixels(4)]))
                        throw new InvalidOperationException(theme + ": the width in use must be the one filled tile.");
                    // 98SE has the plain line, and the other themes have it drawn as a Killer icon.
                    double[] samples = tiles.Select(tile => theme == Theme.SE98
                        ? Visuals(tile).OfType<System.Windows.Shapes.Rectangle>().Single(line => line.IsVisible && line.Fill != null).ActualHeight
                        : Visuals(tile).OfType<Controls.LineIcon>().Single(line => line.IsVisible).Thick).ToArray();
                    if (!samples.SequenceEqual(widths))
                        throw new InvalidOperationException($"{theme}: the tiles show lines of {string.Join(", ", samples)} px.");
                    var root = (FrameworkElement)PresentationSource.FromVisual(card)!.RootVisual;
                    var shot = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth * 2), (int)Math.Ceiling(root.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
                    shot.Render(root);
                    ImageOutput.SavePng(shot, Path.Combine(folder, "line-width-" + theme + ".png"));
                    card.IsOpen = false;
                    await Task.Delay(300);
                }
                ThemeManager.Apply(themeBefore);
                var widthCard = await Opened(() => SelfTestCards.Click(widthButton), "Line width");
                SelfTestCards.Click(SelfTestCards.Tile(widthCard, Pixels(10)));
                await Task.Delay(400);
                if (widthCard.IsOpen || editor.StrokeWidth != 10 || Settings.Get("StrokeWidth") != "10")
                    throw new InvalidOperationException($"10 px set {editor.StrokeWidth}, saved {Settings.Get("StrokeWidth")}, and the card is {(widthCard.IsOpen ? "open" : "closed")}.");
                editor.SetTool(ToolKind.Text);
                var list = await Opened(() => SelfTestCards.Click(widthButton), "Text size");
                string[] rows = list.Items.OfType<MenuItem>().Where(row => row.IsEnabled).Select(row => Convert.ToString(row.Header)!).ToArray();
                if (!rows.SequenceEqual(new double[] { 14, 18, 24, 32, 48, 72 }.Select(Pixels)))
                    throw new InvalidOperationException($"Text size lists [{string.Join(", ", rows)}].");
                list.IsOpen = false;
                await Task.Delay(300);
                editor.SetTool(toolBefore);
                editor.StrokeWidth = widthBefore;
                report.Add("Line width opens as tiles with a line of each width, in Dark, Light and 98SE; Text size stays a list PASS");
            }
            var button = await Opened(() => SelfTestCards.Click((Button)window.FindName("ImageBtn")), "The Image card");
            string[] onToolbar = SelfTestCards.Names(button);
            button.IsOpen = false;
            await Task.Delay(300);
            Open();
            menu.PlacementTarget = stage;
            await Opened(() => menu.IsOpen = true, "The picture card");
            var imageTiles = await Opened(() => SelfTestCards.Click(Tile("image")), "The picture card's Image tile", menu);
            if (!SelfTestCards.Names(imageTiles).SequenceEqual(onToolbar))
                throw new InvalidOperationException($"The Image tile opens [{string.Join(", ", SelfTestCards.Names(imageTiles))}] and the Image button [{string.Join(", ", onToolbar)}].");
            var sizes = await Opened(() => SelfTestCards.Click(SelfTestCards.Tile(imageTiles, LocaleManager.Loc("Str_Img_Resize"))), "Resize on the Image tiles", menu, imageTiles);
            if (!menu.IsOpen || !imageTiles.IsOpen) throw new InvalidOperationException("Opening the sizes closed a card under it.");
            int wide = doc.PixelWidth;
            sizes.Items.OfType<MenuItem>().First(m => Convert.ToString(m.Header)!.StartsWith("50")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Task.Delay(300);
            if (doc.PixelWidth != wide / 2 || menu.IsOpen || imageTiles.IsOpen)
                throw new InvalidOperationException($"50% made {wide} into {doc.PixelWidth}, and the cards are {(menu.IsOpen || imageTiles.IsOpen ? "open" : "closed")}.");
            doc.Undo();
            report.Add("Picture card: Image opens the Image button's tiles, and a size from there works PASS");
            // Tools three across, Zoom level and Arrange two by two; a click there works and closes both cards.
            editor.SelectAll();
            foreach (var (id, count, across, pick) in new[] { ("tools", Enum.GetValues<ToolKind>().Length, 3, "highlighter"), ("zoom", 4, 2, "zoomin"), ("layer", 4, 2, "front") })
            {
                Open();
                await Opened(() => menu.IsOpen = true, "The picture card");
                var tiles = await Opened(() => SelfTestCards.Click(Tile(id)), "The picture card's " + id + " tile", menu);
                await Task.Delay(200);
                var shown = SelfTestCards.Tiles(tiles).ToArray();
                int columns = shown.Select(t => Math.Round(t.TranslatePoint(new Point(), tiles).X)).Distinct().Count();
                if (shown.Length != count || columns != across || shown.Any(t => string.IsNullOrEmpty(t.Content as string)))
                    throw new InvalidOperationException($"{id} opens {shown.Length} tiles in {columns} columns: {string.Join(", ", shown.Select(SelfTestCards.Name))}.");
                double zoom = editor.Zoom;
                SelfTestCards.Click(SelfTestCards.Tile(tiles, Option(id, pick).Caption));
                await Task.Delay(400);
                if (menu.IsOpen || tiles.IsOpen) throw new InvalidOperationException(id + ": a tile left the card open.");
                if (id == "tools" && editor.Tool != ToolKind.Highlighter || id == "zoom" && editor.Zoom <= zoom) throw new InvalidOperationException(id + ": the tile did nothing.");
                if (id == "tools") editor.SelectAll();
            }
            Option("tools", "pen").Run!(); // what follows draws with the pen
            report.Add("Picture card: Tools, Zoom level and Arrange open as tiles that work PASS");
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);   // the pen is picked by then
            await CheckLineWidth();
            Open();
            menu.ApplyTemplate();
            var surface = (FrameworkElement)VisualTreeHelper.GetChild(menu, 0);
            surface.Opacity = 1; surface.Margin = new Thickness(0);
            surface.Measure(new Size(500, double.PositiveInfinity));
            surface.Arrange(new Rect(surface.DesiredSize)); surface.UpdateLayout();
            var capture = new RenderTargetBitmap((int)Math.Ceiling(surface.ActualWidth), (int)Math.Ceiling(surface.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            capture.Render(surface);
            ImageOutput.SavePng(capture, Path.Combine(folder, "editor-menu.png"));
            report.Add("Editor menu: shortcuts, enabled states, Undo, Redo, tool selection and zoom PASS");
            foreach (var (side, view) in new[] { (DockSide.Top, "shelves"), (DockSide.Bottom, "shelves") })
            {
                window.TestStripDock.DockTo(side);
                await Task.Delay(300);
                FrameworkElement browser = Visuals(window.TestStrip!).OfType<FrameworkElement>().First(e => e.IsVisible &&
                    e is CoverFlow);
                browser.Focus();
                browser.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(browser), 0, Key.Apps) { RoutedEvent = Keyboard.KeyDownEvent });
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                var opened = PresentationSource.CurrentSources.Cast<PresentationSource>().Where(s => s.RootVisual != null)
                    .SelectMany(s => Visuals(s.RootVisual)).OfType<ContextMenu>().SingleOrDefault(m => m.IsOpen);
                // The picture card's Copy is a quick-strip button, named for the action.
                if (opened == null || SelfTestCards.TextRows(opened) != null || SelfTestCards.Find(opened, LocaleManager.Loc("Str_Lib_Copy")) == null)
                    throw new InvalidOperationException(view + " has no image menu through the context-menu key.");
                opened.IsOpen = false;
                await Task.Delay(250);
                if (!ReferenceEquals(App.Instance.Document, doc)) throw new InvalidOperationException("Opening a strip menu replaced the editor document.");
                report.Add("Strip " + view + ": context menu and unchanged editor PASS");
            }
            window.TestStripDock.DockTo(DockSide.Top);
            doc.MarkSaved();
            App.Instance.SetDocument(null);
            window.UpdateLayout();
            var albumDock = window.TestStripDock;
            var albumPane = window.TestStrip!;
            var albumChevron = Visuals(albumDock).OfType<Button>().Single(button =>
                button.Parent is Grid parent && parent.Children.Contains(rail));
            double paneRight = albumPane.TranslatePoint(new Point(albumPane.ActualWidth, 0), albumDock).X;
            double railLeft = rail.TranslatePoint(new Point(), albumDock).X;
            double railRight = rail.TranslatePoint(new Point(rail.ActualWidth, 0), albumDock).X;
            double bodyLeft = contentPane.TranslatePoint(new Point(), albumDock).X;
            if (albumDock.Side != DockSide.Left || albumDock.IsHorizontal || !albumDock.ShowPane || !albumPane.IsVisible
                || rail.Orientation != Orientation.Vertical || !albumChevron.IsVisible
                || railLeft < paneRight - 1 || railRight > bodyLeft + 1
                || albumChevron.TranslatePoint(new Point(0, albumChevron.ActualHeight), albumDock).Y
                    >= rail.TranslatePoint(new Point(), albumDock).Y)
                throw new InvalidOperationException("The album must keep its visible pane on the left, its chevron above the icons, and its rail between pane and body.");
            report.Add($"Album sidebar: left pane, visible chevron and vertical rail between pane/body ({paneRight:F1}, {railLeft:F1}, {railRight:F1}, {bodyLeft:F1}) PASS");
            Open();
            if (Tile("copy").IsEnabled || Tile("save").IsEnabled || Tile("undo").IsEnabled)
                throw new InvalidOperationException("Editor menu actions must be disabled without an image.");
            long collection = CaptureLibrary.CreateCollection("Resize checks");
            CaptureLibrary.Move(CaptureLibrary.Items().Take(3).Select(i => i.Id), collection);
            CardColors.SetCollection(collection, Colors.LimeGreen);
            await Task.Delay(100);
            collectionPicker.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
            ContextMenu OpenMenu() => PresentationSource.CurrentSources.Cast<PresentationSource>().Where(s => s.RootVisual != null)
                .SelectMany(s => Visuals(s.RootVisual)).OfType<ContextMenu>().Single(m => m.IsOpen);
            // The picker's menu is a snapshot of the strip's collection list, and the strip reloads that list
            // a beat after the collection is created (longer under suite load). Reopen it until the new
            // collection is on it, for up to 5 s.
            MenuItem? resizeChecks = null;
            var waitMenu = System.Diagnostics.Stopwatch.StartNew();
            while (true)
            {
                var open = PresentationSource.CurrentSources.Cast<PresentationSource>().Where(s => s.RootVisual != null)
                    .SelectMany(s => Visuals(s.RootVisual)).OfType<ContextMenu>().Where(m => m.IsOpen).ToList();
                resizeChecks = open.SelectMany(m => m.Items.OfType<MenuItem>()).FirstOrDefault(i => Equals(i.Header, "Resize checks"));
                if (resizeChecks != null || waitMenu.ElapsedMilliseconds > 5000) break;
                foreach (var stale in open) stale.IsOpen = false;
                await Task.Delay(200);
                collectionPicker.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
            }
            if (resizeChecks == null)
                throw new InvalidOperationException("The collection picker must open a menu listing the new collection.");
            var sourceMenu = OpenMenu();
            resizeChecks.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            sourceMenu.IsOpen = false;
            window.TestLibrary.TestSet("grid", "collection", "");
            await Task.Delay(150);
            window.UpdateLayout();
            var tileButtons = Visuals(window.TestLibrary).OfType<Button>().Where(b => b.IsVisible && b.Style == window.TestLibrary.FindResource("LibTile")).ToList();
            if (tileButtons.Count != 3 || ((TextBlock)window.FindName("CollectionCountText")).Text != "3 captures")
                throw new InvalidOperationException("The footer collection choice must filter the album and update its count.");
            if (tileButtons.Any(b => b.BorderThickness != new Thickness(2)))
                throw new InvalidOperationException("Album cards must have a 2px border around every edge.");
            var cardFrame = Visuals(tileButtons[0]).OfType<PhotoCardBorder>().Single();
            var frameBitmap = new RenderTargetBitmap((int)Math.Ceiling(cardFrame.ActualWidth), (int)Math.Ceiling(cardFrame.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            frameBitmap.Render(cardFrame);
            ImageOutput.SavePng(frameBitmap, Path.Combine(folder, "card-two-tone-frame.png"));
            foreach (var (outer, inner) in new[]
            {
                (new Int32Rect(0, frameBitmap.PixelHeight / 2, 1, 1), new Int32Rect(1, frameBitmap.PixelHeight / 2, 1, 1)),
                (new Int32Rect(frameBitmap.PixelWidth - 1, frameBitmap.PixelHeight / 2, 1, 1), new Int32Rect(frameBitmap.PixelWidth - 2, frameBitmap.PixelHeight / 2, 1, 1)),
                (new Int32Rect(frameBitmap.PixelWidth / 2, 0, 1, 1), new Int32Rect(frameBitmap.PixelWidth / 2, 1, 1, 1)),
                (new Int32Rect(frameBitmap.PixelWidth / 2, frameBitmap.PixelHeight - 1, 1, 1), new Int32Rect(frameBitmap.PixelWidth / 2, frameBitmap.PixelHeight - 2, 1, 1)),
            })
            {
                byte[] outerPixel = new byte[4], innerPixel = new byte[4];
                frameBitmap.CopyPixels(outer, outerPixel, 4, 0);
                frameBitmap.CopyPixels(inner, innerPixel, 4, 0);
                double outerGreen = outerPixel[3] == 0 ? 0 : outerPixel[1] * 255d / outerPixel[3];
                double innerGreen = innerPixel[3] == 0 ? 0 : innerPixel[1] * 255d / innerPixel[3];
                if (outerGreen < innerGreen + 20)
                    throw new InvalidOperationException($"Every card edge needs an accent outer pixel and a darker inner pixel: {outer}, outer={string.Join(',', outerPixel)}, inner={string.Join(',', innerPixel)}.");
            }
            report.Add("Album: footer collection filter, matching count and full 2px card border PASS");
            collectionPicker.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
            sourceMenu = OpenMenu();
            sourceMenu.Items.OfType<MenuItem>().Single(i => Equals(i.Header, LocaleManager.Loc("Str_Strip_All"))).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            sourceMenu.IsOpen = false;
            App.Instance.SetDocument(doc);
            await Task.Delay(100);
            if (window.TestStripDock.Side != DockSide.Top) throw new InvalidOperationException("Returning to the editor must preserve its saved top strip.");
            window.TestNavigationDock.DockTo(DockSide.Right);
            window.UpdateLayout();
            if (rail.TranslatePoint(new Point(), window).X < window.ActualWidth / 2)
                throw new InvalidOperationException("The horizontal rail must stay on the right after the editor reopens.");
            var toolbarMenu = (ContextMenu)window.FindName("ToolbarMenu");
            SelfTestCards.CheckCard(toolbarMenu, "toolbar");
            var hideToolbar = SelfTestCards.Tile(toolbarMenu, LocaleManager.Loc("Str_Toolbar_Hide"));
            SelfTestCards.Click(hideToolbar);
            var overflow = (Button)window.FindName("ToolbarOverflowButton");
            // Hiding glides the row shut over 280 ms, as in KillerPDF; check where it lands.
            await Task.Delay(600);
            window.UpdateLayout();
            if (((RowDefinition)window.FindName("ToolbarRowDef")).ActualHeight > 0.5)
                throw new InvalidOperationException("The toolbar row must close all the way when the glide ends.");
            if (!overflow.IsVisible || ((FrameworkElement)window.FindName("ToolbarGrid")).IsVisible)
                throw new InvalidOperationException("A hidden toolbar must have a visible title-bar overflow.");
            overflow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var more = (ContextMenu)window.FindName("MoreMenu");
            foreach (string key in new[] { "Str_Btn_Capture", "Str_Btn_Print", "Str_Tool_Pen", "Str_Btn_Color", "Str_Btn_Width" })
                if (SelfTestCards.Find(more, LocaleManager.Loc(key)) == null)
                    throw new InvalidOperationException("The hidden toolbar lost " + key);
            SelfTestCards.CheckCard(more, "More");
            if (SelfTestCards.Find(more, LocaleManager.Loc("Str_Toolbar_Hide")) is not { } showToolbar || !SelfTestCards.IsOn(showToolbar))
                throw new InvalidOperationException("The More card must offer Hide toolbar, filled, while the toolbar is hidden.");
            more.IsOpen = false;
            SelfTestCards.Click(showToolbar);
            await Task.Delay(600);
            window.UpdateLayout();
            if (((RowDefinition)window.FindName("ToolbarRowDef")).ActualHeight < 41.5 || !((FrameworkElement)window.FindName("ToolbarGrid")).IsVisible)
                throw new InvalidOperationException("The toolbar row must open to its full height when the glide ends.");
            report.Add("Toolbar: Alt+M glides the row shut and open again PASS");
            report.Add("Rail and toolbar: fixed right end survives layout; hidden actions remain in title-bar overflow PASS");
            var railMenu = window.TestNavigationDock.RailArea.ContextMenu ?? throw new InvalidOperationException("The rail has no card.");
            void OpenRail() => railMenu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
            OpenRail();
            if (SelfTestCards.Find(railMenu, LocaleManager.Loc("Str_Rail_Flip")) != null)
                throw new InvalidOperationException("The removed rail-flip command is still present.");
            window.UpdateLayout();
            if (rail.TranslatePoint(new Point(), window).X < window.ActualWidth / 2)
                throw new InvalidOperationException("The horizontal rail must stay on the right.");
            var themeButton = (Button)window.FindName("ThemeButton");
            themeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var themeMenu = (ContextMenu)window.FindName("ThemeMenu");
            // Family rule (FlyoutPlacement.cs): the theme menu always opens in the content pane's corner.
            if (!themeMenu.IsOpen || themeMenu.Placement != System.Windows.Controls.Primitives.PlacementMode.Custom
                || ReferenceEquals(themeMenu.PlacementTarget, themeButton))
                throw new InvalidOperationException("The theme flyout does not open in the content pane's corner.");
            report.Add("Theme flyout inset: " + CheckThemeMenuInset(themeMenu) + " PASS");
            themeMenu.IsOpen = false;
            FrameworkElement[] expectedRail = [(Button)window.FindName("CaptureSettingsButton"), (Button)window.FindName("VideoSettingsButton"),
                (Button)window.FindName("QrReadingButton"), (Button)window.FindName("ShortcutsButton"),
                (Button)window.FindName("LangButton"), themeButton, (Button)window.FindName("SettingsButton")];
            if (!rail.Children.Cast<UIElement>().SequenceEqual(expectedRail))
                throw new InvalidOperationException("Rail order must put app controls before Shortcuts, Language and Theme, with the App Settings gear last.");
            // The rail belongs to the sidebar, so its menu holds sidebar options only: no reverse
            // order, no album views (those are the content area's), and the sides it can take.
            OpenRail();
            bool Has(string key) => SelfTestCards.Find(railMenu, LocaleManager.Loc(key)) != null;
            if (Has("Str_Rail_Reverse") || Has("Str_Lib_ViewGrid") || Has("Str_Dock_Top") || !Has("Str_Dock_Left") || !Has("Str_Sidebar_Compact"))
                throw new InvalidOperationException("The rail menu must hold the sidebar's options and nothing from the content area or carousel.");
            if (!rail.Children.Cast<UIElement>().SequenceEqual(expectedRail)
                || rail.TranslatePoint(new Point(), window).X < window.ActualWidth / 2)
                throw new InvalidOperationException("The rail must keep every control at the fixed right end.");
            report.Add("Rail menu: fixed ends, sidebar options only and theme flyout in the pane corner PASS");
            var printPreview = new PrintPreviewWindow(window, doc.Render(), "Edited screenshot");
            printPreview.Show();
            await Task.Delay(100);
            var previewImage = Visuals(printPreview).OfType<Image>().Single(i => System.Windows.Automation.AutomationProperties.GetName(i) == "Edited screenshot");
            if (previewImage.Source is not BitmapSource previewBitmap || previewBitmap.PixelWidth != 640)
                throw new InvalidOperationException("The print preview did not show the edited screenshot.");
            var markPixel = new byte[4];
            previewBitmap.CopyPixels(new Int32Rect(20, 20, 1, 1), markPixel, 4, 0);
            if (markPixel[2] < 200 || markPixel[1] > 80) throw new InvalidOperationException("The print preview lost the red annotation.");
            var printShot = new RenderTargetBitmap((int)printPreview.ActualWidth, (int)printPreview.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            printShot.Render((Visual)printPreview.Content);
            ImageOutput.SavePng(printShot, Path.Combine(folder, "print-preview.png"));
            printPreview.Close();
            if (printPreview.Printed) throw new InvalidOperationException("Closing print preview sent a job.");
            report.Add("Print preview: edited image and red annotation visible; closing does not print PASS");
            ColorPickerDialog? colorPicker = null;
            var originalColor = editor.Color;
            _ = window.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(async () =>
            {
                await Task.Delay(200);
                colorPicker = Application.Current.Windows.OfType<ColorPickerDialog>().SingleOrDefault();
                colorPicker?.Close();
            }));
            ((Button)window.FindName("ColorBtn")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(350);
            if (colorPicker == null || editor.Color != originalColor)
                throw new InvalidOperationException("Annotation color must open the full family picker and preserve the color when canceled.");
            if (leftBar.Children.OfType<Button>().Concat(rightBar.Children.OfType<Button>()).Any(b => b.Name == "LibraryBtn" && b.IsVisible))
                throw new InvalidOperationException("Library views belong in the footer, without a duplicate toolbar button.");
            report.Add("Annotation color: full family picker and unchanged color after Cancel PASS");
            ThemeManager.Apply(Theme.Dark);
            ThemeManager.ApplyAccent(Theme.Dark, Accent.Red);
            window.UpdateLayout();
            var activeTool = (Button)window.FindName("ToolPenBtn");
            if (activeTool.Tag is not "on" || activeTool.Foreground is not SolidColorBrush activeInk
                || window.FindResource("SelectionFg") is not SolidColorBrush pickedInk || activeInk.Color != pickedInk.Color)
                throw new InvalidOperationException("The active tool must be a picked piece with the selection's text color.");
            var sliderPill = Visuals(window.TestStrip!).OfType<Border>().Single(b => b.Name == "pill");
            if (sliderPill.Background is not SolidColorBrush sliderInk || sliderInk.Color != Color.FromRgb(0xEA, 0x52, 0x4C))
                throw new InvalidOperationException("The Dark Red carousel slider must use the deeper red accent.");
            var finalShot = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            finalShot.Render((Visual)window.Content);
            ImageOutput.SavePng(finalShot, Path.Combine(folder, "compact-editor-red.png"));
            report.Add("Dark Red active tool: a picked piece in the selection's colors PASS");
            File.WriteAllLines(reportPath, report);
            if (show)
            {
                var closed = new TaskCompletionSource(); window.Closed += (_, _) => closed.SetResult();
                window.Left = 120; window.Top = 80;
                await closed.Task;
                window = null;
            }
            code = 0;
        }
        catch (Exception ex) { report.Add(ex.ToString()); }
        finally
        {
            window?.Close();
            if (reportPath != null) File.WriteAllLines(reportPath, report);
            App.Instance.Shutdown(code);
        }
    }

    private static void CheckImageTransfers(MainWindow window, BitmapSource image, string folder, List<string> report)
    {
        string fixture = Path.Combine(folder, "dropped.png");
        ImageOutput.SavePng(image, fixture);
        var files = new DataObject(DataFormats.FileDrop, new[] { fixture });
        var before = App.Instance.Document;
        if (!window.DropImages(files) || App.Instance.Document?.FilePath != fixture)
            throw new InvalidOperationException("A dropped file must open through the editor's image boundary.");
        var incoming = App.Instance.Document;
        if (window.DropImages(new DataObject(DataFormats.Text, "not an image")) || !ReferenceEquals(incoming, App.Instance.Document))
            throw new InvalidOperationException("Unsupported drops must preserve the document.");
        incoming!.Add(new ShapeAnnotation(ShapeKind.Redact, new Point(10, 10), new Point(40, 40), Colors.Black, 1));
        string exported;
        using (var transfer = ImageDrag.CreateTransfer(incoming.Render()))
        {
            var data = new DataObject(transfer.Data);
            report.Add("Native image transfer formats: " + string.Join(", ", data.GetFormats()));
            if (data.GetData(DataFormats.FileDrop) is not string[] { Length: 1 } paths)
                throw new InvalidOperationException("A dragged image must offer a shell file drop.");
            exported = paths[0];
            var result = ImageOutput.Load(exported);
            var pixel = new byte[4];
            result.CopyPixels(new Int32Rect(20, 20, 1, 1), pixel, 4, 0);
            if (result.PixelWidth != 640 || result.PixelHeight != 400 || pixel[0] != 0 || pixel[1] != 0 || pixel[2] != 0 || pixel[3] != 255)
                throw new InvalidOperationException("Drag export must preserve full resolution and current annotations.");
        }
        if (File.Exists(exported) || !File.Exists(fixture) || !incoming.Dirty)
            throw new InvalidOperationException("Canceling a drag must remove its export and preserve the original image and edits.");
        incoming.MarkSaved();
        App.Instance.SetDocument(null);
        int count = CaptureLibrary.Items().Count;
        if (!window.DropImages(files) || CaptureLibrary.Items().Count != count + 1 || App.Instance.Document != null)
            throw new InvalidOperationException("Dropping into the album must import without opening an editor.");
        App.Instance.SetDocument(before);
        report.Add("Image transfers: file drop opens editor, album drop imports, unsupported data ignored, full-size annotated shell export and cancellation cleanup PASS");
    }

    private static IEnumerable<object> Descendants(ItemsControl parent)
    {
        foreach (object item in parent.Items)
        {
            yield return item;
            if (item is ItemsControl child) foreach (object nested in Descendants(child)) yield return nested;
        }
    }

    // Family rule: the hover rows, the accent pills, the first row and Film Grain sit 8px from the
    // theme card's outer edge on every side. Measured from the live menu's layout.
    private static string CheckThemeMenuInset(ContextMenu menu)
    {
        menu.ApplyTemplate(); menu.UpdateLayout();
        if (menu.ActualWidth == 0)
        {
            menu.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            menu.Arrange(new Rect(menu.DesiredSize)); menu.UpdateLayout();
        }
        var card = Visuals(menu).OfType<FrameworkElement>().First(e => e.Margin == new Thickness(22, 18, 22, 26));
        Rect Bounds(FrameworkElement e) => e.TransformToAncestor(card).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight));
        var parts = new List<Rect>(); int pills = 0;
        foreach (var control in Visuals(menu).OfType<System.Windows.Controls.Primitives.ToggleButton>())
        {
            if (!control.IsVisible || control.ActualWidth == 0) continue;
            if (control.Template?.FindName("bd", control) is FrameworkElement hover) parts.Add(Bounds(hover));
            else if (control is RadioButton { GroupName: "ThemeAccentGroup" }) { parts.Add(Bounds(control)); pills++; }
        }
        double w = card.ActualWidth, h = card.ActualHeight;
        double left = parts.Min(r => r.Left), top = parts.Min(r => r.Top);
        double right = w - parts.Max(r => r.Right), bottom = h - parts.Max(r => r.Bottom);
        // Layout rounding snaps to device pixels, so at a fractional scale an edge can land one
        // device pixel off (8.67 at 150%); anything more is a real layout error.
        double pixel = 1 / VisualTreeHelper.GetDpi(card).DpiScaleX;
        string measured = $"L{left:0.##} T{top:0.##} R{right:0.##} B{bottom:0.##} at {1 / pixel:0.##}x, {pills} pills";
        if (pills == 0 || new[] { left, top, right, bottom }.Any(gap => Math.Abs(gap - 8) > pixel + 0.01))
            throw new InvalidOperationException("The theme flyout's rows and pills must sit 8px from every card edge: " + measured + ".");
        return measured;
    }

    private static IEnumerable<DependencyObject> Visuals(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Visuals(VisualTreeHelper.GetChild(root, i))) yield return child;
    }
}
