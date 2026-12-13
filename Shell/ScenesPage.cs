using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KillerFamily.Theming;
using KillerShot.Capture;
using KillerShot.Scenes;
using KillerShot.Services;

namespace KillerShot.Shell;

/// <summary>The Scenes page: the live picture, with the sources of the scene and their settings
/// beside it. The scenes themselves belong to the SceneStudio, which outlives the page.</summary>
internal sealed class ScenesPage : Grid
{
    private const double PanelWidth = 278, FieldWidth = 134;

    private readonly SceneStudio _studio;
    private readonly Style _sliderStyle;
    private readonly SceneStage _stage = new();
    private readonly System.Windows.Media.Effects.DropShadowEffect _shadow = new() { Color = Colors.Black, BlurRadius = 12, ShadowDepth = 0 };
    private readonly StackPanel _empty = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _emptyText = new() { TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 360 };
    private readonly Button _emptyNew;
    private readonly ListBox _rows = new() { BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0) };
    private readonly StackPanel _settings = new();
    private readonly DispatcherTimer _poll;
    private readonly List<(SceneSource Source, TextBlock Name, TextBlock Detail)> _lines = [];
    private static IReadOnlyList<Webcam> _webcams = [];
    private string? _selected;
    private string _messages = "";
    private bool _syncing;
    private TextBox? _textBox;

    internal event Action? NewRequested;
    /// <summary>The user wants this source to show another monitor, window, webcam or picture.</summary>
    internal event Action<SceneSource, Button>? ChangeRequested;
    internal event Action<SceneSource>? ColorRequested;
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
        _emptyNew.SetResourceReference(StyleProperty, "PrimaryButton");
        _emptyNew.SetResourceReference(AutomationProperties.NameProperty, "Str_Scene_New");
        _emptyNew.Click += (_, _) => NewRequested?.Invoke();
        _emptyText.Foreground = new SolidColorBrush(Color.FromRgb(0xC8, 0xCC, 0xD0));
        _empty.Children.Add(_emptyText);
        _empty.Children.Add(_emptyNew);
        Children.Add(new StageFrame { Margin = new Thickness(18), Child = new Grid { Children = { shadow, picture, _stage, _empty } } });

        // ---- the panel ----
        var heading = new TextBlock { FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8) };
        heading.SetResourceReference(TextBlock.TextProperty, "Str_Scene_Sources");
        heading.SetResourceReference(TextBlock.FontFamilyProperty, "HeadingFont");
        HeadingAccent.SetEnabled(heading, true);
        _rows.ItemContainerStyle = CollectionBrowser.RowStyle();
        _rows.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        _rows.SetResourceReference(AutomationProperties.NameProperty, "Str_Scene_Sources");
        ScrollViewer.SetHorizontalScrollBarVisibility(_rows, ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(_rows, ScrollBarVisibility.Disabled);
        _rows.SelectionChanged += (_, _) => { if (!_syncing && _rows.SelectedItem is ListBoxItem { Tag: string id }) Select(id); };
        var panel = new StackPanel { Children = { heading, _rows, _settings } };
        panel.SetResourceReference(TextElement.FontFamilyProperty, "UiFont");
        panel.SetResourceReference(TextElement.ForegroundProperty, "TextBrush");
        var scroll = new ScrollViewer { Content = panel, Padding = new Thickness(14, 14, 14, 14), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
        scroll.SetResourceReference(StyleProperty, "OverlayScrollViewer");
        var side = new Border { BorderThickness = new Thickness(1, 0, 0, 0), Child = scroll };
        side.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
        SetColumn(side, 1);
        Children.Add(side);

        _poll = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) };
        _poll.Tick += (_, _) => RefreshStates();
        studio.Changed += Rebuild;
        IsVisibleChanged += (_, _) => Watch();
        SyncTheme();
        Rebuild();
    }

    internal void SyncTheme()
    {
        // The flat themes cast no shadows.
        _shadow.Opacity = Application.Current?.TryFindResource("PaneShadowOpacity") is double opacity ? opacity : 0.5;
        // The shared check box is drawn for the dark settings cards. On the pane an empty one needs a
        // ring that can be seen. A theme with sunken boxes has its own.
        bool sunken = Application.Current?.TryFindResource("CheckBoxSunkenDarkThickness") is Thickness { Left: > 0 };
        if (!sunken && Application.Current?.TryFindResource("DimTextBrush") is Brush ring) _settings.Resources["CheckBoxBorderBrush"] = ring;
        else _settings.Resources.Remove("CheckBoxBorderBrush");
    }

    /// <summary>The stage or the list of sources has the keyboard.</summary>
    internal bool OwnsKeys => _stage.IsKeyboardFocused || _rows.IsKeyboardFocusWithin;

    /// <summary>The live picture runs only while the page can be seen.</summary>
    internal void Watch()
    {
        bool on = IsVisible && Window.GetWindow(this)?.WindowState != WindowState.Minimized;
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
        _rows.SelectedItem = _rows.Items.OfType<ListBoxItem>().FirstOrDefault(r => (string)r.Tag == _selected);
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
        eye.SetResourceReference(StyleProperty, "ToolbarButton");
        eye.SetBinding(Control.ForegroundProperty,new System.Windows.Data.Binding("Foreground") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(ListBoxItem), 1) });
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
        var row = new ListBoxItem { Tag = source.Id, Content = dock, Margin = new Thickness(0, 1, 0, 1), ContextMenu = ShotCards.Menu() };
        row.ContextMenuOpening += (_, _) => SourceMenu?.Invoke(source, row.ContextMenu);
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
                    if (source.Target.Length == 0 ? monitor.Primary : ScreenFeed.NameOf(monitor) == source.Target)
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
            if (_rows.Items.OfType<ListBoxItem>().FirstOrDefault(r => (string)r.Tag == source.Id) is { } row)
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
        Choice("Str_Scene_Lettering", [(TextFace.Headline, "Str_Scene_Headline"), (TextFace.Plain, "Str_Scene_Plain")], source.Face, face => { source.Face = face; _studio.Moved(); });
        Choice("Str_Scene_Align", [(Scenes.TextAlign.Left, "Str_Dock_Left"), (Scenes.TextAlign.Center, "Str_Scene_Center"), (Scenes.TextAlign.Right, "Str_Dock_Right")], source.Align, align => { source.Align = align; _studio.Moved(); });
        var swatch = new Border { Height = 12, Width = 110, Background = new SolidColorBrush(SceneArt.ColorOf(source.Color)) };
        var color = new Button { Content = swatch, Width = FieldWidth, Padding = new Thickness(8, 6, 8, 6) };
        color.SetResourceReference(StyleProperty, "OutlineButton");
        color.SetResourceReference(AutomationProperties.NameProperty, "Str_Btn_Color");
        color.Click += (_, _) => ColorRequested?.Invoke(source);
        Line("Str_Btn_Color", color);
        Check("Str_Scene_Plate", source.Plate, on => { source.Plate = on; _studio.Moved(); });
    }

    private void BuildPictureSettings(SceneSource source)
    {
        var change = new Button { Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 2, 0, 6), HorizontalAlignment = HorizontalAlignment.Stretch };
        change.SetResourceReference(ContentControl.ContentProperty, "Str_Scene_Change");
        change.SetResourceReference(AutomationProperties.NameProperty, "Str_Scene_Change");
        change.SetResourceReference(StyleProperty, "OutlineButton");
        change.Click += (_, _) => ChangeRequested?.Invoke(source, change);
        _settings.Children.Add(change);
        Choice("Str_Scene_Shape", [(SourceShape.Rectangle, "Str_Tool_Rectangle"), (SourceShape.Rounded, "Str_Scene_Rounded"), (SourceShape.Circle, "Str_Scene_Circle")], source.Shape, shape => { source.Shape = shape; _studio.Moved(); });
        Check("Str_Scene_Whole", source.Fit == SourceFit.Whole, on => { source.Fit = on ? SourceFit.Whole : SourceFit.Fill; _studio.Moved(); });
        Check("Str_Scene_Mirror", source.Mirror, on => { source.Mirror = on; _studio.Moved(); });
        Check("Str_Scene_Border", source.Border, on => { source.Border = on; _studio.Moved(); });
        Field("Str_Scene_Caption", source.Caption, lines: false, text => { source.Caption = text; _studio.Moved(); });

        // The built-in wallpaper is drawn here, so there is nothing for an effect to change.
        if (SceneStudio.IsDrawn(source)) return;
        Section(Loc("Str_Scene_Effects"));
        // The page lists sliders before check boxes. The order they run in is the list's own.
        foreach (var effect in SourceEffects.All.OrderBy(e => e.IsSwitch))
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

    private void Line(string key, FrameworkElement field)
    {
        var dock = new DockPanel { MinHeight = 26, Margin = new Thickness(0, 2, 0, 2) };
        DockPanel.SetDock(field, Dock.Right);
        field.VerticalAlignment = VerticalAlignment.Center;
        dock.Children.Add(field);
        dock.Children.Add(Label(key));
        _settings.Children.Add(dock);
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
        box.SetResourceReference(StyleProperty, "DarkTextBox");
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
