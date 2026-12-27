using System.Collections.Specialized;
using System.Runtime.CompilerServices;
using System.Windows;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace System.Windows
{
    /// <summary>WPF's data object, as far as KillerShot reads and writes one: files, a picture,
    /// text, the shell's drop effect hints, and in-process objects keyed by type.</summary>
    public interface IDataObject
    {
        object? GetData(string format);
        object? GetData(Type format);
        bool GetDataPresent(string format);
        bool GetDataPresent(Type format);
        void SetData(string format, object data);
        void SetData(string format, object data, bool autoConvert);
        void SetData(object data);
    }

    public static class DataFormats
    {
        public const string FileDrop = "FileDrop";
        public const string Bitmap = "Bitmap";
        public const string Text = "Text";
        public const string UnicodeText = "UnicodeText";
    }

    [Flags]
    public enum DragDropKeyStates
    {
        None = 0, LeftMouseButton = 1, RightMouseButton = 2, ShiftKey = 4, ControlKey = 8, MiddleMouseButton = 16, AltKey = 32,
    }

    /// <summary>
    /// A data object that holds its formats in memory. On Linux the clipboard and drag and drop
    /// speak Avalonia's IDataTransfer, so this one is filled from a transfer when something arrives
    /// and turned into one when KillerShot hands something over. Only files, a bitmap, text and
    /// in-process objects cross, and "Preferred DropEffect" as the marks Linux file managers use
    /// to tell a cut from a copy.
    /// </summary>
    public class DataObject : IDataObject
    {
        private readonly Dictionary<string, object> _formats = new(StringComparer.OrdinalIgnoreCase);
        private readonly IDataTransfer? _transfer;

        // In-process objects, by their format's type name, so a drag inside the app carries them.
        private readonly HashSet<string> _typed = new(StringComparer.Ordinal);

        public DataObject() { }
        public DataObject(object data) => SetData(data);
        public DataObject(Type format, object data) { _formats[format.FullName!] = data; _typed.Add(format.FullName!); }
        internal DataObject(IDataTransfer transfer) => _transfer = transfer;

        public object? GetData(string format)
        {
            if (_formats.TryGetValue(format, out var held)) return held;
            if (_transfer is not { } transfer) return null;
            object? read = format switch
            {
                DataFormats.FileDrop => Paths(transfer.TryGetFiles()),
                DataFormats.Bitmap => transfer.TryGetBitmap(),
                DataFormats.Text or DataFormats.UnicodeText => transfer.TryGetText(),
                _ => null,
            };
            if (read != null) _formats[format] = read;
            return read;
        }

        public object? GetData(Type format)
            => _formats.TryGetValue(format.FullName!, out var held) ? held
                : _transfer?.TryGetValue(InProcess(format)) is { } value && format.IsInstanceOfType(value) ? value : null;

        /// <summary>Asks the transfer what it holds without reading it. A drop target asks this on
        /// every mouse move, and reading a picture to answer would decode it each time.</summary>
        public bool GetDataPresent(string format)
        {
            if (_formats.ContainsKey(format)) return true;
            if (_transfer is not { } transfer) return false;
            return format switch
            {
                DataFormats.FileDrop => transfer.Contains(DataFormat.File),
                DataFormats.Bitmap => transfer.Contains(DataFormat.Bitmap),
                DataFormats.Text or DataFormats.UnicodeText => transfer.Contains(DataFormat.Text),
                _ => false,
            };
        }
        public bool GetDataPresent(Type format) => GetData(format) != null;
        public void SetData(string format, object data) => _formats[format] = data;
        public void SetData(string format, object data, bool autoConvert) => _formats[format] = data;
        public void SetData(object data) { _formats[data.GetType().FullName!] = data; _typed.Add(data.GetType().FullName!); }
        public void SetImage(Avalonia.Media.Imaging.Bitmap image) => _formats[DataFormats.Bitmap] = image;
        public void SetText(string text) => _formats[DataFormats.UnicodeText] = text;
        public void SetFileDropList(StringCollection paths) => _formats[DataFormats.FileDrop] = paths.Cast<string>().ToArray();

        internal static DataFormat<object> InProcess(Type type) => DataFormat.CreateInProcessFormat<object>(type.FullName!);

        private static string[]? Paths(IStorageItem[]? items)
        {
            var paths = items?.Select(item => item.TryGetLocalPath()).OfType<string>().ToArray();
            return paths is { Length: > 0 } ? paths : null;
        }

        /// <summary>What this object holds, as a transfer for the clipboard. Files become storage
        /// items through the window's storage provider; a PNG stream becomes the bitmap when no
        /// bitmap was set.</summary>
        internal DataTransfer ToTransfer(IStorageProvider? storage)
        {
            var transfer = new DataTransfer();
            var item = new DataTransferItem();
            bool any = false;
            var image = _formats.GetValueOrDefault(DataFormats.Bitmap) as Avalonia.Media.Imaging.Bitmap;
            if (image == null && _formats.GetValueOrDefault("PNG") is Stream png)
            {
                png.Position = 0;
                image = new Avalonia.Media.Imaging.Bitmap(png);
            }
            if (image != null) { item.SetBitmap(image); any = true; }
            if ((_formats.GetValueOrDefault(DataFormats.UnicodeText) ?? _formats.GetValueOrDefault(DataFormats.Text)) is string text)
            {
                item.SetText(text);
                any = true;
            }
            foreach (string name in _typed)
                if (_formats.TryGetValue(name, out var value))
                {
                    item.Set(DataFormat.CreateInProcessFormat<object>(name), value);
                    any = true;
                }
            var paths = _formats.GetValueOrDefault(DataFormats.FileDrop) as string[] ?? [];
            if (paths.Length > 0 && _formats.GetValueOrDefault(DropEffect) is MemoryStream effect)
            {
                bool cut = (BitConverter.ToInt32(effect.ToArray()) & (int)DragDropEffects.Move) != 0;
                string list = string.Join('\n', paths.Select(path => new Uri(path).AbsoluteUri).Prepend(cut ? "cut" : "copy"));
                item.Set(GnomeFiles, System.Text.Encoding.UTF8.GetBytes(list));
                if (cut) item.Set(KdeCut, "1"u8.ToArray());
                any = true;
            }
            if (any) transfer.Add(item);
            if (storage != null)
                foreach (string path in paths)
                {
                    IStorageItem? found = Directory.Exists(path)
                        ? global::KillerShot.Transfers.Wait(storage.TryGetFolderFromPathAsync(path))
                        : global::KillerShot.Transfers.Wait(storage.TryGetFileFromPathAsync(path));
                    if (found != null) transfer.Add(DataTransferItem.CreateFile(found));
                }
            return transfer;
        }

        private static string? _holdFailed;
        private static long _holdFailedAt;

        /// <summary>Copies a finished capture or recording on GNOME with no KillerShot window in use (Cli.Linux.cs). False
        /// when this holds anything else, such as a list of files or a cut, which the copy that keeps it can't carry.
        /// A failure counts for the next second, because the caller tries up to ten times in a row.</summary>
        internal bool TryHoldForGnome()
        {
            var png = _formats.GetValueOrDefault("PNG") as MemoryStream;
            var files = _formats.GetValueOrDefault(DataFormats.FileDrop) as string[];
            if (png == null && (files is not { Length: 1 } || _formats.ContainsKey(DropEffect))) return false;
            if (_holdFailed == null || Environment.TickCount64 - _holdFailedAt >= 1000)
            {
                _holdFailed = global::KillerShot.Cli.Program.TryHoldForGnome(png?.ToArray(), _formats.GetValueOrDefault(DataFormats.UnicodeText) as string,
                    files?.FirstOrDefault(), out string? error) ? null : error ?? "";
                _holdFailedAt = Environment.TickCount64;
            }
            if (_holdFailed != null) throw new System.Runtime.InteropServices.ExternalException(_holdFailed);
            return true;
        }

        internal const string DropEffect = "Preferred DropEffect";
        // What GNOME's and KDE's file managers, and the ones that follow them, put beside the files.
        private static readonly DataFormat<byte[]> GnomeFiles = DataFormat.CreateBytesPlatformFormat("x-special/gnome-copied-files");
        private static readonly DataFormat<byte[]> KdeCut = DataFormat.CreateBytesPlatformFormat("application/x-kde-cutselection");

        /// <summary>Whether the files on the clipboard were cut, by this program or a file manager.</summary>
        internal static bool WasCut(IAsyncDataTransfer transfer)
            => global::KillerShot.Transfers.Wait(transfer.TryGetValueAsync(KdeCut)) is [(byte)'1', ..]
                || global::KillerShot.Transfers.Wait(transfer.TryGetValueAsync(GnomeFiles)) is { } list && list.AsSpan().StartsWith("cut"u8);
    }
}

namespace KillerShot
{
    /// <summary>The pieces of WPF's clipboard and drag events the shared files use, on Avalonia's.</summary>
    internal static class Transfers
    {
        private static readonly ConditionalWeakTable<DragEventArgs, StrongBox<DragDropEffects>> Allowed = [];
        private static readonly ConditionalWeakTable<DragEventArgs, DataObject> Wrapped = [];
        private static bool _dragging;

        /// <summary>Waits for the platform with the window still running, two seconds at most, the
        /// way the kit's Clipboard.GetText does. Another program can take its time to answer.</summary>
        internal static T? Wait<T>(Task<T> task)
        {
            if (!task.IsCompleted)
            {
                var frame = new DispatcherFrame();
                _ = Task.WhenAny(task, Task.Delay(2000)).ContinueWith(_ => frame.Continue = false);
                Dispatcher.UIThread.PushFrame(frame);
            }
            return task.IsCompletedSuccessfully ? task.Result : default;
        }

        private static TopLevel? Top => Avalonia.Application.Current?.ApplicationLifetime
            is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime { MainWindow: { } window } ? window : null;

        /// <summary>Whether the person is in one of KillerShot's windows.</summary>
        private static bool InUse => Avalonia.Application.Current?.ApplicationLifetime
            is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime life && life.Windows.Any(window => window.IsActive);

        extension(KillerFamily.Compat.Clipboard)
        {
            public static void SetDataObject(IDataObject data, bool copy)
            {
                if (data is not DataObject held) return;
                if (Cli.Program.HoldsForGnome && !InUse && held.TryHoldForGnome()) return;
                // As on Windows, a clipboard that can't be set is the caller's to report.
                if (Top is not { Clipboard: { } board } top) throw new System.Runtime.InteropServices.ExternalException("KillerShot has no clipboard on this desktop.");
                var transfer = held.ToTransfer(top.StorageProvider);
                // Files go out through the desktop's file service, which a session without one never answers for.
                if (transfer.Items.Count == 0 && held.GetDataPresent(DataFormats.FileDrop))
                    throw new System.Runtime.InteropServices.ExternalException("The desktop's file service did not answer.");
                if (Wait(board.SetDataAsync(transfer).ContinueWith(set => set.Exception?.GetBaseException())) is { } refused)
                    throw new System.Runtime.InteropServices.ExternalException(refused.Message, refused);
                if (copy) Wait(board.FlushAsync().ContinueWith(_ => true));
            }

            /// <summary>What is on the clipboard now: files, a picture and text are read at once,
            /// because the platform's transfer is only good while it is being read.</summary>
            public static IDataObject? GetDataObject()
            {
                if (Top is not { Clipboard: { } board }) return null;
                if (Wait(board.TryGetDataAsync()) is not { } transfer) return null;
                using (transfer)
                {
                    var data = new DataObject();
                    var files = Wait(transfer.TryGetFilesAsync())?.Select(item => item.TryGetLocalPath()).OfType<string>().ToArray();
                    if (files is { Length: > 0 })
                    {
                        data.SetData(DataFormats.FileDrop, files);
                        var effect = DataObject.WasCut(transfer) ? DragDropEffects.Move : DragDropEffects.Copy;
                        data.SetData(DataObject.DropEffect, new MemoryStream(BitConverter.GetBytes((int)effect)));
                    }
                    if (Wait(transfer.TryGetBitmapAsync()) is { } bitmap) data.SetImage(bitmap);
                    if (Wait(transfer.TryGetTextAsync()) is { } text) data.SetText(text);
                    return data;
                }
            }

            public static void SetFileDropList(StringCollection paths)
            {
                var data = new DataObject();
                data.SetFileDropList(paths);
                SetDataObject(data, true);
            }
        }

        extension(DragDrop)
        {
            /// <summary>Drags <paramref name="data"/> from the press that began the gesture and returns
            /// the drop's effect, as WPF does. Avalonia's drag is asynchronous, so the wait runs in a
            /// nested frame, the way OLE's own loop does on Windows: the window keeps drawing, and the
            /// caller only goes on once the drop has landed or the drag was called off.</summary>
            public static DragDropEffects DoDragDrop(DependencyObject source, object data, DragDropEffects allowed)
            {
                // Moves still arrive while the frame waits; WPF keeps them from starting a second drag.
                if (_dragging) return DragDropEffects.None;
                var held = data as DataObject ?? new DataObject(data);
                var storage = (TopLevel.GetTopLevel(source as Avalonia.Visual) ?? Top)?.StorageProvider;
                var drag = KillerFamily.Compat.PointerCapture.DragFromLastPress(held.ToTransfer(storage), allowed);
                if (drag == null) return DragDropEffects.None;
                _dragging = true;
                try
                {
                    if (!drag.IsCompleted)
                    {
                        var frame = new DispatcherFrame();
                        drag.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
                        KillerFamily.Compat.WaylandInput.KeepRunning();   // this waits inside a mouse move, and the drop has to get through
                        Dispatcher.UIThread.PushFrame(frame);
                    }
                }
                finally { _dragging = false; }
                return drag.IsCompletedSuccessfully ? drag.Result : DragDropEffects.None;
            }
        }

        extension(DragEventArgs e)
        {
            /// <summary>The drag's data, wrapped once per event so a SetData on it sticks.</summary>
            public IDataObject Data => Wrapped.GetValue(e, args => new DataObject(args.DataTransfer));

            /// <summary>What the source allows. Avalonia hands that over in DragEffects and then
            /// takes the answer back in the same property, so the first value read is kept.</summary>
            public DragDropEffects AllowedEffects => Allowed.GetValue(e, args => new StrongBox<DragDropEffects>(args.DragEffects)).Value!;

            public DragDropEffects Effects
            {
                get => e.DragEffects;
                set { _ = e.AllowedEffects; e.DragEffects = value; }
            }

            public DragDropKeyStates KeyStates =>
                ((e.KeyModifiers & KeyModifiers.Control) != 0 ? DragDropKeyStates.ControlKey : 0)
                | ((e.KeyModifiers & KeyModifiers.Shift) != 0 ? DragDropKeyStates.ShiftKey : 0)
                | ((e.KeyModifiers & KeyModifiers.Alt) != 0 ? DragDropKeyStates.AltKey : 0);
        }
    }
}
