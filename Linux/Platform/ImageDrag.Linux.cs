using System.Collections.Specialized;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Avalonia.Threading;
using KillerShot.Controls;

namespace KillerShot.Services;

/// <summary>
/// The Linux half of ImageDrag: pictures and files leave the app through Avalonia's drag instead of
/// OLE. A picture goes as its exported PNG file and as a bitmap, so a file manager and an image
/// editor both take it. The drag waits in a nested frame, the way OLE's own loop does on Windows,
/// so the callers still see a finished drag and can keep or delete the export.
/// </summary>
internal static partial class ImageDrag
{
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

    /// <summary>Runs the drag from the press that began it and waits for the drop.</summary>
    private static DragDropEffects Drag(DataObject data)
    {
        var top = Avalonia.Application.Current?.ApplicationLifetime
            is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime { MainWindow: { } window } ? window : null;
        var drag = KillerFamily.Compat.PointerCapture.DragFromLastPress(data.ToTransfer(top?.StorageProvider), DragDropEffects.Copy);
        if (drag == null) return DragDropEffects.None;
        if (!drag.IsCompleted)
        {
            var frame = new DispatcherFrame();
            drag.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
            Dispatcher.UIThread.PushFrame(frame);
        }
        return drag.IsCompletedSuccessfully ? drag.Result : DragDropEffects.None;
    }
}
