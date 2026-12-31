using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using KillerFamily.Controls;
using KillerFamily.Layout;
using KillerFamily.Theming;
using KillerShot.Capture;
using KillerShot.Controls;
using KillerShot.Native;
using KillerShot.Scenes;
using KillerShot.Services;
using System.Windows.Media.Imaging;

// The Scenes page in the window: the view itself, its toolbar, its sidebar, its cards and its keys.
// The page is the third thing the content pane can show, beside the library and the open picture.
namespace KillerShot.Shell;

public partial class MainWindow
{
    private bool _scenesShown;
    private ScenesPage? _scenesPage;
    private SceneSidebar? _sceneSidebar;
    private Popup? _newScene;
    private Button? _takePicture, _recordScene, _cameraButton;
    private Slider? _selfTimer;
    private readonly List<(Button Button, int Glyph, string Label, string? Keys, SourceKind? Adds)> _sceneButtons = [];

    private SceneStudio Studio => App.Instance.Studio;

    internal void ShowScenes()
    {
        Editor.CommitText();
        if (_scenesPage == null) BuildScenes();
        if (!_scenesShown)
        {
            _scenesShown = true;
            // The last message was about the picture that is now under this page.
            StatusText.Text = "";
            SyncLibraryVisibility();
        }
        SyncFooterView();
        _scenesPage!.Stage.Focus();
    }

    /// <summary>Back to whatever was under the page. False when it was not showing.</summary>
    private bool LeaveScenes()
    {
        if (!_scenesShown) return false;
        _scenesShown = false;
        SyncLibraryVisibility();
        if (Library.IsVisible) Library.Focus(); else Editor.Focus();
        return true;
    }

    /// <summary>One thing at a time: a drag, then the count before a picture, then the text box, then the selection, then the page.</summary>
    private void EscapeOnScenes()
    {
        if (_scenesPage is not { } page || page.Stage.CancelDrag()) return;
        if (CountingDown) CancelPicture();
        else if (TypingInField()) page.Stage.Focus();
        else if (page.Current != null) page.Select(null);
        else LeaveScenes();
    }

    /// <summary>The open picture's name in the title bar, which is not what the Scenes page shows.</summary>
    private void SyncTitleFile() => TitleFileLabel.Visibility = PlainTitleFileLabel.Visibility =
        !string.IsNullOrEmpty(TitleFileLabel.Text) && !_scenesShown ? Visibility.Visible : Visibility.Collapsed;

    private void BuildScenes()
    {
        _scenesPage = new ScenesPage(Studio, (Style)Library.FindResource("LibSlider")) { SourceMenu = FillSourceMenu };
        _scenesPage.NewRequested += OpenNewScene;
        _scenesPage.ChangeRequested += (source, button) => ChooseTarget(source.Kind, button, ask: true, target =>
        {
            source.Target = target;
            Studio.Edited();
        });
        _scenesPage.ColorRequested += PickSceneColor;
        ScenesHost.Child = _scenesPage;
        var sidebarMenu = ShotCards.Menu();
        AnswerRailKeys(sidebarMenu);
        _sceneSidebar = new SceneSidebar(Studio) { RowMenu = FillSceneMenu, ContextMenu = sidebarMenu };
        _sceneSidebar.ContextMenuOpening += (_, _) => FillScenesSidebarMenu(sidebarMenu);
        _sceneSidebar.NewRequested += OpenNewScene;
        BuildSceneBar();
        ConnectShutter();
        ConnectSceneKeys();

        StateChanged += (_, _) => _scenesPage.Watch();
        ThemeManager.ThemeChanged += RefreshScenes;
        LocaleManager.LocaleChanged += RefreshScenes;
        Closed += (_, _) =>
        {
            ThemeManager.ThemeChanged -= RefreshScenes;
            LocaleManager.LocaleChanged -= RefreshScenes;
            Studio.Changed -= _scenesPage.Rebuild;
            Studio.Changed -= _sceneSidebar.Refresh;
            Studio.Watch(_scenesPage, false);
        };
    }

    /// <summary>The wallpaper follows the accent, and the text its language's typeface.</summary>
    private void RefreshScenes()
    {
        if (_scenesPage == null || _sceneSidebar == null) return;
        _scenesPage.SyncTheme();
        Studio.Refresh();
        _scenesPage.Rebuild();
        _sceneSidebar.RefreshPictures();
    }

    /// <summary>Everything in the window's frame that is different on the Scenes page. Part of
    /// SyncLibraryVisibility, so it runs whenever the view changes.</summary>
    private void SyncSceneChrome()
    {
        var page = _scenesShown ? Visibility.Visible : Visibility.Collapsed;
        var rest = _scenesShown ? Visibility.Collapsed : Visibility.Visible;
        if (!_scenesShown) EndUnseenCount();
        ScenesHost.Visibility = SceneBar.Visibility = page;
        CollectionCountText.Visibility = rest;
        LeftBar.Visibility = RightBar.Visibility = ToolbarCollectionHost.Visibility = rest;
        if (_scenesShown) MoreBtn.Visibility = Visibility.Collapsed;
        SyncSideSwitch();
        SyncTitleFile();
        RefreshFooter();
        UIElement? pane = _scenesShown ? _sceneSidebar : _navigationStrip;
        if (pane != null && !ReferenceEquals(NavigationDock.Pane, pane)) NavigationDock.Pane = pane;
        QueueToolbarReflow();
    }

    // ---- toolbar ----

    private void BuildSceneBar()
    {
        Button Item(int glyph, string label, string? keys, SourceKind? adds, RoutedEventHandler click)
        {
            var button = new Button();
            button.SetResourceReference(StyleProperty, "ToolbarButton");
            button.Click += (s, e) => click(s!, e);
            SceneBar.Children.Add(button);
            _sceneButtons.Add((button, glyph, label, keys, adds));
            return button;
        }
        Item(0xE72B, "Str_Btn_Back", ShortcutFor(BackBtn), null, (_, _) => HistoryStep(-1));
        Item(0xE722, "Str_Btn_Capture", ShortcutFor(CaptureBtn), null, CaptureBtn_Click);
        SceneBar.Children.Add(MakeToolbarSeparator());
        foreach (var (kind, label) in new[]
        {
            (SourceKind.Screen, "Str_Scene_Screen"), (SourceKind.Window, "Str_Mode_Window"), (SourceKind.Region, "Str_Mode_Region"),
            (SourceKind.Webcam, "Str_Scene_Webcam"), (SourceKind.Picture, "Str_Scene_Picture"), (SourceKind.Text, "Str_Tool_Text"),
        })
        {
            Button? button = null;
            button = Item(SceneArt.GlyphOf(kind), label, null, kind, (_, _) => AddSource(kind, SceneAnchor(button!)));
        }
        var plate = _scenesPage!.Plate;
        _takePicture = plate.Release;
        _takePicture.Click += (_, _) => TakePicture();
        _selfTimer = plate.Timer;
        plate.TimerSet += seconds =>
        {
            CaptureSettings.SceneDelaySeconds = seconds;
            SyncSceneActions();
        };
        plate.Busy = () => Recording;
        _recordScene = new Button { Padding = new Thickness(10, 4, 10, 4) };
        _recordScene.SetResourceReference(StyleProperty, "SurfaceButton");
        _recordScene.Click += (_, _) => RecordScene();
        SceneActions.Children.Add(_recordScene);
        _cameraButton = new Button { Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(6, 0, 0, 0) };
        _cameraButton.SetResourceReference(StyleProperty, "PrimaryButton");
        _cameraButton.Click += (_, _) => ToggleCamera();
        SceneActions.Children.Add(_cameraButton);
        Camera.StateChanged += CameraChanged;
        Closed += (_, _) => Camera.StateChanged -= CameraChanged;
        CameraChanged();
        void Sync() { if (_scenesShown) ApplySceneBar(); }
        void VideoChanged() => Dispatcher.BeginInvoke(Sync);
        Studio.Changed += Sync;
        if (App.Instance.Video is { } video)
        {
            video.StateChanged += VideoChanged;
            Closed += (_, _) => video.StateChanged -= VideoChanged;
        }
        Closed += (_, _) => Studio.Changed -= Sync;
        ApplySceneBar();
    }

    // ---- recording the scene ----

    private static bool Recording => App.Instance.Video?.IsRecording == true;

    /// <summary>Starts a video of the scene, or stops whatever is being recorded.</summary>
    private void RecordScene()
    {
        if (App.Instance.Video is not { } video) return;
        if (video.IsRecording) { video.Toggle(); return; }
        if (Studio.Set.Current == null) return;
        Win32.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(this).Handle, out var window);
        _ = video.StartSceneAsync(Studio, window);
    }

    // ---- the scene as a camera ----

    private static SceneCamera Camera => App.Instance.Camera;

    /// <summary>Starts the camera, installing it first when it never was, or stops it.</summary>
    private void ToggleCamera()
    {
        if (Camera.State != CameraState.Off) { Camera.Stop(); return; }
        if (Studio.Set.Current == null) return;
        StatusText.Text = "";
        if (App.OfferCamera(this, out bool failed)) Camera.Start();
        else if (failed) StatusText.Text = Loc("Str_Scene_CameraFailed");
    }

    private void CameraChanged()
    {
        if (_sceneSidebar != null) _sceneSidebar.OnCamera = Camera.State == CameraState.On;
        if (!_scenesShown) return;
        if (Camera.State == CameraState.Off && Camera.Problem is { } problem) StatusText.Text = Loc("Str_Scene_CameraFailed") + " " + problem.Message;
        RefreshFooter();
        ApplySceneBar();
    }

    private string CameraLabel => Loc(Camera.State == CameraState.Off ? "Str_Scene_StartCamera" : "Str_Scene_StopCamera");

    /// <summary>What the picture, record and camera buttons say, and whether there is anything to show.</summary>
    private void SyncSceneActions(bool text = true)
    {
        if (_takePicture == null || _selfTimer == null || _recordScene == null || _cameraButton == null) return;
        void Say(Button button, int? glyph, string name, string keys, bool enabled, ButtonArt? drawn = null)
        {
            if (glyph is { } icon) button.Content = BuildToolbarContent(IconSize.Small, text ? LabelMode.Beside : LabelMode.None, icon, name, drawn);
            button.ToolTip = ShortcutHints.WithHint(name, keys);
            AutomationProperties.SetName(button, name);
            button.IsEnabled = enabled;
        }
        bool any = Studio.Set.Current != null;
        Say(_takePicture, null, PictureLabel, PictureKeys, CountingDown || any);
        var plate = _scenesPage!.Plate;
        plate.Sync(CaptureSettings.SceneDelaySeconds, CountingDown || any);
        plate.Dial.ToolTip = ShortcutHints.WithHint(Loc("Str_Scene_Timer"), null);
        AutomationProperties.SetName(_selfTimer, Loc("Str_Scene_Timer") + ", " + TimerText(CaptureSettings.SceneDelaySeconds));
        Say(_recordScene, Recording ? 0xE71A : 0xE7C8, Loc(Recording ? "Str_Tray_StopRecording" : "Str_Scene_Record"), "Ctrl+R", Recording || any,
            Recording ? null : RecordRing);
        Say(_cameraButton, 0xE714, CameraLabel, "Ctrl+K", Camera.State is CameraState.On or CameraState.Starting || (Camera.State == CameraState.Off && any));
    }

    /// <summary>The user's icon size and text choice. With no text chosen the sources still get
    /// theirs while there is room, because six icons alone do not say that they add something.</summary>
    private void ApplySceneBar()
    {
        if (_sceneButtons.Count == 0) return;
        // A hidden toolbar leaves these two under the picture, where they can still be seen.
        var place = _toolbarHidden ? _scenesPage!.Actions : SceneActions;
        if (_recordScene!.Parent is Panel from && from != place)
        {
            from.Children.Clear();
            place.Children.Add(_recordScene);
            place.Children.Add(_cameraButton!);
            _scenesPage!.Actions.Margin = new Thickness(0, _toolbarHidden ? 14 : 0, 0, 0);
        }
        if (_toolbarHidden) { SyncSceneActions(); return; }
        void Lay(LabelMode adds)
        {
            foreach (var (button, glyph, label, keys, kind) in _sceneButtons)
            {
                var mode = kind == null ? _labelMode : adds;
                button.Content = BuildToolbarContent(_iconSize, mode, glyph, Loc(label));
                SizeToolbarButton(button, _iconSize, mode);
                string name = kind == null ? Loc(label) : string.Format(Loc("Str_Scene_Add"), Loc(label));
                button.ToolTip = ShortcutHints.WithHint(name, keys);
            }
        }
        Lay(_labelMode == LabelMode.None ? LabelMode.Beside : _labelMode);
        double room = AvailableToolbarWidth();
        if (room <= 0) return;
        // The grid can be wider than the window at a larger app scale, so the right end is measured.
        SceneActions.Margin = new Thickness(8, 0, Math.Max(0, ToolbarGrid.ActualWidth - room), 0);
        bool Fits()
        {
            // A panel asked for the same room again answers from memory, whatever has changed inside its buttons.
            ForgetSize(SceneBar);
            ForgetSize(SceneActions);
            var any = new Size(double.PositiveInfinity, double.PositiveInfinity);
            SceneBar.Measure(any);
            SceneActions.Measure(any);
            return SceneBar.DesiredSize.Width + SceneActions.DesiredSize.Width - SceneActions.Margin.Right <= room;
        }
        SyncSceneActions();
        if (!Fits()) SyncSceneActions(text: false);
        if (!Fits()) Lay(LabelMode.None);
    }

    /// <summary>Has a part and everything in it measured anew.</summary>
    private static void ForgetSize(DependencyObject part)
    {
        (part as UIElement)?.InvalidateMeasure();
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(part); i++) ForgetSize(VisualTreeHelper.GetChild(part, i));
    }

    private FrameworkElement SceneAnchor(Button button) => button.IsVisible ? button : ToolbarOverflowButton;

    /// <summary>With the toolbar hidden, the title bar's menu has the page's actions.</summary>
    private IEnumerable<CardTile> SceneTiles()
    {
        foreach (var (button, glyph, label, keys, _) in _sceneButtons)
            yield return new CardTile(ToolbarGlyph(glyph), Loc(label), keys, () => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input,
                new Action(() => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button)))));
        if (Studio.Set.Current != null)
            yield return new CardTile(ToolbarGlyph(PictureGlyph), PictureLabel, CountingDown ? "Esc" : "Ctrl+T", TakePicture) { Id = "take" };
        if (Recording || Studio.Set.Current != null)
            yield return new CardTile(ToolbarGlyph(Recording ? 0xE71A : 0xE7C8), Loc(Recording ? "Str_Tray_StopRecording" : "Str_Scene_Record"), "Ctrl+R", RecordScene)
                { Drawing = Recording ? KillerFamily.Controls.IconDrawing.None : KillerFamily.Controls.IconDrawing.RecordDot };
        if (Camera.State != CameraState.Off || Studio.Set.Current != null)
            yield return new CardTile(ToolbarGlyph(0xE714), CameraLabel, "Ctrl+K", ToggleCamera);
    }

    // ---- adding and changing sources ----

    private void AddSource(SourceKind kind, FrameworkElement anchor) => ChooseTarget(kind, anchor, ask: false, target =>
    {
        if (Studio.Set.Current == null) Studio.Set.Add(new Scene { Name = Studio.Set.NameFor(ScenesPage.KindName(kind)) });
        var scene = Studio.Set.Current!;
        var source = new SceneSource { Kind = kind, Target = target, Place = SceneLayouts.PlaceFor(kind, scene) };
        if (kind == SourceKind.Text) source.Text = Loc("Str_Tool_Text");
        scene.Sources.Add(source);
        Studio.Edited();
        _scenesPage!.Select(source.Id);
        if (kind == SourceKind.Text) _scenesPage.FocusText(); else _scenesPage.Stage.Focus();
    });

    /// <summary>Finds out what a source should show. Without <paramref name="ask"/> there is no
    /// question when there is only one answer.</summary>
    private async void ChooseTarget(SourceKind kind, FrameworkElement anchor, bool ask, Action<string> picked)
    {
        try
        {
            switch (kind)
            {
                case SourceKind.Text:
                    picked("");
                    break;
                case SourceKind.Screen:
                    var monitors = FrozenDesktop.EnumerateMonitors();
                    if (monitors.Count == 1 && !ask) { picked(""); break; }
                    OpenTargets(kind, anchor, monitors.Select((m, i) => ($"{Loc("Str_Scene_Screen")} {i + 1}", Services.NumberText.Size(m.Bounds.Width, m.Bounds.Height), ScreenFeed.NameOf(m))), picked);
                    break;
                case SourceKind.Window:
#if !WINDOWS
                    // Wayland shows no other program's windows: the desktop's own dialog picks one when the source starts.
                    if (WindowFeed.PickedByDesktop) { picked(WindowFeed.PortalTarget()); break; }
#endif
                    // KillerShot's own window would show this very picture inside itself.
                    var windows = WindowFeed.OpenWindows().Where(w => w.ProcessId != Environment.ProcessId && w.Title.Length > 0).ToList();
                    if (windows.Count == 0) { StatusText.Text = Loc("Str_Scene_NoWindows"); break; }
                    OpenTargets(kind, anchor, windows.Select(w => (w.Title, w.Process, w.ToString())), picked);
                    break;
                case SourceKind.Webcam:
                    var webcams = await Task.Run(WebcamFeed.Available);
                    if (webcams.Count == 0) { StatusText.Text = Loc("Str_Scene_NoWebcam"); break; }
                    if (webcams.Count == 1 && !ask) { picked(""); break; }
                    OpenTargets(kind, anchor, webcams.Select(w => (w.Name, "", w.Target)), picked);
                    break;
                case SourceKind.Region:
                    if (App.Instance.Capture is { } capture && await capture.PickRegionAsync() is { } region) picked(ScreenFeed.RegionTarget(region));
                    break;
                case SourceKind.Picture:
                    var dialog = new FileDialog(FileDialogMode.Open)
                    {
                        Title = Loc("Str_Scene_PickPicture"), Filter = Loc("Str_Dlg_OpenFilter"),
                        InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                    };
                    if (dialog.ShowDialog(this) == true) picked(dialog.FileName);
                    break;
            }
        }
        catch (Exception error) { StatusText.Text = error.Message; }
    }

    private static void OpenTargets(SourceKind kind, FrameworkElement anchor, IEnumerable<(string Name, string Detail, string Target)> targets, Action<string> picked)
    {
        var menu = TargetMenu(kind, targets, picked);
        menu.PlacementTarget = anchor;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
        Anim.FadeIn(menu);
    }

    internal static ContextMenu TargetMenu(SourceKind kind, IEnumerable<(string Name, string Detail, string Target)> targets, Action<string> picked)
    {
        var menu = new ContextMenu();
        foreach (var (name, detail, target) in targets)
        {
            // A text block, because an underscore in a window's title is not an access key.
            var lines = new StackPanel { Margin = new Thickness(10, 2, 0, 2), Children = { new TextBlock { Text = name, MaxWidth = 380, TextTrimming = TextTrimming.CharacterEllipsis } } };
            if (detail.Length > 0) lines.Children.Add(new TextBlock { Text = detail, FontSize = 11, Opacity = .75 });
            var item = new MenuItem { Header = lines, Icon = new TextBlock { Text = ((char)SceneArt.GlyphOf(kind)).ToString(), FontSize = 16 } };
            AutomationProperties.SetName(item, detail.Length > 0 ? name + ", " + detail : name);
            item.Click += (_, _) => picked(target);
            menu.Items.Add(item);
        }
        return menu;
    }

    private void PickSceneColor(string was, Action<string> set)
    {
        static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        var picker = new ColorPickerDialog(this, SceneArt.ColorOf(was));
        picker.ColorChanged += color => { set(Hex(color)); Studio.Moved(); };
        picker.ShowDialog();
        set(picker.Accepted ? Hex(picker.SelectedColor) : was);
        Studio.Edited();
    }

    private bool _dropNewScene;

    /// <summary>Shows where a picture dragged over the window would go. Over the list of scenes, and
    /// over the page's New scene half, it gets a scene of its own.</summary>
    private void ShowSceneDrop(DragEventArgs e)
    {
        if (!_scenesShown || _scenesPage == null || _sceneSidebar == null) return;
        if (e.Effects == DragDropEffects.None) { _scenesPage.HideDrop(); return; }
        var side = e.GetPosition(_sceneSidebar);
        bool overList = _sceneSidebar.IsVisible && new Rect(_sceneSidebar.RenderSize).Contains(side);
        _dropNewScene = _scenesPage.ShowDrop(overList ? null : e.GetPosition(_scenesPage));
    }

    /// <summary>Pictures dropped on the page go on top of the scene, or each get a new one.</summary>
    private bool DropOnScene(IEnumerable<string> files)
    {
        SceneSource? last = null;
        foreach (string file in files) last = Studio.Set.AddPicture(file, _dropNewScene);
        Studio.Edited();
        if (last != null) _scenesPage!.Select(last.Id);
        return true;
    }

    /// <summary>A picture dragged out of a browser has no file, and a scene needs one that stays.</summary>
    private bool DropOnScene(BitmapSource picture)
    {
        string folder = System.IO.Path.Combine(KillerShot.Settings.Folder, "Scene pictures");
        System.IO.Directory.CreateDirectory(folder);
        string file = System.IO.Path.Combine(folder, $"{Loc("Str_Scene_Picture")} {DateTime.Now:yyyy-MM-dd HH.mm.ss.fff}.png");
        ImageOutput.SavePng(picture, file);
        return DropOnScene([file]);
    }

    // ---- the New scene card ----

    private static readonly (SceneLayout Layout, string Name)[] SceneLayoutNames =
    [
        (SceneLayout.ScreenAndWebcam, "Str_Scene_LayoutBoth"), (SceneLayout.WebcamOnly, "Str_Scene_LayoutWebcam"), (SceneLayout.SideBySide, "Str_Scene_LayoutSide"),
        (SceneLayout.ScreenOnly, "Str_Scene_LayoutScreen"), (SceneLayout.Card, "Str_Scene_LayoutCard"), (SceneLayout.Empty, "Str_Scene_LayoutEmpty"),
    ];

    private Scene CreateScene(SceneLayout layout, string name)
    {
        var scene = SceneLayouts.Create(layout, name);
        if (layout == SceneLayout.Card)
        {
            var lines = scene.Sources.Where(s => s.Kind == SourceKind.Text).ToList();
            lines[0].Text = Loc("Str_Scene_LayoutCard");
            lines[1].Text = Loc("Str_Scene_CardLine");
            lines[1].Face = TextFace.Plain;
        }
        return scene;
    }

    private void OpenNewScene()
    {
        if (_newScene == null)
        {
            _newScene = new Popup { AllowsTransparency = true, StaysOpen = false };
            _newScene.Opened += (_, _) => { if (_newScene.Child is { } card) Anim.FadeIn(card); };
            _newScene.Closed += (_, _) => _newScene.Child = null;
        }
        _newScene.Child = BuildNewSceneCard();
        FlyoutPlacement.AttachInsidePane(_newScene, _sceneSidebar!.NewButton.IsVisible ? _sceneSidebar.NewButton : ContentPane);
        _newScene.IsOpen = true;
    }

    private Border BuildNewSceneCard()
    {
        var heading = new TextBlock { FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 32, 10), Text = Loc("Str_Scene_New") };
        heading.SetResourceReference(TextBlock.FontFamilyProperty, "HeadingFont");
        HeadingAccent.SetEnabled(heading, true);
        var close = new Button { Content = "✕", Width = 28, Height = 26, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -6, -8, 0), ToolTip = Loc("Str_Sys_Close") };
        close.SetResourceReference(StyleProperty, "OverlayCloseButton");
        close.Click += (_, _) => _newScene!.IsOpen = false;
        var detail = new TextBlock { Text = Loc("Str_Scene_NewDetail"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
        detail.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");

        var tiles = new UniformGrid { Columns = 3, Margin = new Thickness(-6, 0, -6, -6) };
        KeyboardNavigation.SetDirectionalNavigation(tiles, KeyboardNavigationMode.Contained);
        foreach (var (layout, name) in SceneLayoutNames)
        {
            var sample = CreateScene(layout, Loc(name));
            sample.Id = "layout:" + layout;
            foreach (var source in sample.Sources) source.Id = sample.Id + sample.Sources.IndexOf(source);
            var picture = new Image { Source = Studio.ThumbOf(sample), Width = 190, FlowDirection = FlowDirection.LeftToRight };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
            var frame = new Border { Child = picture, BorderThickness = new Thickness(1) };
            frame.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
            var tile = new Button
            {
                Padding = new Thickness(6),
                Content = new StackPanel { Children = { frame, new TextBlock { Text = Loc(name), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) } } },
            };
            tile.SetResourceReference(StyleProperty, "ToolbarButton");
            AutomationProperties.SetName(tile, Loc(name));
            tile.Click += (_, _) =>
            {
                _newScene!.IsOpen = false;
                var scene = CreateScene(layout, Studio.Set.NameFor(Loc(layout == SceneLayout.Empty ? "Str_Scene_New" : name)));
                Studio.Set.Add(scene);
                Studio.Edited();
                _scenesPage!.Select(scene.Sources.LastOrDefault()?.Id);
                _scenesPage.Stage.Focus();
            };
            tiles.Children.Add(tile);
        }

        var body = new StackPanel { Margin = new Thickness(16, 14, 16, 14), Children = { heading, detail, tiles } };
        body.SetResourceReference(TextElement.FontFamilyProperty, "UiFont");
        body.SetResourceReference(TextElement.ForegroundProperty, "TextBrush");
        var grain = new Border();
        grain.SetResourceReference(StyleProperty, "FlyoutGrain");
        close.Margin = new Thickness(0, 8, 8, 0);
        var card = new Border { Child = new Grid { Children = { grain, body, close } } };
        card.SetResourceReference(StyleProperty, "FlyoutCard");
        card.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            _newScene!.IsOpen = false;
            e.Handled = true;
        };
        card.Loaded += (_, _) => (tiles.Children[0] as Button)?.Focus();
        return card;
    }

    // ---- cards ----

    private void FillSceneMenu(Scene scene, ContextMenu menu)
    {
        ShotCards.Prepare(menu);
        menu.Items.Add(ShotCards.Header(menu, scene.Name, deleteName: Loc("Str_Lib_Delete"), delete: () => DeleteScene(scene)));
        int at = Studio.Set.Scenes.IndexOf(scene);
        menu.Items.Add(ShotCards.Grid(menu,
        [
            new CardTile("", Loc("Str_Lib_Rename"), null, () => RenameScene(scene)),
            new CardTile("", Loc("Str_Card_DuplicateShort"), null, () =>
            {
                Studio.Set.Add(scene.Duplicate(Studio.Set.NameFor(scene.Name)));
                Studio.Edited();
            }),
            new CardTile("", Loc("Str_CustomizeToolbar_MoveUp"), null, () => MoveScene(scene, at - 1), false, at > 0) { Glyph = "\uE74A" },
            new CardTile("", Loc("Str_CustomizeToolbar_MoveDown"), null, () => MoveScene(scene, at + 1), false, at < Studio.Set.Scenes.Count - 1) { Glyph = "\uE74B" },
        ]));
    }

    private void MoveScene(Scene scene, int to)
    {
        Studio.Set.Move(scene.Id, to);
        Studio.Edited();
    }

    private void RenameScene(Scene scene)
    {
        var dialog = new PromptDialog(Loc("Str_Scene_RenameTitle"), "", Loc("Str_Lib_Rename"), scene.Name) { Owner = this };
        if (dialog.ShowDialog() != true || dialog.Text.Trim() is not { Length: > 0 } name) return;
        scene.Name = name;
        Studio.Edited();
    }

    private void DeleteScene(Scene scene)
    {
        var dialog = new ConfirmDialog(string.Format(Loc("Str_Scene_DeleteTitle"), scene.Name), "", Loc("Str_Lib_Delete")) { Owner = this };
        dialog.DefaultToCancel();   // a scene can't be brought back
        dialog.ShowDialog();
        if (!dialog.Confirmed) return;
        Studio.Set.Remove(scene.Id);
        Studio.Edited();
    }

    private void FillSourceMenu(SceneSource source, ContextMenu menu)
    {
        ShotCards.Prepare(menu);
        menu.Items.Add(ShotCards.Header(menu, ScenesPage.KindName(source.Kind), deleteName: Loc("Str_Lib_Delete"), deleteKeys: "Del", delete: () => DeleteSource(source)));
        int at = Studio.Set.Current?.Sources.IndexOf(source) ?? -1, last = (Studio.Set.Current?.Sources.Count ?? 0) - 1;
        menu.Items.Add(ShotCards.Grid(menu,
        [
            new CardTile("", Loc("Str_KS_BringForward"), "Ctrl+]", () => ReorderSource(source, +1), false, at < last) { Icon = "chevron-up" },
            new CardTile("", Loc("Str_KS_SendBackward"), "Ctrl+[", () => ReorderSource(source, -1), false, at > 0) { Icon = "chevron-down" },
            new CardTile("", Loc("Str_Card_DuplicateShort"), "Ctrl+D", () => DuplicateSource(source)),
            new CardTile(source.Visible ? "" : "", Loc(source.Visible ? "Str_Scene_Hide" : "Str_Scene_Show"), null, () => _scenesPage!.ToggleVisible(source))
                { Drawing = source.Visible ? KillerFamily.Controls.IconDrawing.EyeOff : KillerFamily.Controls.IconDrawing.None },
            new CardTile("", Loc("Str_Scene_FillPicture"), null, () => { source.Place = SceneRect.Full; Studio.Edited(); }, false, source.Place != SceneRect.Full),
        ]));
    }

    private void DeleteSource(SceneSource source)
    {
        if (Studio.Set.Current?.Sources.Remove(source) == true) Studio.Edited();
    }

    private void DuplicateSource(SceneSource source)
    {
        if (Studio.Set.Current is not { } scene) return;
        var copy = source.Duplicate();
        copy.Place = StageDrag.Move(source.Place, 0.03, 0.03, snap: false);
        scene.Sources.Insert(scene.Sources.IndexOf(source) + 1, copy);
        Studio.Edited();
        _scenesPage!.Select(copy.Id);
    }

    private void ReorderSource(SceneSource source, int by)
    {
        if (Studio.Set.Current is not { } scene) return;
        int at = scene.Sources.IndexOf(source), to = at + by;
        if (at < 0 || to < 0 || to >= scene.Sources.Count) return;
        scene.Sources.RemoveAt(at);
        scene.Sources.Insert(to, source);
        Studio.Edited();
    }

    /// <summary>The sidebar's own card on the Scenes page: which side it is on, and whether its rail hides.</summary>
    private void FillScenesSidebarMenu(ContextMenu menu)
    {
        ShotCards.Prepare(menu);
        menu.Items.Add(ShotCards.Header(menu, Loc("Str_Sidebar_Title")));
        menu.Items.Add(ShotCards.Grid(menu, SidebarSideTiles(menu), RailSizes.Tiles(Loc)));
    }

    // ---- keys ----

    /// <summary>The page's own keys. The editor's are held off while the page shows, because the
    /// picture they would change is hidden.</summary>
    private bool HandleSceneKey(Key key, bool ctrl, bool alt, bool shift)
    {
        if (TypingInField() || _scenesPage is not { } page) return false;
        // Ctrl+Alt with the number is what it was before 2.0.2, and it still works.
        int index = key is >= Key.D1 and <= Key.D9 ? key - Key.D1 : key is >= Key.NumPad1 and <= Key.NumPad9 && !ctrl && !alt ? key - Key.NumPad1 : -1;
        if (index >= 0 && !shift && (ctrl && alt || !ctrl && !alt && NumbersAreFree))
        {
            if (index < Studio.Set.Scenes.Count) Studio.SwitchTo(Studio.Set.Scenes[index].Id);
            return true;
        }
        if (alt || page.Current is not { } source || !page.OwnsKeys) return false;
        if (!ctrl && key is Key.Delete or Key.Back) { DeleteSource(source); return true; }
        if (ctrl && !shift && key == Key.D) { DuplicateSource(source); return true; }
        if (ctrl && key == Key.OemCloseBrackets) { ReorderSource(source, +1); return true; }
        if (ctrl && key == Key.OemOpenBrackets) { ReorderSource(source, -1); return true; }
        if (!page.Stage.IsKeyboardFocused) return false;
        int x = key == Key.Left ? -1 : key == Key.Right ? 1 : 0, y = key == Key.Up ? -1 : key == Key.Down ? 1 : 0;
        if (x == 0 && y == 0) return false;
        double dx = (shift ? 10.0 : 1.0) * x / SceneStudio.Width, dy = (shift ? 10.0 : 1.0) * y / SceneStudio.Height;
        source.Place = ctrl ? StageDrag.Resize(source.Place, x == 0 ? 0 : 1, y == 0 ? 0 : 1, dx, dy, keepShape: false, snap: false)
            : StageDrag.Move(source.Place, dx, dy, snap: false);
        page.Stage.InvalidateVisual();
        Studio.Moved();
        return true;
    }

    /// <summary>The Ctrl keys that still mean something on the Scenes page: captures, recordings,
    /// opening a picture and the settings.</summary>
    private static bool SceneAllows(Key key, bool shift) => key switch
    {
        Key.N or Key.O or Key.K or Key.T => !shift,
        Key.P or Key.X or Key.D => shift,
        Key.V => shift && !TypingInField(),
        Key.Q or Key.OemComma or Key.L or Key.R => true,
        _ => false,
    };
}
