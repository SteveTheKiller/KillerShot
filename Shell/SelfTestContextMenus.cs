using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using KillerFamily.Layout;
using KillerShot.Controls;
using KillerShot.Services;

namespace KillerShot.Shell;

/// <summary>
/// KillerShot.exe --selftest-context-menus &lt;folder&gt;: each right-click menu holds what belongs
/// where the click lands (sidebar, carousel, content), the sidebar minimizes to one-line
/// collections, the picture menu shows nothing greyed out, a menu's card opens against the
/// pointer, and the sidebar slides instead of jumping. The editor sits off-screen and no menu is
/// opened on screen.
/// </summary>
internal static class SelfTestContextMenus
{
    public static bool TryRun(string[] args)
    {
        if (args is not ["--selftest-context-menus", var folder]) return false;
        _ = RunAsync(Path.GetFullPath(folder));
        return true;
    }

    private static async Task RunAsync(string folder)
    {
        Directory.CreateDirectory(folder);
        var report = new List<string>();
        int exit = 1;
        MainWindow? window = null;
        try
        {
            Settings.UseFolder(Path.Combine(folder, "settings"));
            SqlCipherBootstrap.UseCacheFolderForTests(Path.Combine(folder, "native"));
            CaptureLibrary.UseFolder(Path.Combine(folder, "library"));
            FolderCaptures.UseFolder(Path.Combine(folder, "screenshots"));
            App.InitializeKit();
            if (!CaptureLibrary.OpenAuto()) throw new InvalidOperationException(CaptureLibrary.LoadError);
            window = new MainWindow { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -20000, Top = -20000, Width = 1280, Height = 820 };
            window.Show();
            await Idle();

            var navigation = (CollectionStrip)Field(window, "_navigationStrip")!;
            var carousel = (CollectionStrip)Field(window, "_strip")!;
            var library = (FrameworkElement)window.FindName("Library");
            string[] Rows(FrameworkElement owner)
            {
                var menu = owner.ContextMenu!;
                _ = new ContextMenuEventArgsProbe(owner);
                SelfTestCards.CheckCard(menu, owner.Name is { Length: > 0 } named ? named : owner.GetType().Name);
                return SelfTestCards.Names(menu);
            }
            string L(string key) => LocaleManager.Loc(key);

            var sidebar = Rows(navigation);
            report.Add("sidebar=" + string.Join(" | ", sidebar));
            Check(sidebar.Contains(L("Str_Dock_Left")) && sidebar.Contains(L("Str_Dock_Right")) && sidebar.Contains(L("Str_Sidebar_Compact"))
                && sidebar.Contains(L("Str_CollectionPreview")), "The sidebar menu must hold the sidebar's sides, previews and Minimize.");
            Check(!sidebar.Contains(L("Str_Dock_Top")) && !sidebar.Contains(L("Str_Lib_ViewGrid")) && !sidebar.Contains(L("Str_Rail_Reverse"))
                && !sidebar.Contains(L("Str_Btn_Library")), "The sidebar menu must not hold carousel, content or title-bar options.");
            var strip = Rows(carousel);
            report.Add("carousel=" + string.Join(" | ", strip));
            Check(strip.Contains(L("Str_Dock_Top")) && strip.Contains(L("Str_Dock_Bottom")) && !strip.Contains(L("Str_Dock_Left"))
                && (strip.Contains(L("Str_Dock_Minimize")) || strip.Contains(L("Str_Dock_Restore")))
                && !strip.Contains(L("Str_Lib_ViewGrid")), "The carousel menu must hold the carousel's positions and Minimize only.");
            var content = Rows(library);
            report.Add("content=" + string.Join(" | ", content));
            Check(content.Contains(L("Str_Lib_ViewGrid")) && content.Contains(L("Str_Lib_ViewTimeline"))
                && !content.Any(row => row == L("Str_Dock_Left") || row == L("Str_Dock_Top") || row == L("Str_Sidebar_Compact")),
                "The content menu must hold the views and nothing from the sidebar or carousel.");
            // The card's header names what moves, so a side tile names only the side, as in KillerPDF.
            Check(L("Str_Dock_Left") == "Left" && L("Str_Dock_Top") == "Top", "The dock options must name the side, under a header naming what moves.");
            // Every workspace menu is a KillerUI card: the card style, and a header naming the area.
            foreach (var (area, owner, title) in new (string, FrameworkElement, string)[]
                { ("sidebar", navigation, L("Str_Sidebar_Title")), ("carousel", carousel, L("Str_Carousel_Title")), ("content", library, L("Str_Btn_Library")) })
            {
                var menu = owner.ContextMenu!;
                _ = new ContextMenuEventArgsProbe(owner);
                string? head = menu.Items.OfType<MenuItem>().FirstOrDefault() is { } first && System.Windows.Automation.AutomationProperties.GetName(first) is { Length: > 0 } name ? name : null;
                Check(menu.Style != null && menu.Style == (Style?)window.TryFindResource("CardMenu") && head == title,
                    $"The {area} menu must be a card headed '{title}' (style={(menu.Style == null ? "none" : "set")}, head='{head}').");
            }
            report.Add("menus belong to where the click lands, with plain names: PASS");

            // What a real right-click on the sidebar does: whatever sits under the pointer gets the
            // button-up, and WPF opens a context menu only when nothing handled it. Probe a
            // collection and the empty space under the list.
            window.UpdateLayout();
            foreach (var (label, point) in new[] { ("collection", new Point(navigation.ActualWidth / 2, 60)), ("empty", new Point(navigation.ActualWidth / 2, navigation.ActualHeight - 8)) })
            {
                var hit = navigation.InputHitTest(point) as DependencyObject;
                var chain = new List<string>();
                ContextMenu? owner = null;
                for (var node = hit; node != null; node = System.Windows.Media.VisualTreeHelper.GetParent(node) ?? LogicalTreeHelper.GetParent(node))
                {
                    chain.Add(node.GetType().Name);
                    if (owner == null && node is FrameworkElement { ContextMenu: { } found }) owner = found;
                    if (ReferenceEquals(node, window)) break;
                }
                report.Add($"sidebar_{label}_hit=" + string.Join(" < ", chain.Take(12)));
                Check(hit is UIElement, $"A right-click on the sidebar's {label} must land on an element.");
                var up = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Right) { RoutedEvent = UIElement.MouseRightButtonUpEvent };
                ((UIElement)hit!).RaiseEvent(up);
                Check(!up.Handled, $"Nothing on the sidebar's {label} may swallow the right button, or no menu opens.");
                Check(owner != null, $"The sidebar's {label} must have a context menu above it.");
                var sidebarOpening = new ContextMenuEventArgsProbe((FrameworkElement)(hit as FrameworkElement ?? System.Windows.Media.VisualTreeHelper.GetParent(hit) as FrameworkElement)!);
                Check(!sidebarOpening.Cancelled, $"Opening the sidebar's {label} menu must not be cancelled.");
            }
            report.Add("a real right-click on the sidebar reaches its menu: PASS");

            // A right-click on a collection in the sidebar opens that collection's own card, not
            // the sidebar's: titled with the row under the pointer, with Make PDF when KillerPDF is
            // installed. The sidebar's own card does not borrow the selected collection's name.
            string fakePdf = Path.Combine(folder, "KillerPDF.exe");
            File.WriteAllBytes(fakePdf, [0]);
            KillerPdfHandoff.FindOverride = () => fakePdf;
            // Make PDF needs a picture to work with, so the Screenshots folder gets one.
            string picture = Path.Combine(FolderCaptures.Folder, "card-picture.png");
            Directory.CreateDirectory(FolderCaptures.Folder);
            using (var stream = File.Create(picture))
            {
                var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
                png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(BitmapSourceOf(8, 8)));
                png.Save(stream);
            }
            try
            {
                long clip = CaptureLibrary.AddNow(BitmapSourceOf(64, 48), DateTime.Now, "region", "Sidebar sample", null);
                CaptureLibrary.CreateCollection("Sidebar Pick", [clip]);
                await Task.Delay(100);
                await Idle();
                var rows = (ListBox)Field(navigation, "_browser")!;
                foreach (var (source, name) in new[] { ("c", "Sidebar Pick"), ("folder", FolderCaptures.Name) })
                {
                    var choice = rows.Items.OfType<CollectionChoice>().FirstOrDefault(c => source == "folder" ? c.Source == "folder" : c.Name == name);
                    Check(choice != null, $"The sidebar must list {name}.");
                    rows.ScrollIntoView(choice);
                    window.UpdateLayout();
                    await Idle();
                    var row = (FrameworkElement)rows.ItemContainerGenerator.ContainerFromItem(choice)!;
                    var spot = row.InputHitTest(new Point(row.ActualWidth / 2, row.ActualHeight / 2)) as DependencyObject ?? row;
                    ContextMenu? rowCard = null;
                    FrameworkElement? holder = null;
                    for (var node = spot; node != null && rowCard == null; node = System.Windows.Media.VisualTreeHelper.GetParent(node))
                        if (node is FrameworkElement { ContextMenu: { } found } element) { rowCard = found; holder = element; }
                    Check(rowCard != null && !ReferenceEquals(rowCard, navigation.ContextMenu), $"A right-click on {name} in the sidebar opens the sidebar's menu, not {name}'s card.");
                    var probe = new ContextMenuEventArgsProbe((FrameworkElement)(spot as FrameworkElement ?? holder!));
                    Check(!probe.Cancelled, $"{name}'s card must open.");
                    rowCard = holder!.ContextMenu!;
                    string? head = rowCard.Items.OfType<MenuItem>().FirstOrDefault() is { } first ? System.Windows.Automation.AutomationProperties.GetName(first) : null;
                    SelfTestCards.CheckCard(rowCard, name);
                    var labels = SelfTestCards.Names(rowCard);
                    report.Add($"sidebar_{source}_card=" + string.Join(" | ", labels));
                    Check(head == name, $"{name}'s card must be titled {name}, not '{head}'.");
                    Check(labels.Contains(L("Str_Menu_MakePdf")), $"{name}'s card must offer Make PDF when KillerPDF is installed.");
                    Check(labels.Contains(L("Str_CollectionPreview")), $"{name}'s card must offer the sidebar's preview modes.");
                    rowCard.PlacementTarget = holder;
                    rowCard.IsOpen = true;
                    await Idle();
                    await Task.Delay(500); // past the card's fade-in
                    var rowSurface = (FrameworkElement)System.Windows.Media.VisualTreeHelper.GetChild(rowCard, 0);
                    rowSurface.Opacity = 1; rowSurface.Margin = new Thickness(0);
                    rowSurface.Measure(new Size(500, double.PositiveInfinity));
                    rowSurface.Arrange(new Rect(rowSurface.DesiredSize));
                    rowSurface.UpdateLayout();
                    var rowShot = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(rowSurface.ActualWidth), (int)Math.Ceiling(rowSurface.ActualHeight), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                    rowShot.Render(rowSurface);
                    ImageOutput.SavePng(rowShot, Path.Combine(folder, $"sidebar-row-card-{source}.png"));
                    rowCard.IsOpen = false;
                    await Idle();
                }
                // A folder with no pictures has nothing to put in a PDF, so its card leaves the tile out.
                File.Delete(picture);
                var emptyCard = new ContextMenu();
                ((LibraryView)library).FillFolderMenu(emptyCard, "folder", FolderCaptures.Name);
                var emptyLabels = SelfTestCards.Names(emptyCard);
                report.Add("folder_card_without_pictures=" + string.Join(" | ", emptyLabels));
                Check(!emptyLabels.Contains(L("Str_Menu_MakePdf")), "A folder without pictures must not offer Make PDF.");
                report.Add("make_pdf_only_for_folders_with_pictures=True");
                _ = new ContextMenuEventArgsProbe(navigation);
                var sidebarHead = navigation.ContextMenu!.Items.OfType<MenuItem>().First();
                static IEnumerable<string> Texts(object node) => node switch
                {
                    TextBlock text => [text.Text],
                    DependencyObject parent => LogicalTreeHelper.GetChildren(parent).Cast<object>().SelectMany(Texts),
                    _ => [],
                };
                var headTexts = Texts(sidebarHead).ToArray();
                report.Add("sidebar_head=" + string.Join(" / ", headTexts));
                Check(navigation.SourceCaption.Length > 0 && !headTexts.Contains(navigation.SourceCaption),
                    "The sidebar's own card must not carry the selected collection's name.");
                report.Add("a right-click on a sidebar collection opens its own card with Make PDF: PASS");
            }
            finally { KillerPdfHandoff.FindOverride = null; }

            // The sidebar card as it draws, in the three base themes.
            foreach (var theme in new[] { Theme.Dark, Theme.Light, Theme.SE98 })
            {
                ThemeManager.Apply(theme);
                await Idle();
                var sidebarCard = navigation.ContextMenu!;
                _ = new ContextMenuEventArgsProbe(navigation);
                sidebarCard.PlacementTarget = navigation;
                sidebarCard.IsOpen = true;
                await Idle();
                await Task.Delay(500); // past the card's fade-in
                Check(sidebarCard.Items.OfType<MenuItem>().First().Header is FrameworkElement, $"{theme} sidebar card opens with its title.");
                var surface = (FrameworkElement)System.Windows.Media.VisualTreeHelper.GetChild(sidebarCard, 0);
                surface.Opacity = 1; surface.Margin = new Thickness(0);
                surface.Measure(new Size(500, double.PositiveInfinity));
                surface.Arrange(new Rect(surface.DesiredSize));
                surface.UpdateLayout();
                var sidebarShot = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(surface.ActualWidth), (int)Math.Ceiling(surface.ActualHeight), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                sidebarShot.Render(surface);
                ImageOutput.SavePng(sidebarShot, Path.Combine(folder, $"sidebar-card-{theme}.png"));
                sidebarCard.IsOpen = false;
                await Idle();
            }
            ThemeManager.Apply(Theme.Dark);
            report.Add("sidebar cards render in Dark, Light and SE98: PASS");

            navigation.Compact = true;
            await Idle();
            var browser = (ListBox)Field(navigation, "_browser")!;
            var choices = browser.Items.OfType<CollectionChoice>().ToArray();
            Check(choices.Length > 0 && choices.All(choice => choice.Style == "rows" && choice.Preview.Count == 0),
                "Minimize collections must show every collection as one line without photos.");
            navigation.Compact = false;
            await Idle();
            Check(browser.Items.OfType<CollectionChoice>().All(choice => choice.Style != "rows"), "Turning Minimize off must bring the previews back.");
            report.Add("Minimize collections shows one line each and turns back: PASS");

            // A real album capture in the editor, so the menu has a picture to act on.
            var stage = (FrameworkElement)window.FindName("EditorStage");
            var editor = stage.ContextMenu!;
            var opening = new ContextMenuEventArgsProbe(stage);
            Check(opening.Cancelled, "With no picture open, the picture menu must not open as an empty card.");
            var pixels = BitmapSourceOf(64, 48);
            long id = CaptureLibrary.AddNow(pixels, DateTime.Now, "region", "Menu sample", null);
            App.Instance.OpenLibraryCapture(CaptureLibrary.Items().Single(item => item.Id == id));
            await Idle();
            // The carousel's card, which took over Minimize from the rail's Strip position button. The carousel only
            // shows over an open picture, so it draws here, in the three base themes.
            foreach (var theme in new[] { Theme.Dark, Theme.Light, Theme.SE98 })
            {
                ThemeManager.Apply(theme);
                await Idle();
                var carouselCard = carousel.ContextMenu!;
                _ = new ContextMenuEventArgsProbe(carousel);
                carouselCard.PlacementTarget = carousel;
                carouselCard.IsOpen = true;
                await Idle();
                await Task.Delay(500); // past the card's fade-in
                Check(System.Windows.Media.VisualTreeHelper.GetChildrenCount(carouselCard) > 0, $"{theme} carousel card opens over a picture.");
                var carouselSurface = (FrameworkElement)System.Windows.Media.VisualTreeHelper.GetChild(carouselCard, 0);
                carouselSurface.Opacity = 1; carouselSurface.Margin = new Thickness(0);
                carouselSurface.Measure(new Size(500, double.PositiveInfinity));
                carouselSurface.Arrange(new Rect(carouselSurface.DesiredSize));
                carouselSurface.UpdateLayout();
                var carouselShot = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(carouselSurface.ActualWidth), (int)Math.Ceiling(carouselSurface.ActualHeight), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                carouselShot.Render(carouselSurface);
                ImageOutput.SavePng(carouselShot, Path.Combine(folder, $"carousel-card-{theme}.png"));
                carouselCard.IsOpen = false;
                await Idle();
            }
            ThemeManager.Apply(Theme.Dark);
            await Idle();
            report.Add("carousel cards render over a picture in Dark, Light and SE98: PASS");
            opening = new ContextMenuEventArgsProbe(stage);
            Check(!opening.Cancelled, "With a picture open, the picture menu must open.");
            report.Add("picture_menu=" + string.Join(" | ", SelfTestCards.Names(editor)));
            SelfTestCards.CheckCard(editor, "picture");
            var deleteCapture = SelfTestCards.CheckHeaderDelete(editor, L("Str_Lib_Delete"), "picture");
            Check(deleteCapture.IsEnabled, "The picture card's header Delete must work for an album capture.");
            // A tile that does not apply stays in its place, dimmed: Delete for marks with no mark selected.
            var deleteMark = SelfTestCards.Tile(editor, L("Str_KS_Delete"));
            Check(!deleteMark.IsEnabled, "Delete the selected mark must be dimmed with no mark selected.");
            Check(SelfTestCards.Tiles(editor).First().IsEnabled, "The picture card's first tile, Copy, must work with a picture open.");
            report.Add("picture menu: tiles only, Delete for the capture in the header, mark Delete dimmed in place, no empty card: PASS");

            // 300 x 400 popup with the family halo, at 100% and 150%.
            var halo = new Thickness(22, 18, 22, 26);
            foreach (double scale in new[] { 1.0, 1.5 })
            {
                var pointer = new Vector(500, 600);
                var places = PointerMenus.Candidates(pointer, new Size(300 * scale, 400 * scale), halo, scale, scale);
                // The family gap: every Killer app's right-click card keeps its corner 5px from the pointer.
                Check(Math.Abs(places[0].X + halo.Left * scale - (pointer.X + 5 * scale)) < .01
                    && Math.Abs(places[0].Y + halo.Top * scale - (pointer.Y + 5 * scale)) < .01, "Below right, the card's corner must sit 5px from the pointer.");
                Check(Math.Abs(places[1].Y + 400 * scale - halo.Bottom * scale - (pointer.Y - 5 * scale)) < .01,
                    "Above, the card's bottom must sit 5px over the pointer, not 30px.");
                Check(Math.Abs(places[2].X + 300 * scale - halo.Right * scale - (pointer.X - 5 * scale)) < .01,
                    "To the left, the card's right edge must sit 5px from the pointer.");
                // Right to left, the reading direction runs the other way, so the card opens below
                // and to the left first, its right edge against the pointer, and right only when left will not fit.
                var mirrored = PointerMenus.Candidates(pointer, new Size(300 * scale, 400 * scale), halo, scale, scale, rightToLeft: true);
                Check(Math.Abs(mirrored[0].X - places[2].X) < .01 && Math.Abs(mirrored[0].Y - places[0].Y) < .01,
                    "Right to left, the first choice must be below and to the left of the pointer.");
                Check(Math.Abs(mirrored[2].X - places[0].X) < .01 && Math.Abs(mirrored[2].Y - places[0].Y) < .01,
                    "Right to left, below and to the right must follow both left-hand choices.");
            }
            report.Add("menu cards open against the pointer in every direction, at 100% and 150%: PASS");
            report.Add("right to left, menu cards open below and to the left of the pointer first: PASS");
            // The tray icon's menu has no element to measure from: it must keep WPF's own pointer
            // placement, not land in the screen's top-left corner.
            Check(!PointerMenus.Takes(new ContextMenu()), "A menu with no target, like the tray menu, must not be taken over.");
            Check(PointerMenus.Takes(new ContextMenu { PlacementTarget = library }), "A menu on an on-screen element must be placed at the pointer.");
            report.Add("the tray menu keeps its own placement at the pointer: PASS");
            // A menu that is opened again (the picture menu, the sidebar's) is placed at the pointer
            // every time, even after WPF resets its placement for the next open.
            var reused = new ContextMenu { PlacementTarget = library };
            reused.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent, reused));
            Check(reused.Placement == System.Windows.Controls.Primitives.PlacementMode.Custom, "A menu must be taken over on its first open.");
            reused.RaiseEvent(new RoutedEventArgs(ContextMenu.ClosedEvent, reused));
            reused.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            reused.HorizontalOffset = -17; reused.VerticalOffset = -13;
            reused.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent, reused));
            Check(reused.Placement == System.Windows.Controls.Primitives.PlacementMode.Custom && reused.HorizontalOffset == 0 && reused.VerticalOffset == 0,
                "A reused menu must be placed at the pointer on its second open too.");
            report.Add("a reused menu is placed at the pointer every time: PASS");
            // The tray menu (the family's CloseToTray, and KillerShot's own tray icon) rises out of
            // the tray: its card's bottom-left corner at the pointer, whatever its height.
            foreach (double height in new[] { 120.0, 400.0 })
            {
                var tray = KillerFamily.Shell.CloseToTray.Candidates(new Point(1500, 1400), new Size(240, height), halo, 1.0);
                Check(Math.Abs(tray[0].Point.X + halo.Left - 1502) < .01 && Math.Abs(tray[0].Point.Y + height - halo.Bottom - 1398) < .01,
                    $"A {height}px tray menu must open with its card's bottom-left at the pointer.");
            }
            report.Add("tray menus open from the pointer upward at any height: PASS");

            // The capture bar is title-bar height: built but never shown, measured, and rendered.
            var monitor = new KillerShot.Capture.MonitorBounds(IntPtr.Zero, new KillerShot.Native.Win32.RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1080 }, true);
            var frozen = new KillerShot.Capture.FrozenDesktop(monitor.Bounds, new byte[1920 * 1080 * 4], [monitor], []);
            var bar = new CaptureBar(new RegionSelector(frozen, showBar: true), monitor);
            var card = (FrameworkElement)bar.Content;
            card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            card.Arrange(new Rect(card.DesiredSize));
            card.UpdateLayout();
            double titleBar = window.TryFindResource("TitleBarHeight") is double t ? t : 29;
            double visible = card.DesiredSize.Height - card.Margin.Top - card.Margin.Bottom;
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(card.ActualWidth + card.Margin.Left + card.Margin.Right),
                (int)Math.Ceiling(card.ActualHeight + card.Margin.Top + card.Margin.Bottom), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            bitmap.Render(card);
            ImageOutput.SavePng(bitmap, Path.Combine(folder, "capture-bar.png"));
            report.Add($"capture_bar_visible_height={visible:F0} title_bar={titleBar:F0}");
            Check(Math.Abs(visible - titleBar) <= 1, "The capture bar must be title-bar height.");
            bar.Close();
            report.Add("capture bar is title-bar height: PASS");

            Anim.Enabled = true;   // off in self-tests, and the sidebar's slide is one of the checks
            var dock = (DockHost)window.FindName("NavigationDock");
            double width = dock.PaneWidth;
            dock.Minimize();
            await Task.Delay(70);
            var track = (ColumnDefinition?)Field(dock, "_paneTrack");
            double midway = track?.ActualWidth ?? -1;
            await Task.Delay(400);
            await Idle();
            Check(midway > 1 && midway < width - 1, $"Minimizing must slide the sidebar, not jump (midway {midway:F0} of {width:F0}).");
            Check(dock.IsMinimized, "The sidebar must end minimized after the slide.");
            dock.Restore();
            await Task.Delay(500);
            await Idle();
            var open = (ColumnDefinition?)Field(dock, "_paneTrack");
            Check(!dock.IsMinimized && open != null && Math.Abs(open.ActualWidth - Math.Max(dock.MinPaneSize, width)) < 2,
                "Restoring must slide the sidebar back to its width.");
            report.Add($"sidebar slides closed and open (midway {midway:F0} of {width:F0} px): PASS");
            // A toggle during a slide reverses it instead of saving a half-slid width, and a second
            // minimize while one is sliding keeps the width the sidebar had (audit BF-002).
            dock.Minimize();
            await Task.Delay(50);
            dock.Toggle();
            await Task.Delay(500);
            await Idle();
            var reversed = (ColumnDefinition?)Field(dock, "_paneTrack");
            Check(!dock.IsMinimized && Math.Abs(dock.PaneWidth - width) < 1 && reversed != null && Math.Abs(reversed.ActualWidth - width) < 2,
                $"A toggle during the minimize slide must bring the sidebar back at {width:F0} px (width {dock.PaneWidth:F0}).");
            dock.Minimize();
            await Task.Delay(40);
            dock.Minimize();
            await Task.Delay(500);
            await Idle();
            Check(dock.IsMinimized && Math.Abs(dock.PaneWidth - width) < 1, $"Two quick minimizes must keep the width {width:F0} (now {dock.PaneWidth:F0}).");
            dock.Restore();
            await Task.Delay(500);
            await Idle();
            var back = (ColumnDefinition?)Field(dock, "_paneTrack");
            Check(back != null && Math.Abs(back.ActualWidth - width) < 2, "The sidebar must reopen at its own width.");
            report.Add("toggling during a slide reverses it and never shrinks the saved width: PASS");
            // The Print Screen switch lives in App Settings (and the tray menu), not in Capture
            // settings or on the About card, so nothing in the main window's markup carries it.
            var printScreen = (CheckBox?)window.FindName("PrintScreenKeyToggle");
            window.ShowAppSettings();
            await Idle();
            var appSettings = (KillerShot.Controls.AppSettingsDialog?)window.TestAppSettingsWindow;
            Check(printScreen == null && appSettings?.PrintScreenKeyBox != null,
                "The Print Screen switch must be in App Settings, not Capture settings or About.");
            appSettings?.Close();
            report.Add("Print Screen switch is in App Settings: PASS");

            // Close to system tray keeps the window: closing the app's editor hides it, Open shows
            // the same window again, and nothing is rebuilt.
            var editorField = typeof(App).GetField("_editor", BindingFlags.Instance | BindingFlags.NonPublic)!;
            editorField.SetValue(App.Instance, window);
            bool closed = false;
            window.Closed += (_, _) => closed = true;
            window.Close();
            await Task.Delay(500);
            Check(!closed && !window.IsVisible, "Closing to the tray must hide the window, not close it.");
            App.Instance.ShowEditor();
            await Idle();
            Check(!closed && window.IsVisible && ReferenceEquals(App.Instance.EditorWindow, window),
                "Open from the tray must show the same window again.");
            report.Add("closing to the tray hides the editor and Open shows the same window: PASS");
            // Reopened during the hide's fade: the window must stay shown, not vanish when the fade
            // ends (audit BF-006).
            window.Close();
            await Task.Delay(40);
            App.Instance.ShowEditor();
            await Task.Delay(500);
            await Idle();
            Check(!closed && window.IsVisible, "Opening the editor during its hide fade must keep it shown.");
            report.Add("reopening during the hide fade keeps the window shown: PASS");
            editorField.SetValue(App.Instance, null);
            exit = 0;
        }
        catch (Exception error) { report.Add(error.ToString()); }
        finally { try { window?.Close(); } catch { } }
        File.WriteAllLines(Path.Combine(folder, "context-menus-report.txt"), report);
        Application.Current.Shutdown(exit);
    }

    /// <summary>Raises the right-click opening event the way WPF does, and reads whether the menu
    /// cancelled itself. Nothing is shown.</summary>
    internal sealed class ContextMenuEventArgsProbe
    {
        public bool Cancelled { get; }

        public ContextMenuEventArgsProbe(FrameworkElement target)
        {
            var args = (ContextMenuEventArgs)Activator.CreateInstance(typeof(ContextMenuEventArgs),
                BindingFlags.Instance | BindingFlags.NonPublic, null, [target, true], null)!;
            args.RoutedEvent = FrameworkElement.ContextMenuOpeningEvent;
            target.RaiseEvent(args);
            Cancelled = args.Handled;
        }
    }

    private static System.Windows.Media.Imaging.BitmapSource BitmapSourceOf(int width, int height)
    {
        var pixels = new byte[width * height * 4];
        for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
        return System.Windows.Media.Imaging.BitmapSource.Create(width, height, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, pixels, width * 4);
    }

    private static bool IsInside(DependencyObject element, DependencyObject container)
    {
        for (var node = element; node != null; node = LogicalTreeHelper.GetParent(node) ?? System.Windows.Media.VisualTreeHelper.GetParent(node))
            if (ReferenceEquals(node, container)) return true;
        return false;
    }

    private static IEnumerable<MenuItem> Visible(ItemsControl menu)
    {
        foreach (var item in menu.Items.OfType<MenuItem>().Where(item => item.Visibility == Visibility.Visible))
        {
            yield return item;
            foreach (var child in Visible(item)) yield return child;
        }
    }

    private static object? Field(object owner, string name)
    {
        for (var type = owner.GetType(); type != null; type = type.BaseType)
            if (type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic) is { } field) return field.GetValue(owner);
        return null;
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static Task Idle() => Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;
}
