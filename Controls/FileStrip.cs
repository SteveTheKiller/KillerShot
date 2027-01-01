using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace KillerShot.Controls
{
    /// <summary>The strip behind one row of the Files view with columns (kit RowStrip). Every second one has the quiet tint of the kit's
    /// file window, and the color of the pointer or the selection goes first. It counts its own place, because WPF's AlternationIndex counts
    /// from whatever row was made first, so after a jump down the list the tints would be on the rows beside theirs.</summary>
    public sealed class FileStrip : RowStrip
    {
        public FileStrip()
        {
            Background = Brushes.Transparent;
            this.SetResourceReference(StripeProperty, "FileRowAltBrush");
            DataContextChanged += (_, _) => Count();
            LayoutUpdated += (_, _) => Count();   // after sorting, or when a file comes or goes
        }

        /// <summary>The color while the pointer is on the row or it is selected.</summary>
        public static readonly DependencyProperty LitProperty = DependencyProperty.Register(
            nameof(Lit), typeof(Brush), typeof(FileStrip), new PropertyMetadata(null, (d, _) => (d as FileStrip)?.Paint()));
        public Brush? Lit { get => GetValue(LitProperty) as Brush; set => SetValue(LitProperty, value); }

        private static readonly DependencyProperty StripeProperty = DependencyProperty.Register(
            "Stripe", typeof(object), typeof(FileStrip), new PropertyMetadata(null, (d, _) => (d as FileStrip)?.Paint()));

        private void Paint() => Background = Lit ?? (Row % 2 == 1 ? GetValue(StripeProperty) as Brush : null) ?? Brushes.Transparent;

        private void Count()
        {
            for (DependencyObject? at = VisualTreeHelper.GetParent(this); at is not null; at = VisualTreeHelper.GetParent(at))
            {
                if (at is not ListBoxItem row) continue;
                int place = ItemsControl.ItemsControlFromItemContainer(row)?.ItemContainerGenerator.IndexFromContainer(row) ?? -1;
                if (place < 0 || place == Row) return;
                Row = place;
                Paint();
                return;
            }
        }
    }
}
