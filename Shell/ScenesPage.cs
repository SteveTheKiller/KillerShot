using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KillerFamily.Theming;
using KillerShot.Capture;
using KillerShot.Controls;
using KillerShot.Scenes;
using KillerShot.Services;
using System.Windows.Media.Effects;

namespace KillerShot.Shell;

/// <summary>The Scenes page: the live picture, with the sources of the scene and their settings
/// beside it. The scenes themselves belong to the SceneStudio, which outlives the page.</summary>
internal sealed class ScenesPage : Grid
{
    private const double PanelWidth = 278, FieldWidth = 134;

    private readonly SceneStudio _studio;
    private readonly Style _sliderStyle;
    private readonly SceneStage _stage = new();
    private readonly DropShadowEffect _shadow = new() { Color = Colors.Black, BlurRadius = 12, ShadowDepth = 0 };
    private readonly StackPanel _empty = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _emptyText = new() { TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 360 };
    private readonly Button _emptyNew;
    // The count before a picture: white on dark over any scene, and in a corner, clear of whoever is in the middle of it.
    private readonly Border _count = new()
    {
        Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x14, 0x16, 0x19)), IsHitTestVisible = false, Visibility = Visibility.Collapsed,
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
    };
    private readonly TextBlock _number = new() { Foreground = Brushes.White, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _blink = new() { Background = Brushes.Black, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    private readonly ListBox _rows = new() { BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0) };
    private readonly StackPanel _settings = new();
    private readonly Border _side = new() { BorderThickness = new Thickness(1, 0, 0, 0) };
    private readonly Border _list = new();
    // Never hit by the mouse, so showing it does not change what a drag is over.
    private readonly Grid _drop = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed, Margin = new Thickness(18) };
    private readonly (Border Card, StackPanel Inside, TextBlock Text) _dropAdd, _dropNew;
    private readonly DispatcherTimer _poll;
    private Action? _showExposure;
    private readonly List<(SceneSource Source, TextBlock Name, TextBlock Detail)> _lines = [];
    private static IReadOnlyList<Webcam> _webcams = [];
    private string? _selected;
    private string _messages = "";
    private bool _syncing;
    private TextBox? _textBox;

    internal event Action? NewRequested;
    /// <summary>The user wants this source to show another monitor, window, webcam or picture.</summary>
    internal event Action<SceneSource, Button>? ChangeRequested;
    /// <summary>The user wants another color: the one it is now, and what to do with each one tried.</summary>
    internal event Action<string, Action<string>>? ColorRequested;
    /// <summary>The shutter release and the self timer, at the foot of the panel.</summary>
    internal ShutterPlate Plate { get; }
    /// <summary>Under the picture. The window puts the record and camera buttons here while its toolbar is hidden.</summary>
    internal StackPanel Actions { get; } = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
    internal Action<SceneSource, ContextMenu>? SourceMenu { get; set; }

    internal ScenesPage(SceneStudio studio, Style sliderStyle)
    {
        _studio = studio;
        _sliderStyle = sliderStyle;
        ColumnDefinitions.Add(new ColumnDefinition());
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(PanelWidth) });

        // ---- the stage ----
        // On a border of its own: a shadow on the picture would be drawn again for every frame.
        var shadow = new Border { Background = Brushes.Black, Effect = _shadow };
        var picture = new Image { Source = studio.Picture, Stretch = Stretch.Fill, FlowDirection = FlowDirection.LeftToRight };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
#if !WINDOWS
        // Avalonia draws a written bitmap again only when its image is invalidated.
        Action redraw = picture.InvalidateVisual;
        picture.Loaded += (_, _) => studio.PictureShown += redraw;
        picture.Unloaded += (_, _) => studio.PictureShown -= redraw;
#endif
        _stage.SetResourceReference(AutomationProperties.NameProperty, "Str_Scene_Stage");
        _stage.MessageOf = MessageOf;
        _stage.Selected += Select;
        _stage.Moved += studio.Moved;
        _stage.Activated += source => { if (source.Kind == SourceKind.Text) { _textBox?.Focus(); _textBox?.SelectAll(); } };
        _stage.ContextMenu = ShotCards.Menu();
        _stage.ContextMenuOpening += (_, e) =>
        {
            if (Current is { } source) SourceMenu?.Invoke(source, _stage.ContextMenu); else e.Handled = true;
        };
        _emptyNew = new Button { Content = SceneSidebar.PlusAnd("Str_Scene_New"), Margin = new Thickness(0, 14, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
        _emptyNew.SetResourceReference(Control.StyleProperty,"PrimaryButton");
        _emptyNew.SetResourceReference(AutomationProperties.NameProperty, "Str_Scene_New");
        _emptyNew.Click += (_, _) => NewRequested?.Invoke();
        _emptyText.Foreground = new SolidColorBrush(Color.FromRgb(0xC8, 0xCC, 0xD0));
        _empty.Children.Add(_emptyText);
        _empty.Children.Add(_emptyNew);
        var left = new DockPanel { Margin = new Thickness(18) };
        DockPanel.SetDock(Actions, Dock.Bottom);
        left.Children.Add(Actions);
        var frame = new StageFrame { Child = new Grid { Children = { shadow, picture, _stage, _empty, _count, _blink } } };
        // The gray area around the stage: up to a pixel from the panel, the window's bars and the buttons under the picture.
        frame.Placed = room =>
        {
            double around = left.Margin.Left - 1, below = Actions.DesiredSize.Height > 0 ? Actions.Margin.Top - 1 : around;
            _stage.Area = new Rect(room.X - around, room.Y - around, room.Width + around * 2, room.Height + around + below);
        };
        left.Children.Add(frame);
        _count.Child = _number;
        _count.SetResourceReference(Border.CornerRadiusProperty, "PanelCornerRadius");
        _count.SetResourceReference(TextElement.FontFamilyProperty, "UiFont");
        AutomationProperties.SetLiveSetting(_number, AutomationLiveSetting.Assertive);
        _stage.SizeChanged += (_, _) => SizeCount();
        Children.Add(left);
        _dropAdd = DropTile(0xE81E);
        _dropNew = DropTile(0xE710);
        SetColumn(_dropNew.Card, 1);
        _drop.ColumnDefinitions.Add(new ColumnDefinition());
        _drop.ColumnDefinitions.Add(new ColumnDefinition());
        _drop.Children.Add(_dropAdd.Card);
        _drop.Children.Add(_dropNew.Card);
        Panel.SetZIndex(_drop, 1);
        Children.Add(_drop);

        // ---- the panel ----
        var heading = new TextBlock { FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8) };
        heading.SetResourceReference(TextBlock.TextProperty, "Str_Scene_Sources");
        heading.SetResourceReference(TextBlock.FontFamilyProperty, "HeadingFont");
        HeadingAccent.SetEnabled(heading, true);
        CollectionBrowser.UseRowStyle(_rows);
        _rows.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        _rows.SetResourceReference(AutomationProperties.NameProperty, "Str_Scene_Sources");
        ScrollViewer.SetHorizontalScrollBarVisibility(_rows, ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(_rows, ScrollBarVisibility.Disabled);
        _rows.SelectionChanged += (_, _) => { if (!_syncing && _rows.SelectedItem is ListBoxItem { Tag: string id }) Select(id); };
        // A sunken box on the themes that have them, and nothing to see on the rest.
        _list.Child = _rows;
        var list = new Grid { Children = { _list } };
        foreach (var (brush, thickness, inner) in new[]
        {
            ("PaneBevelDarkBrush", "BevelLightThickness", false), ("PaneBevelLightBrush", "BevelDarkThickness", false),
            ("PaneBevelDark2Brush", "PaneBevel2LightThickness", true), ("PaneBevelLight2Brush", "PaneBevel2DarkThickness", true),
        })
        {
            var bevel = new Border { IsHitTestVisible = false };
            bevel.SetResourceReference(Border.BorderBrushProperty, brush);
            bevel.SetResourceReference(Border.BorderThicknessProperty, thickness);
            if (inner) bevel.SetResourceReference(MarginProperty, "PaneBevelInnerMargin");
            list.Children.Add(bevel);
        }
        var panel = new StackPanel { Margin = new Thickness(14), Children = { heading, list, _settings } };
        panel.SetResourceReference(TextElement.FontFamilyProperty, "UiFont");
        panel.SetResourceReference(TextElement.ForegroundProperty, "TextBrush");
        var scroll = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
        // The plate below lies on the same surface, where an edge shadow would end in a line across the panel. The settings fade out instead.
        scroll.SetResourceReference(Control.StyleProperty,"BareScrollViewer");
        SidebarEdgeFade.Attach(scroll);
        Plate = new ShutterPlate(_side) { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(14, 0, 0, 14) };
        SetRow(Plate, 1);
        _side.Child = new Grid { RowDefinitions = { new RowDefinition(), new RowDefinition { Height = GridLength.Auto } }, Children = { scroll, Plate } };
        // In a short window the settings need the room more than the plate does.
        _side.SizeChanged += (_, _) => Plate.Low = _side.ActualHeight < 540;
        _side.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
        SetColumn(_side, 1);
        Children.Add(_side);

        _poll = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) };
        _poll.Tick += (_, _) => RefreshStates();
        studio.Changed += Rebuild;
        this.IsVisibleChanged += (_, _) => Watch();
        SyncTheme();
        Rebuild();
    }

    internal void SyncTheme()
    {
        Plate.SyncTheme();
        // The flat themes cast no shadows.
        _shadow.Opacity = Application.Current?.TryFindResource("PaneShadowOpacity") is double opacity ? opacity : 0.5;
        // The shared check box is drawn for the dark settings cards. On the pane an empty one needs a
        // ring that can be seen. A theme with sunken boxes has its own.
        bool sunken = Application.Current?.TryFindResource("CheckBoxSunkenDarkThickness") is Thickness { Left: > 0 };
        if (!sunken && Application.Current?.TryFindResource("DimTextBrush") is Brush ring) _settings.Resources["CheckBoxBorderBrush"] = ring;
        else _settings.Resources.Remove("CheckBoxBorderBrush");
        // Win98: the settings lie on button gray, and the list is a white box in it.
        bool classic = Application.Current?.TryFindResource("UseDialogCaption") is true;
        _list.Padding = new Thickness(classic ? 3 : 0);
        _list.MinHeight = classic ? 60 : 0;
        if (classic)
        {
            _side.SetResourceReference(Border.BackgroundProperty, "PaneBrush");
            _list.SetResourceReference(Border.BackgroundProperty, "ListPaneBrush");
        }
        else
        {
            _side.ClearValue(Border.BackgroundProperty);
            _list.ClearValue(Border.BackgroundProperty);
        }
    }

    // ---- pictures dragged in ----

    private static (Border Card, StackPanel Inside, TextBlock Text) DropTile(int glyph)
    {
        var icon = new TextBlock { Text = ((char)glyph).ToString(), FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 28, HorizontalAlignment = HorizontalAlignment.Center };
        icon.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryBrush");
        var text = new TextBlock { TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, FontSize = 14, Margin = new Thickness(0, 10, 0, 0) };
        text.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        text.SetResourceReference(TextBlock.FontFamilyProperty, "UiFont");
        var inside = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { icon, text } };
        var tile = new Border
        {
            Child = inside, Height = 150, MaxWidth = 280, Margin = new Thickness(6), Padding = new Thickness(12), BorderThickness = new Thickness(2),
        };
        tile.SetResourceReference(Border.BackgroundProperty, "MenuBackgroundBrush");
        tile.SetResourceReference(Border.CornerRadiusProperty, "PanelCornerRadius");
        return (tile, inside, text);
    }

    /// <summary>Shows where a dragged picture would go, and says whether that is a scene of its own.</summary>
    /// <param name="at">The pointer on this page, or null when it is over the list of scenes.</param>
    internal bool ShowDrop(Point? at)
    {
        double wide = ColumnDefinitions[0].ActualWidth;
        bool fresh = Scene == null || at is not { } p || (p.X > wide / 2 && p.X <= wide);
        _dropAdd.Text.Text = string.Format(Loc("Str_Scene_Add"), Loc("Str_Scene_Picture"));
        _dropNew.Text.Text = Loc("Str_Scene_New");
        _dropAdd.Card.Visibility = Scene == null ? Visibility.Collapsed : Visibility.Visible;
        SetColumn(_dropNew.Card, Scene == null ? 0 : 1);
        SetColumnSpan(_dropNew.Card, Scene == null ? 2 : 1);
        _dropAdd.Card.SetResourceReference(Border.BorderBrushProperty, fresh ? "CardBorderBrush" : "PrimaryBrush");
        _dropNew.Card.SetResourceReference(Border.BorderBrushProperty, fresh ? "PrimaryBrush" : "CardBorderBrush");
        // The tile itself stays solid: the live picture would show through it.
        _dropAdd.Inside.Opacity = fresh ? .6 : 1;
        _dropNew.Inside.Opacity = fresh ? 1 : .6;
        _drop.Visibility = Visibility.Visible;
        return fresh;
    }

    internal void HideDrop() => _drop.Visibility = Visibility.Collapsed;

    /// <summary>The stage or the list of sources has the keyboard.</summary>
    internal bool OwnsKeys => _stage.IsKeyboardFocused || _rows.IsKeyboardFocusWithin;

    /// <summary>The live picture runs only while the page can be seen.</summary>
    internal void Watch()
    {
#if WINDOWS
        bool on = IsVisible && Window.GetWindow(this)?.WindowState != WindowState.Minimized;
#else
        // Avalonia's IsVisible is this page's own setting; WPF's also counts the page's parents and its window.
        var window = Window.GetWindow(this);
        bool on = IsEffectivelyVisible && window is { IsVisible: true } && window.WindowState != WindowState.Minimized;
#endif
        _studio.Watch(this, on);
        _poll.IsEnabled = on;
        if (!on) return;
        Rebuild();
        // Asking Windows which webcams there are does not turn one on, but it can take a moment.
        Task.Run(WebcamFeed.Available).ContinueWith(found => Dispatcher.BeginInvoke(() =>
        {
            if (found.IsCompletedSuccessfully) _webcams = found.Result;
            RefreshStates();
        }));
    }

    /// <summary>Shows the seconds left before a picture, or nothing at 0. A screen reader says each one.</summary>
    internal void ShowCount(int seconds)
    {
        _count.Visibility = seconds > 0 ? Visibility.Visible : Visibility.Collapsed;
        Plate.ShowCount(seconds);
        if (seconds <= 0) return;
        _number.Text = seconds.ToString(CultureInfo.CurrentCulture);
        SizeCount();
        UIElementAutomationPeer.CreatePeerForElement(_number)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    /// <summary>The stage goes dark for a moment as the picture is taken, unless animations are off.
    /// False when it does not.</summary>
    internal bool Blink()
    {
        if (!Anim.Enabled) return false;
        _blink.BeginAnimation(OpacityProperty, null);
        _blink.Opacity = 1;
        _blink.Visibility = Visibility.Visible;
        Anim.FadeOut(_blink, () => _blink.Visibility = Visibility.Collapsed);
        return true;
    }

    /// <summary>As large as reads from across the room, whatever size the stage has.</summary>
    private void SizeCount()
    {
        double tall = _stage.ActualHeight;
        if (tall <= 0) return;
        _number.FontSize = tall * .3;
        _count.MinWidth = tall * .36;
        _count.Margin = new Thickness(tall * .04);
        // A number has nothing below the line, so the plate gets that much more there and the number sits in its middle.
        _count.Padding = new Thickness(tall * .05, 0, tall * .05, tall * .045);
    }

    private static string Loc(string key) => LocaleManager.Loc(key);

    private Scene? Scene => _studio.Set.Current;
    internal SceneSource? Current => Scene?.Sources.Find(s => s.Id == _selected);
    internal SceneStage Stage => _stage;

    internal void Select(string? id)
    {
        _selected = id;
        ShowSelection();
        BuildSettings();
    }

    internal void FocusText()
    {
        _textBox?.Focus();
        _textBox?.SelectAll();
    }

    /// <summary>Builds the panel for the scene that is showing.</summary>
    internal void Rebuild()
    {
        if (Current == null) _selected = null;
        _lines.Clear();
        _syncing = true;
        _rows.Items.Clear();
        // Front-most first, as they lie on the stage.
        foreach (var source in (Scene?.Sources ?? []).AsEnumerable().Reverse()) _rows.Items.Add(Row(source));
        _syncing = false;
        _emptyText.Text = Loc(Scene == null ? "Str_Scene_NoneYet" : "Str_Scene_NoSources");
        _emptyNew.Visibility = Scene == null ? Visibility.Visible : Visibility.Collapsed;
        _empty.Visibility = Scene is { Sources.Count: > 0 } ? Visibility.Collapsed : Visibility.Visible;
        _empty.IsHitTestVisible = Scene == null;
        RefreshStates();
        ShowSelection();
        BuildSettings();
    }

    private void ShowSelection()
    {
        _syncing = true;
        _rows.SelectedItem = _rows.Items.OfType<ListBoxItem>().FirstOrDefault(r => (string?)r.Tag == _selected);
        _syncing = false;
        _stage.Show(Scene, _selected);
    }

    private ListBoxItem Row(SceneSource source)
    {
        var name = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
        var detail = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 11, Opacity = .75, Margin = new Thickness(0, 1, 0, 0) };
        _lines.Add((source, name, detail));
        var icon = new TextBlock { Text = ((char)SceneArt.GlyphOf(source.Kind)).ToString(), FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 16, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 10, 0) };
        var eye = new Button { Content = source.Visible ? "" : "", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14, Width = 28, Height = 26, Padding = new Thickness(4), VerticalAlignment = VerticalAlignment.Center };
        if (!source.Visible) eye.Content = new KillerFamily.Controls.DrawnIcon(KillerFamily.Controls.IconDrawing.EyeOff, 14);
        eye.SetResourceReference(Control.StyleProperty,"ToolbarButton");
#if WINDOWS
        eye.SetBinding(Control.ForegroundProperty,new System.Windows.Data.Binding("Foreground") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(ListBoxItem), 1) });
#else
        eye.Bind(Control.ForegroundProperty, icon.GetObservable(Avalonia.Controls.Documents.TextElement.ForegroundProperty));   // the row's color, as the icon has it
#endif
        eye.ToolTip = Loc(source.Visible ? "Str_Scene_Hide" : "Str_Scene_Show");
        eye.Click += (_, _) => ToggleVisible(source);
        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, detail } };
        if (!source.Visible) icon.Opacity = lines.Opacity = .6;
        var dock = new DockPanel();
        DockPanel.SetDock(icon, Dock.Left);
        DockPanel.SetDock(eye, Dock.Right);
        dock.Children.Add(icon);
        dock.Children.Add(eye);
        dock.Children.Add(lines);
        var menu = ShotCards.Menu();
        var row = new ListBoxItem { Tag = source.Id, Content = dock, Margin = new Thickness(0, 1, 0, 1), ContextMenu = menu };
        row.ContextMenuOpening += (_, _) => SourceMenu?.Invoke(source, menu);
        return row;
    }

    internal void ToggleVisible(SceneSource source)
    {
        source.Visible = !source.Visible;
        _studio.Edited();
    }

    // ---- what a source is called, and how it is doing ----

    internal static string KindName(SourceKind kind) => Loc(kind switch
    {
        SourceKind.Screen => "Str_Scene_Screen",
        SourceKind.Window => "Str_Mode_Window",
        SourceKind.Region => "Str_Mode_Region",
        SourceKind.Webcam => "Str_Scene_Webcam",
        SourceKind.Picture => "Str_Scene_Picture",
        _ => "Str_Tool_Text",
    });

    private const char LeftToRightMark = (char)0x200E;

    /// <summary>A size such as 1920 x 1080. The mark keeps that order in a right-to-left language.</summary>
    internal static string SizeText(int width, int height) => string.Create(CultureInfo.CurrentCulture, $"{LeftToRightMark}{width} x {height}");

    private static (string Name, string Detail) Describe(SceneSource source)
    {
        string kind = KindName(source.Kind);
        switch (source.Kind)
        {
            case SourceKind.Screen:
                int number = 0;
                foreach (var monitor in FrozenDesktop.EnumerateMonitors())
                {
                    number++;
                    if (ScreenFeed.Is(monitor, source.Target))
                        return (kind + " " + number, SizeText(monitor.Bounds.Width, monitor.Bounds.Height));
                }
                return (kind, "");
            case SourceKind.Region:
                return (kind, ScreenFeed.ParseRegion(source.Target) is { } area ? SizeText(area.Width, area.Height) : "");
            case SourceKind.Window:
                return (kind, WindowTarget.Parse(source.Target)?.Title ?? "");
            case SourceKind.Webcam:
                return (kind, (source.Target.Length == 0 ? _webcams.FirstOrDefault() : _webcams.FirstOrDefault(w => w.Target == source.Target))?.Name ?? Loc("Str_Scene_Missing"));
            case SourceKind.Picture:
                return (kind, source.Target.Length == 0 ? Loc("Str_Scene_Wallpaper") : Path.GetFileName(source.Target));
            default:
                string words = source.Text.Trim();
                int end = words.IndexOfAny(['\r', '\n']);
                return words.Length == 0 ? (kind, "") : (end < 0 ? words : words[..end], kind);
        }
    }

    private string? MessageOf(SceneSource source)
    {
        if (!source.Visible || SceneStudio.IsDrawn(source) || _studio.FeedOf(source) is not { } feed || feed.State == FeedState.Live) return null;
        if (feed.State == FeedState.Opening) return Loc("Str_Scene_Starting");
        return Loc(feed.Problem switch
        {
            FeedProblem.Missing => "Str_Scene_Missing",
            FeedProblem.InUse => "Str_Scene_InUse",
            FeedProblem.Blocked => "Str_Scene_Blocked",
            _ => "Str_Scene_NotWorking",
        });
    }

    private void RefreshStates()
    {
        _showExposure?.Invoke();
        string messages = "";
        foreach (var (source, name, detail) in _lines)
        {
            string? message = MessageOf(source);
            messages += message + "\n";
            var (title, under) = Describe(source);
            string shown = message ?? under;
            if (name.Text != title) name.Text = title;
            if (detail.Text != shown) detail.Text = shown;
            detail.Visibility = shown.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_rows.Items.OfType<ListBoxItem>().FirstOrDefault(r => (string?)r.Tag == source.Id) is { } row)
                AutomationProperties.SetName(row, shown.Length > 0 ? title + ", " + shown : title);
        }
        if (messages == _messages) return;
        _messages = messages;
        _stage.InvalidateVisual();
    }

    // ---- settings of the selected source ----

    private void BuildSettings()
    {
        _settings.Children.Clear();
        _textBox = null;
        _showExposure = null;
        if (Current is { } source)
        {
            Section(KindName(source.Kind));
            if (source.Kind == SourceKind.Text) BuildTextSettings(source); else BuildPictureSettings(source);
        }
        if (Scene == null) return;
        Section(Loc("Str_Scene_Switching"));
        Choice("Str_Scene_ChangeWith", [(SceneTransition.Fade, "Str_Scene_Fade"), (SceneTransition.Slide, "Str_Scene_Slide"), (SceneTransition.Cut, "Str_Scene_Cut")],
            _studio.Set.Transition, how => { _studio.Set.Transition = how; _studio.Moved(); });
    }

    private void BuildTextSettings(SceneSource source)
    {
        _textBox = Field("Str_Tool_Text", source.Text, lines: true, text =>
        {
            source.Text = text;
            _studio.Moved();
            RefreshStates();
        });
        BuildFont(source);
        Check("Str_Scene_Bold", source.Bold, on => { source.Bold = on; _studio.Moved(); });
        Choice("Str_Scene_Align", [(Scenes.TextAlign.Left, "Str_Dock_Left"), (Scenes.TextAlign.Center, "Str_Scene_Center"), (Scenes.TextAlign.Right, "Str_Dock_Right")], source.Align, align => { source.Align = align; _studio.Moved(); });
        Swatch(() => source.Color, color => source.Color = color);
        FrameworkElement[] outline = [];
        void ShowOutline() { foreach (var line in outline) line.Visibility = source.Outline ? Visibility.Visible : Visibility.Collapsed; }
        Check("Str_Scene_Outline", source.Outline, on => { source.Outline = on; ShowOutline(); _studio.Moved(); });
        outline = [Swatch(() => source.OutlineColor, color => source.OutlineColor = color),
            WidthLine(source.OutlineWidth, SceneSource.WidestOutline, SceneSource.UsualOutline, width => source.OutlineWidth = width)];
        ShowOutline();
        Check("Str_Scene_Shadow", source.Shadow, on => { source.Shadow = on; _studio.Moved(); });
        Check("Str_Scene_Plate", source.Plate, on => { source.Plate = on; _studio.Moved(); });
        BuildEffects(source);
    }

    /// <summary>The app's own faces and then every installed font, each in its own letters. Typing finds one by its name.</summary>
    private void BuildFont(SceneSource source)
    {
        var own = SceneFonts.Own(Loc("Str_Scene_Headline"), Loc("Str_Scene_Plain"));
        var combo = new ComboBox { Width = FieldWidth };
        combo.SetResourceReference(AutomationProperties.NameProperty, "Str_Scene_Lettering");
        combo.SetResourceReference(ItemsControl.ItemTemplateProperty, "SceneFontRow");
        combo.SetResourceReference(ItemsControl.ItemsPanelProperty, "SceneFontRows");
#if WINDOWS
        // The family's list box scrolls by pixels and so makes every row at once. By rows, only the ones on screen are made.
        combo.DropDownOpened += (_, _) => ScrollByRows();
        combo.Loaded += (_, _) => ScrollByRows();
        void ScrollByRows()
        {
            if (combo.Template?.FindName("PART_Popup", combo) is Popup { Child: Border { Child: Grid inside } } && inside.Children.OfType<ScrollViewer>().FirstOrDefault() is { } viewer)
                viewer.CanContentScroll = true;
        }
#endif
        var missing = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4), Visibility = Visibility.Collapsed };
        missing.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
        bool filling = false;
        void Fill((string[] Names, HashSet<string> Known)? installed)
        {
            bool ours = source.Font.Length == 0 || own.Any(f => f.Font == source.Font), known = ours || installed?.Known.Contains(source.Font) == true;
            var fonts = new List<SceneFont>(own);
            // A font this PC lacks stays the one chosen, or opening the scene here would change it for good.
            if (!known) fonts.Add(new(source.Font, source.Font));
            if (installed != null) fonts.AddRange(installed.Value.Names.Select(name => new SceneFont(name, name)));
            filling = true;
            combo.ItemsSource = fonts;
            combo.SelectedItem = fonts.First(f => string.Equals(f.Font, source.Font, StringComparison.OrdinalIgnoreCase) && (f.Font.Length > 0 || f.Face == source.Face));
            filling = false;
            missing.Text = known || installed == null ? "" : string.Format(CultureInfo.CurrentCulture, Loc("Str_Scene_FontMissing"), source.Font);
            missing.Visibility = missing.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        combo.SelectionChanged += (_, _) =>
        {
            if (filling || combo.SelectedItem is not SceneFont font || (font.Font == source.Font && (font.Font.Length > 0 || font.Face == source.Face))) return;
            source.Font = font.Font;
            if (font.Font.Length == 0) source.Face = font.Face;
            missing.Visibility = Visibility.Collapsed;
            _studio.Moved();
        };
        Line("Str_Scene_Lettering", combo);
        _settings.Children.Add(missing);
        var reading = SceneFonts.Installed;
        if (reading.IsCompletedSuccessfully) { Fill(reading.Result); return; }
        Fill(null);
        _ = Later();
        async Task Later()
        {
            try { Fill(await reading); }
            // The system wouldn't list its fonts. The app's own are still there.
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException) { }
        }
    }

    private DockPanel WidthLine(double now, double most, double usual, Action<double> set)
    {
        var width = new Slider { Style = _sliderStyle, Minimum = 1, Maximum = most, Value = now, Width = FieldWidth };
        width.SetResourceReference(AutomationProperties.NameProperty, "Str_Menu_StrokeWidth");
        width.ValueChanged += (_, e) => { set(e.NewValue); _studio.Moved(); };
        width.MouseDoubleClick += (_, _) => width.Value = usual;
        return Line("Str_Menu_StrokeWidth", width);
    }

    private void BuildPictureSettings(SceneSource source)
    {
        var change = new Button { Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 2, 0, 6), HorizontalAlignment = HorizontalAlignment.Stretch };
        change.SetResourceReference(ContentControl.ContentProperty, "Str_Scene_Change");
        change.SetResourceReference(AutomationProperties.NameProperty, "Str_Scene_Change");
        change.SetResourceReference(Control.StyleProperty,"OutlineButton");
        change.Click += (_, _) => ChangeRequested?.Invoke(source, change);
        _settings.Children.Add(change);
        Choice("Str_Scene_Shape", [(SourceShape.Rectangle, "Str_Tool_Rectangle"), (SourceShape.Rounded, "Str_Scene_Rounded"), (SourceShape.Circle, "Str_Scene_Circle")], source.Shape, shape => { source.Shape = shape; _studio.Moved(); });
        Check("Str_Scene_Whole", source.Fit == SourceFit.Whole, on => { source.Fit = on ? SourceFit.Whole : SourceFit.Fill; _studio.Moved(); });
        Check("Str_Scene_Mirror", source.Mirror, on => { source.Mirror = on; _studio.Moved(); });
        FrameworkElement[] border = [];
        void ShowBorder() { foreach (var line in border) line.Visibility = source.Border ? Visibility.Visible : Visibility.Collapsed; }
        Check("Str_Scene_Border", source.Border, on => { source.Border = on; ShowBorder(); _studio.Moved(); });
        border = [Swatch(() => source.BorderColor, color => source.BorderColor = color),
            WidthLine(source.BorderWidth, SceneSource.WidestBorder, SceneSource.UsualBorder, width => source.BorderWidth = width)];
        ShowBorder();
        Field("Str_Scene_Caption", source.Caption, lines: false, text => { source.Caption = text; _studio.Moved(); });

        if (source.Kind == SourceKind.Webcam) BuildExposure(source);

        BuildEffects(source);
    }

    private void BuildEffects(SceneSource source)
    {
        Section(Loc("Str_Scene_Effects"));
        // The page lists sliders before check boxes. The order they run in is the list's own.
        foreach (var effect in SourceEffects.All.Where(e => e.Suits(source)).OrderBy(e => e.IsSwitch))
        {
            string key = "Str_Scene_Fx_" + effect.Name;
            double now = source.Effects.GetValueOrDefault(effect.Name);
            void Set(double value)
            {
                if (value == 0) source.Effects.Remove(effect.Name); else source.Effects[effect.Name] = value;
                _studio.Moved();
            }
            if (effect.IsSwitch) { Check(key, now != 0, on => Set(on ? 1 : 0)); continue; }
            var slider = new Slider { Style = _sliderStyle, Minimum = effect.Least, Maximum = effect.Most, Value = now, Width = FieldWidth };
            slider.SetResourceReference(AutomationProperties.NameProperty, key);
            slider.ValueChanged += (_, e) => Set(e.NewValue);
            slider.MouseDoubleClick += (_, _) => slider.Value = 0;
            Line(key, slider);
        }
    }

    /// <summary>Only an open webcam can say what its exposure can be, so these two lines stay hidden until it does.</summary>
    private void BuildExposure(SceneSource source)
    {
        var all = _studio.Set.Exposures;
        CameraExposure? known = null;
        bool filling = false;
        var slider = new Slider { Style = _sliderStyle, Width = FieldWidth, IsSnapToTickEnabled = true };
        slider.SetResourceReference(AutomationProperties.NameProperty, "Str_Scene_Exposure");
        Check("Str_Scene_ExposureAuto", !all.ContainsKey(source.Target), automatic =>
        {
            if (automatic) all.Remove(source.Target); else if (known != null) all[source.Target] = slider.Value;
            _showExposure?.Invoke();
            _studio.Moved();
        });
        var choice = _settings.Children[^1];
        slider.ValueChanged += (_, e) =>
        {
            if (filling) return;
            all[source.Target] = e.NewValue;
            _studio.Moved();
        };
        slider.MouseDoubleClick += (_, _) => { if (known != null) slider.Value = known.Usual; };
        var line = Line("Str_Scene_Exposure", slider);
        _showExposure = () =>
        {
            if (_studio.FeedOf(source)?.Exposure is { } now && now != known)
            {
                known = now;
                filling = true;
                (slider.Minimum, slider.Maximum) = (now.Least, now.Most);
                slider.TickFrequency = slider.SmallChange = slider.LargeChange = now.Step;
                slider.Value = now.Nearest(all.GetValueOrDefault(source.Target, now.Usual));
                filling = false;
            }
            choice.Visibility = known != null ? Visibility.Visible : Visibility.Collapsed;
            line.Visibility = known != null && all.ContainsKey(source.Target) ? Visibility.Visible : Visibility.Collapsed;
        };
        _showExposure();
    }

    private void Section(string title)
    {
        var text = new TextBlock { Text = title.ToUpper(CultureInfo.CurrentUICulture), FontSize = 11, Margin = new Thickness(0, 16, 0, 6) };
        text.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
        _settings.Children.Add(text);
    }

    private TextBlock Label(string key)
    {
        var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 8, 0) };
        label.SetResourceReference(TextBlock.TextProperty, key);
        return label;
    }

    private DockPanel Swatch(Func<string> now, Action<string> set)
    {
        var swatch = new Border { Height = 12, Width = 110, Background = new SolidColorBrush(SceneArt.ColorOf(now())) };
        var button = new Button { Content = swatch, Width = FieldWidth, Padding = new Thickness(8, 6, 8, 6) };
        button.SetResourceReference(Control.StyleProperty,"OutlineButton");
        button.SetResourceReference(AutomationProperties.NameProperty, "Str_Btn_Color");
        button.Click += (_, _) => ColorRequested?.Invoke(now(), set);
        return Line("Str_Btn_Color", button);
    }

    private DockPanel Line(string key, FrameworkElement field)
    {
        var dock = new DockPanel { MinHeight = 26, Margin = new Thickness(0, 2, 0, 2) };
        DockPanel.SetDock(field, Dock.Right);
        field.VerticalAlignment = VerticalAlignment.Center;
        dock.Children.Add(field);
        dock.Children.Add(Label(key));
        _settings.Children.Add(dock);
        return dock;
    }

    private void Choice<T>(string key, (T Value, string Key)[] choices, T now, Action<T> pick) where T : struct, Enum
    {
        var combo = new ComboBox { Width = FieldWidth };
        foreach (var (value, label) in choices) combo.Items.Add(new ComboBoxItem { Content = Loc(label), Tag = value, IsSelected = value.Equals(now) });
        combo.SetResourceReference(AutomationProperties.NameProperty, key);
        combo.SelectionChanged += (_, _) => { if (combo.SelectedItem is ComboBoxItem { Tag: T value }) pick(value); };
        Line(key, combo);
    }

    private void Check(string key, bool now, Action<bool> pick)
    {
        var box = new CheckBox { IsChecked = now };
        box.SetResourceReference(AutomationProperties.NameProperty, key);
        box.Click += (_, _) => pick(box.IsChecked == true);
        Line(key, box);
        // The whole line answers, not only the small box at its end.
        var line = (DockPanel)_settings.Children[^1];
        line.Background = Brushes.Transparent;
        line.MouseLeftButtonUp += (_, e) => { if (!e.Handled) { box.IsChecked = box.IsChecked != true; pick(box.IsChecked == true); } };
    }

    private TextBox Field(string key, string now, bool lines, Action<string> typed)
    {
        var box = new TextBox
        {
            Text = now, AcceptsReturn = lines, TextWrapping = lines ? TextWrapping.Wrap : TextWrapping.NoWrap, MinHeight = lines ? 52 : 0,
            ContextMenu = Application.Current?.TryFindResource("TextInputContextMenu") as ContextMenu,
        };
        box.SetResourceReference(Control.StyleProperty,"DarkTextBox");
        box.SetResourceReference(Control.FontFamilyProperty, "UiFont");
        box.SetResourceReference(AutomationProperties.NameProperty, key);
        box.TextChanged += (_, _) => typed(box.Text);
        if (lines)
        {
            box.Margin = new Thickness(0, 2, 0, 6);
            _settings.Children.Add(box);
        }
        else
        {
            box.Width = FieldWidth;
            Line(key, box);
        }
        return box;
    }
}
