using ComDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace KillerShot.Services;

/// <summary>On Windows this hands the shell a picture to show under the pointer while a file is
/// dragged. Linux desktops draw their own drag picture from the drag source, so there is nothing to
/// hand over: Attach gives no helper and the drag goes ahead without one.</summary>
internal static class DragImage
{
    public static DragSourceHelper? Attach(ComDataObject data, ImageSource? icon, int size = 48, double opacity = 0.5) => null;

    public sealed class DragSourceHelper : IDisposable
    {
        private DragSourceHelper() { }
        public void Dispose() { }
    }
}

/// <summary>The drop side of the same Windows helper, which draws the dragged picture over a drop
/// target. On Linux the desktop draws it, so every call here is a no-op.</summary>
internal sealed class DropTargetHelper : IDisposable
{
    public bool Enter(IntPtr hwnd, ComDataObject data, Point screenPt, int effect) => false;
    public void Over(Point screenPt, int effect) { }
    public void Drop(ComDataObject data, Point screenPt, int effect) { }
    public void Leave() { }
    public void Dispose() { }
}
