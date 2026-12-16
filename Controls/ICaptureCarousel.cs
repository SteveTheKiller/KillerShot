using KillerShot.Services;

namespace KillerShot.Controls;

/// <summary>What the carousel peers need from Cover Flow.</summary>
internal interface ICaptureCarousel
{
    IReadOnlyList<CaptureItem> Items { get; }
    int SelectedIndex { get; set; }
    Func<CaptureItem, string>? Describe { get; }
    /// <summary>Opens the item, as Enter or a click on the current card does.</summary>
    void Activate(CaptureItem item);
}
