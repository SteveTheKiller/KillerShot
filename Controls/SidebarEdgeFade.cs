using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace KillerShot.Controls
{
    // App-owned sidebar behavior. Masks only visible content and follows the live theme.
    // As long and as strong as the fade of KillerPDF's page list, and it grows with what lies past the edge.
    internal static class SidebarEdgeFade
    {
        private const double StartLength = 18, EndLength = 22;

        private static readonly DependencyProperty StrengthProperty =
            DependencyProperty.RegisterAttached("Strength", typeof(double), typeof(SidebarEdgeFade),
                new PropertyMetadata(1d, (sender, _) => Update((FrameworkElement)sender)));

        internal static void Attach(FrameworkElement host)
        {
            host.SetResourceReference(StrengthProperty, "EdgeFadeOpacity");
            host.Loaded += (_, _) => Update(host);
            host.SizeChanged += (_, _) => Update(host);
            host.IsVisibleChanged += (_, _) => Update(host);
            host.AddHandler(ScrollViewer.ScrollChangedEvent,
                new ScrollChangedEventHandler((_, args) =>
                {
                    var scroll = host as ScrollViewer ?? Find<ScrollViewer>(host);
                    if (ReferenceEquals(args.OriginalSource, scroll)) Update(host);
                }));
        }

        private static void Update(FrameworkElement host)
        {
            var scroll = host as ScrollViewer ?? Find<ScrollViewer>(host);
            if (scroll?.Template?.FindName("PART_ScrollContentPresenter", scroll)
                    is not ScrollContentPresenter viewport) return;
            double strength = Math.Max(0, Math.Min(1, host.GetValue(StrengthProperty) is double set ? set : 1));
            // A list that goes on sideways fades at its left and right ends.
            bool across = scroll.ScrollableHeight <= 0.5 && scroll.ScrollableWidth > 0.5;
            double length = across ? viewport.ActualWidth : viewport.ActualHeight;
            // Some lists count in rows and not in pixels. The part in view says how long one is.
            double unit = (across ? scroll.ViewportWidth : scroll.ViewportHeight) is > 0 and var seen ? length / seen : 1;
            double offset = (across ? scroll.HorizontalOffset : scroll.VerticalOffset) * unit;
            double after = (across ? scroll.ScrollableWidth : scroll.ScrollableHeight) * unit - offset;
            double start = offset > 0.5 ? strength * Math.Min(1, offset / StartLength) : 0;
            double end = after > 0.5 ? strength * Math.Min(1, after / EndLength) : 0;
            if (length <= 1 || (start <= 0 && end <= 0))
            {
                viewport.OpacityMask = null;
                return;
            }

            // Relative brush bounds include off-screen rows. Absolute coordinates keep the
            // gradient on the viewport while leaving the sibling scrollbars untouched.
            static Color Kept(double faded) => Color.FromArgb((byte)Math.Round(255 * (1 - faded)), 0, 0, 0);
            var mask = new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                StartPoint = KillerShot.Services.GradientPoint.Px(0, 0),
                EndPoint = KillerShot.Services.GradientPoint.Px(across ? length : 0, across ? 0 : length)
            };
            mask.GradientStops.Add(new GradientStop(Kept(start), 0));
            mask.GradientStops.Add(new GradientStop(Colors.Black, Math.Min(0.45, StartLength / length)));
            mask.GradientStops.Add(new GradientStop(Colors.Black, Math.Max(0.5, 1 - EndLength / length)));
            mask.GradientStops.Add(new GradientStop(Kept(end), 1));
            mask.Freeze();
            viewport.OpacityMask = mask;
        }

        private static T? Find<T>(DependencyObject root) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is T found) return found;
                if (Find<T>(child) is T nested) return nested;
            }
            return null;
        }
    }
}
