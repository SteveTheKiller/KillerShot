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
// and jumps while animations are off. Its place is one number, Slide: 0 is the album, 1 the camera.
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
        if (IsLoaded && Controls.Anim.Enabled) Dispatcher.BeginInvoke(new Action(SlideSideThumb), DispatcherPriority.Loaded);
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
        this.BeginAnimation(SlideProperty, new DoubleAnimation(from, to, Controls.Anim.Length(Controls.Anim.SlideMs))
        {
            EasingFunction = Controls.Anim.SlideEase, FillBehavior = FillBehavior.Stop,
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

    /// <summary>98SE has two window buttons side by side, as tall as the ones at the other end of the bar, and the side
    /// that's on is pressed in with the light checkered face of a pressed taskbar button. Nothing slides there. Every other
    /// theme has the search field's track and the selection's color.</summary>
    private void DressSideSwitch()
    {
        bool classic = ThemeManager.Current == Services.Theme.SE98;
        SideSwitch.Height = classic && TryFindResource("CaptionButtonHeight") is double tall ? tall : 23;
        SideSwitch.Margin = new Thickness(classic ? 10 : 14, 0, 4, 0);
        SideSwitch.BorderThickness = SideInside.Margin = new Thickness(classic ? 0 : 1);
        SideSwitch.SetResourceReference(Border.BackgroundProperty, "SearchFieldBrush");
        SideSwitch.SetResourceReference(Border.BorderBrushProperty, "InputEdgeBrush");
        SideThumb.SetResourceReference(Border.BackgroundProperty, "SelectionBg");
        SideThumb.Visibility = SideCaptions.Visibility = classic ? Visibility.Collapsed : Visibility.Visible;
        SideSwitch.Resources["SideFace"] = classic && TryFindResource("CaptionButtonBrush") is Brush face ? face : Brushes.Transparent;
        SideSwitch.Resources["SideOnFace"] = classic && TryFindResource("ScrollTrackBrush") is Brush pressed ? pressed : Brushes.Transparent;
        SideSwitch.Resources["SideOnShift"] = classic ? new Thickness(1, 1, -1, -1) : new Thickness(0);
        var corner = TryFindResource("ControlCornerRadius") is CornerRadius r ? r : new CornerRadius(0);
        SideSwitch.CornerRadius = corner;
        SideThumb.CornerRadius = SideThumbGrain.CornerRadius = new CornerRadius(Math.Max(0, corner.TopLeft - 1));
        foreach (var text in new[] { AlbumSideGlyphOn, AlbumSideTextOn, CameraSideGlyphOn, CameraSideTextOn })
            text.SetResourceReference(TextBlock.ForegroundProperty, "SelectionFg");
        foreach (var side in new[] { AlbumSide, CameraSide })
        {
            if (classic) side.SetResourceReference(ForegroundProperty, "TextBrush");
            else side.ClearValue(ForegroundProperty);
            RingSide(side, classic);
        }
        foreach (var words in new[] { AlbumSideText, CameraSideText, AlbumSideTextOn, CameraSideTextOn }) words.FontSize = classic ? 11 : 13;
    }

    // The keyboard's dots go inside the button in 98SE, as Windows 98 has them. Around it they are navy on the navy bar.
#if NET48 || WINDOWS
    private static readonly Style SideRing = RingInside();

    private static Style RingInside()
    {
        var ring = new FrameworkElementFactory(typeof(KillerFamily.Accessibility.FocusRing));
        ring.SetValue(MarginProperty, new Thickness(2));
        var style = new Style(typeof(Control));
        style.Setters.Add(new Setter(TemplateProperty, new ControlTemplate(typeof(Control)) { VisualTree = ring }));
        style.Seal();
        return style;
    }

    private static void RingSide(RadioButton side, bool inside)
    {
        if (inside) side.FocusVisualStyle = SideRing;
        else if (side.FocusVisualStyle == SideRing)
        {
            side.ClearValue(FocusVisualStyleProperty);
            KillerFamily.Accessibility.AccessibleControls.Prepare(side);
        }
    }
#else
    private static void RingSide(RadioButton side, bool inside) => KillerFamily.Compat.Wpf.SetRing(side, inside ? new Thickness(2) : null);
#endif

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
        // The stretch to drag by is for the hand, so it stays the same on the screen in a larger bar.
        double grab = TitleTabGrab / Math.Max(1, TitleBarScale);
        SayOnSideSwitch(_sideWithWords + before + TitleSearchIconWidth + grab <= room &&_sideWithWords + before + search <= room);
        ForgetSize(SideSwitch);
        SideSwitch.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double left = room - SideSwitch.DesiredSize.Width - before;
        TitleSearch.MaxWidth = Math.Max(TitleSearchIconWidth, left);
        var name = TryFindResource("FileNameMargin") is Thickness margin ? margin.Left + margin.Right : 0;
        TitleFileLabel.MaxWidth = PlainTitleFileLabel.MaxWidth = Math.Clamp(left - search - name, 0, TitleFileMaxWidth);
    }
}
