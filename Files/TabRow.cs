using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using KillerShot.Controls;

namespace KillerShot.Files;

/// <summary>
/// The row of Files tabs: all equally wide, and where the row leans after its page (Shell/TitleBarTabs.cs), each in its own place.
/// The lean is given to a tab's holder here, where the row lays it out. A tab that moves or comes back into the row gets a new holder.
/// </summary>
public sealed class TabRow : UniformGrid
{
    private static KillerFamily.Windowing.LeaningTab? LeanOf(UIElement tab) => ((tab as FrameworkElement)?.DataContext as FilesTab)?.Lean;

    protected override Size MeasureOverride(Size room)
    {
        bool leans = false;
        foreach (UIElement tab in Children)
        {
            var lean = LeanOf(tab);
            leans |= lean is not null;
            if (!ReferenceEquals(CutTab.GetLean(tab), lean)) CutTab.SetLean(tab, lean);
        }
        if (!leans) return base.MeasureOverride(room);
        double wide = 0, tall = 0;
        foreach (UIElement tab in Children)
        {
            double own = LeanOf(tab)?.Width ?? 0;
            tab.Measure(new Size(own, room.Height));
            wide += own;
            tall = Math.Max(tall, tab.DesiredSize.Height);
        }
        return new Size(wide, tall);
    }

    protected override Size ArrangeOverride(Size size)
    {
        double? first = null;
        foreach (UIElement tab in Children)
        {
            if (LeanOf(tab) is not { } lean) continue;
            first ??= lean.Left;
            tab.Arrange(new Rect(lean.Left - first.Value, 0, lean.Width, size.Height));
        }
        return first is null ? base.ArrangeOverride(size) : size;
    }
}
