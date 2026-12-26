using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using KillerShot.Services;

// ============================================================
// The switch right after the wordmark, between the app's two sides:
//   - Album: the shelves, the grid, the timeline, Files, and the open picture.
//   - Virtual camera: the Scenes page.
// A click or F10 goes to the other side, and back to whatever was there. The thumb slides over in 200 ms, quick at first,
// and jumps when animation is turned off in the system. Its place is one number, Slide: 0 is the album, 1 the camera.
//
// The words give way to their icons while the bar has no room for them beside the search and a stretch to drag the window by.
// ============================================================
namespace KillerShot.Shell;

public partial class MainWindow
{
    private static readonly DependencyProperty SlideProperty = DependencyProperty.Register("Slide", typeof(double), typeof(MainWindow),
        new PropertyMetadata(0.0, (window, _) => ((MainWindow)window).PlaceSideThumb()));

    private const double TitleFileMaxWidth = 420;
    private bool _sideOnCamera;      // the side the thumb is on, or on its way to
    private double _sideWithWords;  // how wide the switch is with its words, 0 until it is measured

    private void InitSideSwitch()
    {
        AlbumSide.IsChecked = true;
        DressSideSwitch();
        SideOptions.SizeChanged += (_, _) => PlaceSideThumb();
        TitleSearchSlot.SizeChanged += (_, _) => FitSideSwitch();
        Loaded += (_, _) => MeasureSideSwitch();
        ThemeManager.ThemeChanged += RefreshSideSwitch;
        LocaleManager.LocaleChanged += RefreshSideSwitch;
        Closed += (_, _) =>
        {
            ThemeManager.ThemeChanged -= RefreshSideSwitch;
            LocaleManager.LocaleChanged -= RefreshSideSwitch;
        };
    }

    // The new font or words are laid out before the switch is measured.
    private void RefreshSideSwitch()
    {
        DressSideSwitch();
        Dispatcher.BeginInvoke(new Action(MeasureSideSwitch), DispatcherPriority.Loaded);
    }

    /// <summary>A side was taken, by a click, a key or a screen reader, which chooses it without a click. The switch also
    /// follows the page (SyncSideSwitch), and then there is nothing left to do.</summary>
    private void Side_Checked(object sender, RoutedEventArgs e)
    {
        bool camera = sender == CameraSide;
        if (camera == _scenesShown) return;
        if (camera) ShowScenes();
        else LeaveScenes();
    }

    /// <summary>F10.</summary>
    private void SwitchSide()
    {
        if (!LeaveScenes()) ShowScenes();
    }

    /// <summary>Puts the thumb on the side that shows. Part of SyncSceneChrome, so it follows every way of changing sides.</summary>
    private void SyncSideSwitch()
    {
        (_scenesShown ? CameraSide : AlbumSide).IsChecked = true;
        // F10 goes to the side that isn't showing, so only that one's tooltip has it.
        AlbumSide.ToolTip = RailTip("Str_Side_Album", _scenesShown ? "F10" : null);
        CameraSide.ToolTip = RailTip("Str_Side_Camera", _scenesShown ? null : "F10");
        if (_sideOnCamera == _scenesShown) return;
        _sideOnCamera = _scenesShown;
        // After the page's own layout, which can take longer than the whole slide the first time and would swallow it.
        if (IsLoaded && SystemParameters.ClientAreaAnimation) Dispatcher.BeginInvoke(new Action(SlideSideThumb), DispatcherPriority.Loaded);
        else
        {
            this.BeginAnimation(SlideProperty, null);
            SetValue(SlideProperty, _sideOnCamera ? 1.0 : 0.0);
        }
    }

    private void SlideSideThumb()
    {
        double from = (double)GetValue(SlideProperty)!, to = _sideOnCamera ? 1 : 0;
        SetValue(SlideProperty, to);
        this.BeginAnimation(SlideProperty, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(200))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop,
        });
    }

    private void PlaceSideThumb()
    {
        double at = (double)GetValue(SlideProperty)!, album = AlbumSide.ActualWidth, camera = CameraSide.ActualWidth;
        double left = album * at, width = album + (camera - album) * at;
        SideThumb.Margin = new Thickness(left, 0, 0, 0);
        SideThumb.Width = width;
        SideCaptions.Clip = new RectangleGeometry(new Rect(left, 0, width, SideSwitch.Height));
    }

    /// <summary>98SE has a sunken gray track with a raised gray button in it. Every other theme has the search field's
    /// track and the selection's color.</summary>
    private void DressSideSwitch()
    {
        bool classic = ThemeManager.Current == Services.Theme.SE98;
        SideSwitch.Height = classic ? 18 : 23;
        SideSwitch.Margin = new Thickness(classic ? 10 : 14, 0, 4, 0);
        if (classic) SideSwitch.Background = new SolidColorBrush(Color.FromRgb(0x9f, 0x9f, 0x9f));
        else SideSwitch.SetResourceReference(Border.BackgroundProperty, "SearchFieldBrush");
        SideSwitch.SetResourceReference(Border.BorderBrushProperty, classic ? "PaneBevelDarkBrush" : "InputEdgeBrush");
        SideThumb.SetResourceReference(Border.BackgroundProperty, classic ? "SurfaceBrush" : "SelectionBg");
        SideThumbGrain.Visibility = classic ? Visibility.Collapsed : Visibility.Visible;
        var corner = TryFindResource("ControlCornerRadius") is CornerRadius r ? r : new CornerRadius(0);
        SideSwitch.CornerRadius = corner;
        SideThumb.CornerRadius = SideThumbGrain.CornerRadius = new CornerRadius(Math.Max(0, corner.TopLeft - 1));
        foreach (var text in new[] { AlbumSideGlyphOn, AlbumSideTextOn, CameraSideGlyphOn, CameraSideTextOn })
            text.SetResourceReference(TextBlock.ForegroundProperty, classic ? "TextBrush" : "SelectionFg");
        foreach (var side in new[] { AlbumSide, CameraSide })
            if (classic) side.SetResourceReference(ForegroundProperty, "TextBrush");
            else side.ClearValue(ForegroundProperty);
        foreach (var words in new[] { AlbumSideText, CameraSideText, AlbumSideTextOn, CameraSideTextOn }) words.FontSize = classic ? 11 : 13;
    }

    private void MeasureSideSwitch()
    {
        SayOnSideSwitch(true);
        ForgetSize(SideSwitch);
        SideSwitch.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        _sideWithWords = SideSwitch.DesiredSize.Width;
        FitSideSwitch();
    }

    private void SayOnSideSwitch(bool words)
    {
        foreach (var text in new[] { AlbumSideText, CameraSideText, AlbumSideTextOn, CameraSideTextOn })
            text.Visibility = words ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Words or icons, and what is left for the search field and the open picture's name.</summary>
    private void FitSideSwitch()
    {
        double room = TitleSearchSlot.ActualWidth;
        if (_sideWithWords <= 0 || room <= 0) return;
        double before = TitleSearch.Margin.Left, search = _titleSearchExpanded ? TitleSearchFieldWidth : TitleSearchIconWidth;
        SayOnSideSwitch(_sideWithWords + before + TitleSearchIconWidth + TitleTabGrab <= room && _sideWithWords + before + search <= room);
        ForgetSize(SideSwitch);
        SideSwitch.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double left = room - SideSwitch.DesiredSize.Width - before;
        TitleSearch.MaxWidth = Math.Max(TitleSearchIconWidth, left);
        var name = TryFindResource("FileNameMargin") is Thickness margin ? margin.Left + margin.Right : 0;
        TitleFileLabel.MaxWidth = PlainTitleFileLabel.MaxWidth = Math.Clamp(left - search - name, 0, TitleFileMaxWidth);
    }
}
