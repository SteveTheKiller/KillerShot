using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShot.Scenes;

namespace KillerShot.Shell;

/// <summary>The scenes beside the stage. Choosing one puts it on right away.</summary>
internal sealed class SceneSidebar : Border
{
    private readonly SceneStudio _studio;
    private readonly ListBox _list = new() { BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0) };
    private static readonly SolidColorBrush OnAir = new(Color.FromRgb(0xF0, 0x47, 0x47));
    private string _built = "";
    private bool _syncing, _onCamera;
    private readonly Dictionary<string, FrameworkElement> _marks = [];

    /// <summary>Marks the showing scene as the one the camera has.</summary>
    internal bool OnCamera
    {
        get => _onCamera;
        set { _onCamera = value; SyncMarks(); }
    }

    internal event Action? NewRequested;
    /// <summary>Fills the card of the scene that was right-clicked.</summary>
    internal Action<Scene, ContextMenu>? RowMenu { get; set; }
    internal Button NewButton { get; }

    internal SceneSidebar(SceneStudio studio)
    {
        _studio = studio;
        Background = Brushes.Transparent;
        Padding = new Thickness(8, 2, 8, 0);
        ClipToBounds = true;
        CollectionBrowser.UseRowStyle(_list);
        _list.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        _list.SetResourceReference(AutomationProperties.NameProperty, "Str_Scenes");
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
        ScrollViewer.SetCanContentScroll(_list, false);
        Controls.ScrollFade.SetEdges(_list, Controls.FadeEdges.All);
        _list.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _list.SelectedItem is ListBoxItem { Tag: string id }) _studio.SwitchTo(id);
        };

        NewButton = new Button { Margin = new Thickness(5, 10, 5, 0), Padding = new Thickness(10, 6, 10, 6), Content = PlusAnd("Str_Scene_New") };
        NewButton.SetResourceReference(Control.StyleProperty, "OutlineButton");
        NewButton.SetResourceReference(AutomationProperties.NameProperty, "Str_Scene_New");
        NewButton.Click += (_, _) => NewRequested?.Invoke();

        // The button ends where the scene area beside it does, and the scenes have all the room above it.
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(NewButton, 1);
        grid.Children.Add(_list);
        grid.Children.Add(NewButton);
        Child = grid;
        _studio.Changed += Refresh;
        Refresh();
    }

    internal static StackPanel PlusAnd(string key)
    {
        var text = new TextBlock { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        text.SetResourceReference(TextBlock.TextProperty, key);
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { new KillerFamily.Controls.CutIcon { Size = 20, VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = "", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center } }, text },
        };
    }

    /// <summary>Rebuilds the rows only when the scenes themselves changed, so switching keeps the
    /// keyboard where it is.</summary>
    internal void Refresh()
    {
        string now = string.Join('\n', _studio.Set.Scenes.Select(s => s.Id + s.Name));
        _syncing = true;
        try
        {
            if (now != _built)
            {
                _built = now;
                _list.Items.Clear();
                _marks.Clear();
                for (int i = 0; i < _studio.Set.Scenes.Count; i++) _list.Items.Add(Row(_studio.Set.Scenes[i], i));
            }
            _list.SelectedItem = _list.Items.OfType<ListBoxItem>().FirstOrDefault(r => (string?)r.Tag == _studio.Set.Current?.Id);
            // A row that was just added has no place in the list until the next layout.
            if (_list.SelectedItem is ListBoxItem row) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(row.BringIntoView));
        }
        finally { _syncing = false; }
        SyncMarks();
        RefreshPictures();
    }

    private void SyncMarks()
    {
        foreach (var row in _list.Items.OfType<ListBoxItem>())
        {
            if (row.Tag is not string id) continue;
            bool live = _onCamera && id == _studio.Set.Current?.Id;
            _marks[id].Visibility = live ? Visibility.Visible : Visibility.Hidden;
            if (live) row.SetResourceReference(AutomationProperties.ItemStatusProperty, "Str_Scene_OnCamera");
            else row.ClearValue(AutomationProperties.ItemStatusProperty);
        }
    }

    /// <summary>The scenes that are not showing are drawn again, after a new theme or language.</summary>
    internal void RefreshPictures()
    {
        foreach (var scene in _studio.Set.Scenes) _studio.ThumbOf(scene);
    }

    private ListBoxItem Row(Scene scene, int index)
    {
        var picture = new Image { Source = _studio.ThumbOf(scene), Stretch = Stretch.Uniform, FlowDirection = FlowDirection.LeftToRight };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
        var frame = new Border { Child = picture, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 5) };
        frame.SetResourceReference(BorderBrushProperty, "CardBorderBrush");
        var lines = new StackPanel { Children = { frame, new TextBlock { Text = scene.Name, TextTrimming = TextTrimming.CharacterEllipsis } } };
        string keys = index < 9 ? (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
        var live = new TextBlock { FontSize = 11, Margin = new Thickness(5, 0, 0, 0) };
        live.SetResourceReference(TextBlock.TextProperty, "Str_Scene_OnCamera");
        var dot = new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = OnAir, VerticalAlignment = VerticalAlignment.Center };
        var mark = new StackPanel { Orientation = Orientation.Horizontal, Children = { dot, live } };
        _marks[scene.Id] = mark;
        DockPanel.SetDock(mark, Dock.Right);
        lines.Children.Add(new DockPanel
        {
            Margin = new Thickness(0, 2, 0, 0),
            Children = { mark, new TextBlock { Text = keys, FontSize = 11, Opacity = .75, TextTrimming = TextTrimming.CharacterEllipsis } },
        });
        var menu = ShotCards.Menu();
        var row = new ListBoxItem { Tag = scene.Id, Content = lines, ContextMenu = menu };
        AutomationProperties.SetName(row, scene.Name);
        if (keys.Length > 0) AutomationProperties.SetAcceleratorKey(row, keys);
        // A right-click asks about a scene. It must not put it on the camera.
        row.PreviewMouseRightButtonDown += (_, e) => e.Handled = true;
        row.ContextMenuOpening += (_, _) => RowMenu?.Invoke(scene, menu);
        return row;
    }
}
