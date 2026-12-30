using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace KillerShot.Shell;

// The collection list's WPF look: its runtime-parsed templates, virtualization and the tooltip
// service's hold. The list's rows, cards and previews are shared in CollectionBrowser.cs; the Linux
// build draws the same look in Linux/Platform/CollectionBrowser.Linux.cs.
internal sealed partial class CollectionBrowser
{
    private void ApplyLook()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ListBox">
                <Border Background="{TemplateBinding Background}" ClipToBounds="False">
                    <ScrollViewer x:Name="PART_ScrollViewer" Focusable="False" ClipToBounds="False" CanContentScroll="True" HorizontalScrollBarVisibility="Disabled" VerticalScrollBarVisibility="Auto">
                        <ScrollViewer.Template><ControlTemplate TargetType="ScrollViewer">
                            <Grid ClipToBounds="False">
                                <Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
                                <ScrollContentPresenter x:Name="PART_ScrollContentPresenter" Grid.Column="0"
                                    Content="{TemplateBinding Content}" ContentTemplate="{TemplateBinding ContentTemplate}" CanContentScroll="{TemplateBinding CanContentScroll}"/>
                                <ScrollBar x:Name="PART_VerticalScrollBar" Grid.Column="1" Panel.ZIndex="10" Orientation="Vertical" Cursor="Arrow"
                                    Minimum="0" Maximum="{TemplateBinding ScrollableHeight}" ViewportSize="{TemplateBinding ViewportHeight}"
                                    Value="{Binding VerticalOffset, Mode=OneWay, RelativeSource={RelativeSource TemplatedParent}}"
                                    Visibility="{TemplateBinding ComputedVerticalScrollBarVisibility}"/>
                            </Grid>
                        </ControlTemplate></ScrollViewer.Template>
                        <!-- The gutters sit inside the viewport, which clips: pile photos reach a few
                             pixels past their card and stay whole there, at the top as at the sides.
                             The top is 5: with the row's 2px margin and 5px padding that is the 12px a
                             pile photo can reach above its preview, and no more, so the first card starts
                             close to the Files tabs. -->
                        <ItemsPresenter Margin="8,5,8,0"/>
                    </ScrollViewer>
                </Border>
            </ControlTemplate>
            """);
        ScrollViewer.SetHorizontalScrollBarVisibility(this, ScrollBarVisibility.Disabled);
        VirtualizingPanel.SetIsVirtualizing(this, true);
        VirtualizingPanel.SetVirtualizationMode(this, VirtualizationMode.Recycling);
        // Pixel scrolling, as in the capture grid and KillerShell's folder tree. Item scrolling counts
        // whole cards, so the bar ran on past the last card into empty sidebar.
        VirtualizingPanel.SetScrollUnit(this, ScrollUnit.Pixel);
        ItemTemplate = (DataTemplate)System.Windows.Markup.XamlReader.Parse("""
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                          xmlns:s="clr-namespace:KillerShot.Shell;assembly=KillerShot">
                <s:CollectionPreview/>
            </DataTemplate>
            """);
        ItemContainerStyle = RowStyle();
    }

    /// <summary>Gives a list the sidebar's rows. The scenes use it too.</summary>
    internal static void UseRowStyle(ItemsControl list) => list.ItemContainerStyle = RowStyle();

    /// <summary>The sidebar's rows: hover, grain and the selection fill.</summary>
    private static Style RowStyle() => (Style)System.Windows.Markup.XamlReader.Parse("""
            <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                   xmlns:c="clr-namespace:KillerShot.Controls;assembly=KillerShot" TargetType="ListBoxItem">
                <Setter Property="HorizontalContentAlignment" Value="Stretch"/>
                <Setter Property="Padding" Value="5"/>
                <Setter Property="Margin" Value="0,2"/>
                <Setter Property="Cursor" Value="Hand"/>
                <Setter Property="Foreground" Value="{DynamicResource TextBrush}"/>
                <Setter Property="AutomationProperties.Name" Value="{Binding AccessibleName}"/>
                <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ListBoxItem">
                    <Grid>
                        <Border x:Name="row" Background="Transparent" CornerRadius="{DynamicResource ControlCornerRadius}"/>
                        <!-- Grain over the hover fill, under the row's content, as on menu rows and card tiles. -->
                        <Border x:Name="RowGrain" IsHitTestVisible="False" Visibility="Collapsed" CornerRadius="{DynamicResource ControlCornerRadius}"
                                Background="{DynamicResource GrainTileBrush}" Opacity="{DynamicResource GrainOpacity}"/>
                        <ContentPresenter x:Name="content" Margin="{TemplateBinding Padding}"/>
                    </Grid>
                    <ControlTemplate.Triggers>
                        <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="row" Property="Background" Value="{DynamicResource RowHoverBrush}"/><Setter TargetName="RowGrain" Property="Visibility" Value="Visible"/></Trigger>
                        <Trigger Property="c:DropHighlight.IsActive" Value="True"><Setter TargetName="row" Property="Background" Value="{DynamicResource RowHoverBrush}"/></Trigger>
                        <Trigger Property="IsSelected" Value="True"><Setter TargetName="row" Property="Background" Value="{DynamicResource SelectionBg}"/><Setter Property="Foreground" Value="{DynamicResource SelectionFg}"/></Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate></Setter.Value></Setter>
            </Style>
            """);

    /// <summary>The pointer stays on the tile while its card is open, so the tile's tooltip would
    /// open again on top of the card's header. Tooltips under the row stay off until the card closes.</summary>
    private static void HoldToolTips(ListBoxItem row, ContextMenu menu)
    {
        var held = new List<DependencyObject>();
        void Walk(DependencyObject node)
        {
            if (node is FrameworkElement { ToolTip: not null } tipped && ToolTipService.GetIsEnabled(tipped))
            {
                ToolTipService.SetIsEnabled(tipped, false);
                held.Add(tipped);
            }
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) Walk(VisualTreeHelper.GetChild(node, i));
        }
        Walk(row);
        if (held.Count == 0) return;
        // A tooltip that opened while the pointer rested on the tile stays up behind a card opened in code, since
        // only a real right-click tells the tooltip service to close it.
        foreach (var source in PresentationSource.CurrentSources.OfType<System.Windows.Interop.HwndSource>().ToList())
        {
            var root = source.RootVisual;
            var tip = root as ToolTip ?? (root != null && VisualTreeHelper.GetChildrenCount(root) > 0 ? VisualTreeHelper.GetChild(root, 0) as ToolTip : null);
            if (tip is { IsOpen: true, PlacementTarget: { } target } && held.Contains(target)) tip.IsOpen = false;
        }
        // A tooltip whose hover delay was already running when the card opened in code still shows on top of
        // it, since turning the tooltip off does not stop a pending one. Its opening is refused instead.
        static void Refuse(object sender, ToolTipEventArgs e) => e.Handled = true;
        foreach (var element in held.OfType<FrameworkElement>()) element.ToolTipOpening += Refuse;
        void Release(object? sender, RoutedEventArgs e)
        {
            menu.Closed -= Release;
            foreach (var element in held)
            {
                element.ClearValue(ToolTipService.IsEnabledProperty);
                if (element is FrameworkElement framework) framework.ToolTipOpening -= Refuse;
            }
        }
        menu.Closed += Release;
    }
}

public sealed partial class CollectionPreview
{
    private static readonly DependencyProperty RowPickedProperty = DependencyProperty.Register("RowPicked", typeof(bool), typeof(CollectionPreview),
        new PropertyMetadata(false, (preview, e) => ((CollectionPreview)preview)._stroke.Picked = (bool)e.NewValue));
    private Border? _wash;

    /// <summary>A stroke behind the name needs neither the card nor its selection wash.</summary>
    private void PaintLabel()
    {
        if (_stroke.On) _label.Background = Brushes.Transparent;
        else _label.ClearValue(Border.BackgroundProperty);
        _wash!.Visibility = _stroke.On ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>The pile's plain name card: the background ring, and the selection wash inside it when
    /// the row is selected.</summary>
    private void StyleLabel(Border selectionWash)
    {
        _wash = selectionWash;
        SetBinding(RowPickedProperty, new Binding("IsSelected") { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(ListBoxItem), 1), FallbackValue = false });
        selectionWash.Style = (Style)System.Windows.Markup.XamlReader.Parse("""
            <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="Border">
                <Style.Triggers>
                    <MultiDataTrigger><MultiDataTrigger.Conditions>
                        <Condition Binding="{Binding Style}" Value="pile"/>
                        <Condition Binding="{Binding IsSelected, RelativeSource={RelativeSource AncestorType=ListBoxItem}}" Value="True"/>
                    </MultiDataTrigger.Conditions><Setter Property="Background" Value="{DynamicResource SelectionBg}"/></MultiDataTrigger>
                </Style.Triggers>
            </Style>
            """);
        _label.Style = (Style)System.Windows.Markup.XamlReader.Parse("""
            <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="Border">
                <Style.Triggers>
                    <DataTrigger Binding="{Binding Style}" Value="pile">
                        <Setter Property="Background" Value="{DynamicResource BackgroundBrush}"/>
                        <!-- A 1px ring of the background around the selection wash; the text keeps its
                             room inside the wash (Refresh pads the captions). -->
                        <Setter Property="Padding" Value="1"/>
                    </DataTrigger>
                </Style.Triggers>
            </Style>
            """);
    }

    private void SetTip(string text) => ToolTip = text;

    /// <summary>Has the row read its new name out, after a language change.</summary>
    private static void RenameRow(ListBoxItem row, CollectionChoice choice) =>
        row.GetBindingExpression(AutomationProperties.NameProperty)?.UpdateTarget();

    private static void TipFromResource(Button button, string key) => button.SetResourceReference(ToolTipProperty, key);

    private static void TurnAboutCenter(Border frame, double angle)
    {
        frame.RenderTransformOrigin = new Point(.5, .5);
        frame.RenderTransform = new RotateTransform(angle);
    }
}
