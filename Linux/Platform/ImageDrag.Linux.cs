using System.Collections.Specialized;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Avalonia.Input;
using KillerShot.Controls;

namespace KillerShot.Services;

/// <summary>
/// The Linux half of ImageDrag: pictures and files leave the app through Avalonia's drag instead of
/// OLE. A picture goes as its exported PNG file and as a bitmap, so a file manager and an image
/// editor both take it. DragDrop.DoDragDrop waits for the drop (Linux/Platform/DataObject.Linux.cs),
/// so the callers still see a finished drag and can keep or delete the export.
/// </summary>
internal static partial class ImageDrag
{
    static partial void SecureRoot() => ImageOpenRequests.MakePrivateFolder(ExportRoot);

    /// <summary>2.0.1 and earlier left these pictures in the shared temp folder, open to every account. The folder is closed
    /// to the others first, which fails if it is another account's or a link, and then what is a day old goes.</summary>
    static partial void ReclaimEarlier()
    {
        string root = Path.Combine(Path.GetTempPath(), "KillerShot-Drag");
        try
        {
            if (!Directory.Exists(root)) return;
            ImageOpenRequests.MakePrivateFolder(root);
            Reclaim(root);
            if (!Directory.EnumerateFileSystemEntries(root).Any()) Directory.Delete(root);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    internal static void Start(BitmapSource image)
    {
        if (Active) return;
        string path = ExportFile(image);
        var effect = DragDropEffects.None;
        var cursor = Mouse.OverrideCursor;
        try
        {
            Active = true;
            Mouse.OverrideCursor = DragCursors.Closed;
            BeginDropTracking();
            var data = new DataObject();
            data.SetFileDropList([path]);
            data.SetImage(image);
            effect = Drag(data);
        }
        finally
        {
            Mouse.OverrideCursor = cursor;
            Active = false;
            if (!KeepExport((int)effect)) try { File.Delete(path); } catch (IOException) { }
        }
    }

    /// <summary>Drags an existing file. Avalonia draws its own drag feedback, so the preview the
    /// Windows shell shows under the pointer has no Linux counterpart.</summary>
    internal static void StartFile(string path, BitmapSource? preview)
    {
        if (Active) return;
        var cursor = Mouse.OverrideCursor;
        try
        {
            Active = true;
            Mouse.OverrideCursor = DragCursors.Closed;
            var data = new DataObject();
            data.SetFileDropList([path]);
            Drag(data);
        }
        finally
        {
            Mouse.OverrideCursor = cursor;
            Active = false;
        }
    }

    /// <summary>Lets go of the pointer, as Mouse.Capture(null) does on Windows, so an owner that took
    /// it for the press does not hold it through the drag, then drags and waits for the drop.</summary>
    private static DragDropEffects Drag(DataObject data)
    {
        if (KillerFamily.Compat.PointerCapture.Last?.Pointer is { Captured: not null } pointer) pointer.Capture(null);
        var top = Avalonia.Application.Current?.ApplicationLifetime
            is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime { MainWindow: { } window } ? window : null;
        return DragDrop.DoDragDrop(top!, data, DragDropEffects.Copy);
    }
}
