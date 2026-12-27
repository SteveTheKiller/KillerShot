using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Text;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShot.Files;
using KillerShot.Services;

namespace KillerShot.Shell;

internal static class SelfTestFilesTabs
{
    internal static bool TryRun(string[] args)
    {
        if (args.Length is < 2 or > 3 || args[0] != "--selftest-files-tabs") return false;
        _ = Run(Path.GetFullPath(args[1]), args.Length == 3 && args[2] == "restore");
        return true;
    }

    private static async Task Run(string folder, bool restore)
    {
        Directory.CreateDirectory(folder);
        int code = 1;
        LibraryView? library = null;
        Window? window = null;
        var report = new StringBuilder();
        int checks = 0;
        void Check(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
            checks++;
            report.AppendLine("PASS: " + message);
        }
        try
        {
            Settings.UseFolder(Path.Combine(folder, "settings"));
            CaptureSettings.OutputFolder = Directory.CreateDirectory(Path.Combine(folder, "first")).FullName;
            FolderCaptures.UseFolder(Path.Combine(folder, "screenshots"));
            FolderCaptures.Enabled = false;
            VideoCaptures.UsePlaybackFolder(Path.Combine(folder, "playback"));
            App.InitializeKit();
            library = new LibraryView();
            window = new Window { Content = library, Width = 1000, Height = 700, Left = -20000, Top = -20000,
                ShowActivated = false, ShowInTaskbar = false };
            window.Show();
            library.SetView("files");
            await library.FilesNavigation;
            var workspace = library.FilesWorkspace;
            // What each tab face and the band paint, for the Trash Polka black-tab and wrong-color reports.
            static string Describe(Brush? brush) => brush switch
            {
                null => "null",
                SolidColorBrush solid => $"Solid {solid.Color}",
                _ => brush.GetType().Name,
            };
            void DumpTabs(string label)
            {
                var strip = (ItemsControl)workspace.FindName("TabStrip");
                var bar = (Border)workspace.FindName("TabBar");
                report.AppendLine($"DUMP {label}: band {Describe(bar.Background)} part {KillerShot.Controls.ThemeMotif.GetPart(bar)}");
                foreach (var face in Descendants<KillerShot.Controls.TabSurfaceBorder>(strip).Where(f => f.Name == "tabBd"))
                {
                    var tab = face.DataContext as FilesTab;
                    var grain = Descendants<Border>(face).FirstOrDefault(b => b.Name == "tabGrain");
                    var local = face.ReadLocalValue(Border.BackgroundProperty);
                    report.AppendLine($"  tab active={tab?.IsActive} retro={tab?.UseRetroTabChrome} bg={Describe(face.Background)}"
                        + $" local={(local == DependencyProperty.UnsetValue ? "unset" : local is System.Windows.Expression ? "resource" : "value")}"
                        + $" menu={Describe(face.MenuBackground)} content={Describe(face.ContentBackground)} part={KillerShot.Controls.ThemeMotif.GetPart(face)}"
                        + $" base={KillerShot.Controls.ThemeMotif.GetBaseBrush(face)} grain={grain?.Opacity:0.##}/{Describe(grain?.Background)}"
                        + $" grainOpacityRes={window!.TryFindResource("GrainOpacity")}");
                }
            }
            void RenderWindow(string name)
            {
                var root = (FrameworkElement)window!.Content;
                var shot = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                shot.Render(root);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(shot));
                using var output = File.Create(Path.Combine(folder, name));
                png.Save(output);
            }
            Check(workspace.FindName("TabStrip") != null, "Files exposes its tab strip");
            Check(workspace.Tabs.All(tab => tab.IsFolder), "the tab strip holds folder tabs only");
            if (restore)
            {
                Check(workspace.Tabs.Count == 2, "restart restores two tabs");
                Check(workspace.Tabs.IndexOf(workspace.ActiveTab) == 1, "restart restores active tab and order");
                var first = workspace.ActiveTab;
                Check(first.View!.Navigation.CurrentFolder == CaptureSettings.OutputFolder, "restart restores active folder");
                Check(first.View.Navigation.FilterText == "item", "restart restores tab filter");
                Check(first.View.CurrentMode == 2 && first.View.ViewState.Density == 3, "restart restores view and density");
                Check(first.View.Navigation.SortIndex == 1 && first.View.Navigation.SortAsc, "restart restores sort");
                Check(first.View.SelectedPaths.Single().EndsWith("item-025.txt"), "restart restores selection");
                Check(first.View.Navigation.CanGoBack, "restart restores navigation history");
                await Idle();
                Check(Descendants<ScrollViewer>(first.View.ResultsList).First().VerticalOffset > 0, "restart restores scrolling");
                await workspace.SelectTab(workspace.Tabs[0]);
                Check(workspace.ActiveView!.Navigation.CurrentFolder == Path.Combine(folder, "second"), "restart lazily restores other folder");
                Check(workspace.ActiveView.Navigation.FilterText == "other" && workspace.ActiveView.CurrentMode == 1,
                    "restart keeps other tab options independent");
                await workspace.CloseTab(workspace.ActiveTab);
                Check(workspace.Tabs.Count == 1 && workspace.ActiveTab == first, "closing active tab selects its neighbor");
                await workspace.CloseTab(first);
                Check(workspace.Tabs.Count == 0 && workspace.ActiveTab == workspace.LibraryTab && workspace.LibraryTab.Source == "all",
                    "closing the last folder tab goes back to the collection page");
                Settings.Set("Files.Tabs", "malformed");
                using var recovery = new FilesWorkspace();
                Check(recovery.Tabs.Count == 0 && recovery.ActiveTab == recovery.LibraryTab, "a malformed session opens the collection page");
            }
            else
            {
                string firstFolder = CaptureSettings.OutputFolder;
                string secondFolder = Directory.CreateDirectory(Path.Combine(folder, "second")).FullName;
                string child = Directory.CreateDirectory(Path.Combine(firstFolder, "child")).FullName;
                for (int i = 0; i < 180; i++) File.WriteAllText(Path.Combine(firstFolder, $"item-{i:000}.txt"), "owned");
                File.WriteAllText(Path.Combine(secondFolder, "other.txt"), "second");
                var first = workspace.ActiveTab;
                var statusBar = (FrameworkElement)first.View!.FindName("StatusBar");
                var commandStatus = (TextBlock)first.View.FindName("CommandStatus");
                await Idle();
                Check(statusBar.Visibility == Visibility.Collapsed, "an idle Files page shows no empty status strip");
                commandStatus.Text = "status";
                await Idle();
                Check(statusBar.Visibility == Visibility.Visible, "a status message brings the strip back");
                commandStatus.Text = "";
                await Idle();
                Check(statusBar.Visibility == Visibility.Collapsed, "the strip leaves with the message");
                FilesView.StatusLinger = TimeSpan.FromMilliseconds(300);
                Check(first.View.ExportCsvTo(Path.Combine(folder, "listing.csv")), "fixture exports the listing");
                await Idle();
                Check(statusBar.Visibility == Visibility.Visible, "a finished command shows its result on the strip");
                await Task.Delay(500);
                await Idle();
                Check(statusBar.Visibility == Visibility.Collapsed, "the result line leaves on its own after a moment");
                Check(!first.View.ExportCsvTo(Path.Combine(folder, "no-such-folder", "listing.csv")), "fixture export fails");
                await Task.Delay(500);
                await Idle();
                Check(statusBar.Visibility == Visibility.Visible, "an error stays on the strip");
                await first.View.NavigateTo(child);
                await Idle();
                Check(statusBar.Visibility == Visibility.Collapsed, "moving to another folder clears the error");
                await first.View.NavigateTo(firstFolder);
                Check(IconCache.IsPhoto(Path.Combine(firstFolder, "clip.mp4"), false) && !IconCache.IsPhoto(Path.Combine(firstFolder, "notes.txt"), false),
                    "videos are drawn as thumbnails, other files as icons");
                string brokenClip = Path.Combine(firstFolder, "broken.mp4");
                File.WriteAllBytes(brokenClip, [0, 1, 2, 3, 4, 5, 6, 7]);
                var brokenArt = await IconCache.ForTileAsync(brokenClip, 96);
                Check(brokenArt.Image != null && !brokenArt.IsThumbnail && brokenArt.Late == null,
                    "a video with no picture draws its flat type icon, never a blank tile or a shadow");
                File.Delete(brokenClip);
                await first.View.NavigateTo(child);
                await first.View.NavigateTo(firstFolder);
                // The rows load their icons on another thread, so a change shows a moment later.
                async Task<bool> Shows(params string?[] icons)
                {
                    for (int i = 0; i < 100; i++)
                    {
                        var shown = Descendants<KillerShot.Controls.PixelImage>(first.View.ResultsList)
                            .Where(image => TileArt.GetPath(image) != null && image.Source != null)
                            .Select(image => KillerShot.Controls.PixelArt.NameOf(image.Source)).Distinct().Order();
                        if (shown.SequenceEqual(icons)) return true;
                        await Task.Delay(20);
                    }
                    return false;
                }
                string? TabIcon() => KillerShot.Controls.PixelArt.NameOf(first.Icon);
                Check(await Shows("folder_icon", "text_document_icon") && TabIcon() == "folder_icon", "the rows and the tab show the Killer icons");
                KillerIcons.Set(false);
                Check(await Shows([null]) && TabIcon() == null && first.Icon != null, "with the Killer icons turned off they show Windows' own at once");
                KillerIcons.Set(true);
                Check(await Shows("folder_icon", "text_document_icon") && TabIcon() == "folder_icon", "turned on again, the Killer icons are back at once");
                first.View.SetView(2);
                first.View.SetDensity(3);
                first.View.SetSort(1, true);
                first.View.SetFilter("item");
                first.View.ResultsList.SelectedItem = first.View.Navigation.Results.Single(entry => entry.FileName == "item-025.txt");
                await Idle();
                first.View.UpdateLayout();
                var scroll = Descendants<ScrollViewer>(first.View.ResultsList).First();
                scroll.ScrollToVerticalOffset(35);
                await Idle();
                double offset = scroll.VerticalOffset;
                Check(offset > 0, "fixture actually scrolls the first tab");
                var second = await workspace.NewTab(secondFolder);
                second.View!.SetView(1);
                second.View.SetFilter("other");
                Check(workspace.Tabs.Count == 2 && workspace.ActiveTab == second && second.View.Navigation.CurrentFolder == secondFolder,
                    "new tab selects its independent folder");
                await workspace.SelectTab(first);
                Check(first.View.Navigation.CurrentFolder == firstFolder && first.View.Navigation.FilterText == "item", "switch retains folder and filter");
                Check(first.View.CurrentMode == 2 && first.View.ViewState.Density == 3, "switch retains independent display options");
                Check(first.View.SelectedPaths.Single().EndsWith("item-025.txt"), "switch retains selection");
                await Idle();
                Check(scroll.VerticalOffset == offset, "switch retains scroll offset");
                Check(first.View.Navigation.CanGoBack, "switch retains history");
                library.SetView("grid");
                library.SetView("files");
                await library.FilesNavigation;
                Check(workspace.ActiveTab == first && first.View.Navigation.CurrentFolder == firstFolder,
                    "library round trip retains active tab and folder");
                Check(first.View.Navigation.FilterText == "item" && first.View.SelectedPaths.Count == 1,
                    "library round trip retains filter and selection");
                Check(workspace.HandleTabKey(Key.Tab, ModifierKeys.Control) && workspace.ActiveTab == second,
                    "Ctrl+Tab selects next tab");
                Check(workspace.HandleTabKey(Key.Tab, ModifierKeys.Control | ModifierKeys.Shift) && workspace.ActiveTab == first,
                    "Ctrl+Shift+Tab selects previous tab");
                workspace.MoveTab(first, 1);
                Check(workspace.Tabs[1] == first && workspace.ActiveTab == first, "reorder retains active tab identity");
                workspace.ConfigureEditor(_ => true, _ => Task.FromResult(true));
                Check(await second.View.Browser.ActivateEntry(second.View.Navigation.Results.Single()), "editor callback reaches an existing inactive tab");
                var temporary = await workspace.NewTab(secondFolder);
                Check(await temporary.View!.Browser.ActivateEntry(temporary.View.Navigation.Results.Single()), "new tabs inherit editor handoff");
                await workspace.CloseTab(temporary);
                await workspace.SelectTab(first);
                Check(workspace.Tabs.Count == 2, "closing temporary tab preserves other tabs");
                var opening = workspace.NewTab(secondFolder);
                var closing = workspace.ActiveTab;
                await workspace.CloseTab(closing);
                await opening;
                await workspace.SelectTab(first);
                Check(workspace.Tabs.Count == 2, "closing a loading tab does not revive it");
                var extraTabs = new List<FilesTab>();
                for (int i = 0; i < 6; i++) extraTabs.Add(await workspace.NewTab(secondFolder));
                await Idle();
                Check(workspace.Tabs.Any(tab => !tab.IsStripVisible) && workspace.ActiveTab.IsStripVisible,
                    "overflow keeps the active tab visible");
                await workspace.SelectTab(first);
                Check(first.IsStripVisible, "selecting a hidden tab moves the visible tab window");
                foreach (var extra in extraTabs) await workspace.CloseTab(extra);
                Check(workspace.Tabs.Count == 2 && workspace.ActiveTab == first, "closing overflow tabs retains the session");
                foreach (var theme in new[] { Theme.Dark, Theme.Light, Theme.SE98 })
                {
                    ThemeManager.Apply(theme);
                    await Idle();
                    window.UpdateLayout();
                    var strip = (ItemsControl)workspace.FindName("TabStrip");
                    Check(Descendants<Button>(strip).Count(button => button.IsVisible) == 2 && Descendants<TextBlock>(strip).Count(label => label.Name == "tabLbl" && label.IsVisible) == 2, $"{theme} renders two tab labels and close buttons");
                    var frame = first.View.FindName("PaneFrame") as Border;
                    var top = first.View.FindName("MenuBars") as FrameworkElement;
                    var bottom = first.View.FindName("StatusBar") as FrameworkElement;
                    Check(frame != null && top != null && bottom != null, $"{theme} exposes the Files page and menu bands");
                    // KillerPDF's tab (#528): 165px at most, the active tab's foot lands on its own page's
                    // edge, the tab before it drops its divider, and the accent line sits on the foot.
                    var faces = Descendants<KillerShot.Controls.TabSurfaceBorder>(strip).Where(face => face.Name == "tabBd" && face.IsVisible).ToList();
                    // 98SE's open tab stands over its neighbors, 2px on each side.
                    double widest = 165.5 + (theme == Theme.SE98 ? 2 * KillerFamily.Windowing.TitleTabs.ClassicOverhang : 0);
                    Check(faces.Count == 2 && faces.All(face => face.ActualWidth <= widest),
                        $"{theme} tabs are at most 165px wide, got {string.Join(" and ", faces.Select(face => face.ActualWidth.ToString("0.#")))}");
                    var activeFace = faces[workspace.Tabs.IndexOf(first)];
                    Check(ReferenceEquals(activeFace.FootEdge, frame) && activeFace.FootShade == workspace.TabFootShade,
                        $"{theme} active tab's foot lands on its page edge under the band shadow");
                    bool retro = theme == Theme.SE98;
                    Check(workspace.Tabs[0].BeforeActive == !retro && !first.BeforeActive, $"{theme} only the tab before the active one drops its divider");
                    var accent = Descendants<Border>(activeFace).Single(line => line.Name == "tabAccentLine");
                    Check(accent.IsVisible == !retro, $"{theme} accent line on the active tab's foot");
                    Check(retro || activeFace.CornerRadius.TopLeft >= 8, $"{theme} active tab has 8px rounded corners");
                    Check(Math.Abs(first.View.ActualWidth - frame!.ActualWidth) < 1,
                        $"{theme} page reaches both pane edges");
                    // A tabbed 98SE page holds its content in 2px of padding inside the raised edge (UpdateRetroPage).
                    double inner = frame.ActualWidth - frame.BorderThickness.Left - frame.BorderThickness.Right
                        - frame.Padding.Left - frame.Padding.Right;
                    Check(Math.Abs(top!.ActualWidth - inner) < 1, $"{theme} top menu band spans the full page width");
                    Check(bottom!.Visibility == Visibility.Collapsed, $"{theme} idle page has no bottom status strip");
                    var bitmap = new RenderTargetBitmap((int)workspace.ActualWidth, (int)workspace.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(workspace);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using (var output = File.Create(Path.Combine(folder, $"tabs-{theme}.png"))) encoder.Save(output);
                    DumpTabs(theme.ToString());
                    // KillerShell's band: see-through, so the window's own chrome shows behind the inactive tabs and
                    // a gradient theme's one gradient runs on unbroken behind the strip.
                    var band = (Border)workspace.FindName("TabBar");
                    Check(band.Background is SolidColorBrush { Color.A: 0 }, $"{theme} tab band is see-through to the window");
                    Check(faces[1 - workspace.Tabs.IndexOf(first)].Background is SolidColorBrush { Color.A: 0 } || retro,
                        $"{theme} inactive tab is see-through to the band");
                }
                var tabBar = (Border)workspace.FindName("TabBar");
                ThemeManager.Apply(Theme.TrashPolka);
                await Idle();
                window.UpdateLayout();
                await Idle();
                Check(KillerShot.Controls.ThemeMotif.GetPart(tabBar) == KillerShot.Controls.MotifPart.None
                      && tabBar.Background is SolidColorBrush { Color.A: 0 },
                    "TrashPolka tab strip stays see-through, so the window's ink shows behind it");
                var inked = new RenderTargetBitmap((int)workspace.ActualWidth, (int)workspace.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                inked.Render(workspace);
                var inkedEncoder = new PngBitmapEncoder();
                inkedEncoder.Frames.Add(BitmapFrame.Create(inked));
                using (var inkedOutput = File.Create(Path.Combine(folder, "tabs-TrashPolka.png"))) inkedEncoder.Save(inkedOutput);
                DumpTabs("TrashPolka");
                // Switch tabs under Trash Polka, so each face goes active and back.
                await workspace.SelectTab(second);
                await Idle();
                await workspace.SelectTab(first);
                await Idle();
                window.UpdateLayout();
                await Idle();
                DumpTabs("TrashPolka after switching");
                RenderWindow("window-TrashPolka-switched.png");
                foreach (var theme in new[] { Theme.Dark, Theme.Light })
                {
                    ThemeManager.Apply(theme);
                    await Idle();
                    window.UpdateLayout();
                    await Idle();
                    DumpTabs(theme + " after Trash Polka");
                    RenderWindow($"window-{theme}-after-TrashPolka.png");
                }
                ThemeManager.Apply(Theme.Dark);
                await Idle();
                Check(tabBar.Background is SolidColorBrush { Color.A: 0 }, "Dark tab strip stays see-through after Trash Polka");
                // The page tucks 1px under the strip on whole device rows and one stroke more off them (KillerUI
                // TabTuck). The app size scales an ancestor, as ScaleHost does; this desktop runs at 100% scaling.
                var pages = (FrameworkElement)workspace.FindName("Pages");
                double stroke = workspace.ActiveTab.View!.PaneFrame.BorderThickness.Top;
                window.UpdateLayout();
                Check(Math.Abs(pages.Margin.Top + 1) < 0.001, $"Dark page tucks 1px under the tabs at 100% (got {-pages.Margin.Top})");
                library.LayoutTransform = new ScaleTransform(1.24, 1.24);
                window.UpdateLayout();
                workspace.RefreshTabTuck();
                window.UpdateLayout();
                Check(Math.Abs(pages.Margin.Top + 1 + stroke) < 0.001,
                    $"Dark page tucks one stroke more at a 124% app size (got {-pages.Margin.Top}, stroke {stroke})");
                library.LayoutTransform = Transform.Identity;
                window.UpdateLayout();
                workspace.RefreshTabTuck();
                window.UpdateLayout();
                Check(Math.Abs(pages.Margin.Top + 1) < 0.001, $"Dark page tucks 1px again back at 100% (got {-pages.Margin.Top})");
                workspace.SaveSession();
            }
            File.WriteAllText(Path.Combine(folder, restore ? "files-tabs-restore-report.txt" : "files-tabs-report.txt"), $"PASS: {checks} assertions.\n{report}");
            code = 0;
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(folder, restore ? "files-tabs-restore-report.txt" : "files-tabs-report.txt"), $"FAIL after {checks}: {error}\n{report}"); }
        finally { library?.FilesWorkspace.Dispose(); window?.Close(); }
        App.Instance.Shutdown(code);
    }
    private static async Task Idle()
    {
        await Task.Delay(100);
        await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }
    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var nested in Descendants<T>(child)) yield return nested;
        }
    }
}
