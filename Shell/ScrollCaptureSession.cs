using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShot.Capture;
using KillerShot.Native;
using KillerShot.Services;
using KillerShot.Video;

namespace KillerShot.Shell;

/// <summary>A scrolling capture in progress: the region is framed, and while the user scrolls it
/// with the wheel, scroll bar or keys, it is grabbed a few times a second and stitched. Enter or
/// Done finishes, Esc or Cancel throws it away. Nothing is sent to the scrolled program; the frame
/// and the card are hidden from the grabs. Under Wayland the card is minimized instead.</summary>
internal sealed class ScrollCaptureSession
{
    private const int HotkeyDone = 0x5C11, HotkeyCancel = 0x5C12;
    private readonly Win32.RECT _rect;
    private readonly Func<IFrameGrabber>? _grabberFactory;
    private readonly Action<Checkpoint>? _checkpoint;
    private readonly TaskCompletionSource<BitmapSource?> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private ScrollStitcher? _stitcher;
    private IFrameGrabber? _grabber;
    private byte[]? _buffer;
    private DispatcherTimer? _timer;
    private Window? _frame, _bar;
    private TextBlock? _status;
#if WINDOWS
    private HwndSource? _keys;
    private bool _doneRegistered, _cancelRegistered;
#else
    private X11Hotkeys? _x11Keys;
    private bool _keysOnCard;   // Wayland: the keys work from the card, and nothing else has them
#endif
    private bool _keysUnavailable;
    private bool _cardIsBack;   // Wayland: the minimized card was opened again, so the capture is over
    // Stitching runs on a worker, one frame at a time, so a large region never stalls the
    // interface; a finish asked for meanwhile waits for that frame.
    private Task? _adding;
    private bool? _finishRequested;
    private bool _finished;
    private Exception? _failure;

    private static string Loc(string key) => LocaleManager.Loc(key);

    internal enum Checkpoint { GrabberCreated, ChromeShown, KeysRegistered, BeforeAdd }

    public ScrollCaptureSession(Win32.RECT rect, Func<IFrameGrabber>? grabberFactory = null, Action<Checkpoint>? checkpoint = null)
    {
        _rect = rect;
        _grabberFactory = grabberFactory;
        _checkpoint = checkpoint;
    }

    /// <summary>The stitched picture, or null when cancelled.</summary>
    public Task<BitmapSource?> RunAsync()
    {
        try
        {
            _grabber = _grabberFactory?.Invoke() ?? new ScreenGrabber(_rect, includeCursor: false);
            _checkpoint?.Invoke(Checkpoint.GrabberCreated);
            _buffer = new byte[_rect.Width * _rect.Height * 4];
            _stitcher = new ScrollStitcher(_rect.Width, _rect.Height, ImageOutput.MaxPixels);
            ShowChrome();
            _checkpoint?.Invoke(Checkpoint.ChromeShown);
            RegisterKeys();
            _checkpoint?.Invoke(Checkpoint.KeysRegistered);
#if WINDOWS
            Tick();   // the first picture before anything moves
            if (_finished) return _result.Task;
#endif
            // X11 cannot leave KillerShot's own windows out of a grab, so the first picture waits
            // for the timer: by then the frame strips are mapped and moved outside the region.
            if (CaptureChromeWindows.BarIsRecorded) StepAside();
            else Every(110, Tick);
        }
        catch (Exception error)
        {
            Finish(keep: false, error);
        }
        return _result.Task;
    }

    private void Every(int milliseconds, Action action)
    {
        _timer?.Stop();
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(milliseconds), DispatcherPriority.Normal, (_, _) => action(), Dispatcher.CurrentDispatcher);
        _timer.Start();
    }

    /// <summary>Wayland puts the card anywhere, the region included, and can't leave it out of a grab.
    /// So the card says how to finish, minimizes, and only then does the capture start. Opening it
    /// again from the dock, the taskbar or the window switcher stops the grabs before it can be in
    /// one, and leaves Done and Cancel.</summary>
    private void StepAside()
    {
        if (_status != null) _status.Text = Loc("Str_Scroll_Away");
        bool away = false;
        _bar!.Activated += (_, _) =>
        {
            if (!away || _finished) return;
            _cardIsBack = true;
            _timer?.Stop();
            if (_status != null) _status.Text = Loc(_stitcher?.LostTrack == true ? "Str_Scroll_Missing" : "Str_Scroll_Title");
            _bar?.Focus();
        };
        Every(5000, () =>
        {
            if (_bar == null) return;
            away = true;
            _bar.WindowState = WindowState.Minimized;
            // The desktop animates it away, and the first picture has to be free of it.
            Every(700, () => { if (!_cardIsBack) Every(110, Tick); });
        });
    }

    private void Tick()
    {
        if (_finished || _finishRequested.HasValue || _grabber == null || _stitcher == null || _buffer == null || _adding is { IsCompleted: false }) return;
        try
        {
            if (!_grabber.Grab(_buffer)) return;
            // The buffer is not grabbed into again until this frame is added, and Add copies it.
            var stitcher = _stitcher;
            var frame = _buffer;
            _adding = Task.Run(() => { _checkpoint?.Invoke(Checkpoint.BeforeAdd); stitcher.Add(frame); });
            _adding.ContinueWith(AfterAdd, TaskScheduler.FromCurrentSynchronizationContext());
        }
        catch (Exception error) { Finish(keep: false, error); }
    }

    private void AfterAdd(Task added)
    {
        if (_finished || _stitcher == null) return;
        if (added.Exception is { } error) { Finish(keep: false, error.InnerException ?? error); return; }
        if (_finishRequested is bool keep) { Finish(keep); return; }
        if (_stitcher.Full) { SetStatus(Loc("Str_Scroll_Full")); Finish(keep: true); return; }
        if (CaptureChromeWindows.BarIsRecorded) return;   // the card is minimized, or back with only its buttons
        SetStatus(_stitcher.LostTrack ? Loc("Str_Scroll_Lost")
            : !_stitcher.Moved ? Loc("Str_Scroll_Start")
            : string.Format(CultureInfo.CurrentCulture, Loc("Str_Scroll_Progress"), _stitcher.Added));
    }

    private void SetStatus(string text)
    {
#if WINDOWS
        if (_keysUnavailable) text += "\n" + Loc("Str_Scroll_KeysUnavailable");
#else
        if (_keysUnavailable) text += "\n" + Loc(_keysOnCard ? "Str_Scroll_KeysOnCard" : "Str_Scroll_KeysUnavailable");
#endif
        if (_status == null || _status.Text == text) return;
        _status.Text = text;
    }

    private void ShowChrome()
    {
        _status = new TextBlock { MinWidth = 220, MaxWidth = 380, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        _status.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        KillerFamily.Accessibility.LiveText.Announce(_status);
        var done = CaptureChromeWindows.Button(Loc("Str_Scroll_Done"), () => Finish(keep: true));
        done.ToolTip = Loc("Str_Scroll_Done") + " (Enter)";
        var cancel = CaptureChromeWindows.Button(Loc("Str_Btn_Cancel"), () => Finish(keep: false));
        cancel.ToolTip = Loc("Str_Btn_Cancel") + " (Esc)";
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 6, 8, 6) };
        row.Children.Add(_status);
        row.Children.Add(done);
        row.Children.Add(cancel);
        _frame = CaptureChromeWindows.Frame(_rect);
        _bar = CaptureChromeWindows.Bar(row, _rect);
        _frame.Show();
        _bar.Show();
    }

    /// <summary>Enter and Esc work while another program has the keyboard, only for this session.</summary>
    private void RegisterKeys()
    {
#if !WINDOWS
        // X11 hands Enter and Esc to KillerShot for the session, as RegisterHotKey does on Windows.
        // Wayland lets no program hold a key without a portal dialog, so there, and when another
        // program has the keys, they work once the card has the keyboard.
        if (!DesktopSession.IsWayland)
        {
            var keys = new Dictionary<int, Shortcut> { [HotkeyDone] = new(0, 0x0D, "Enter"), [HotkeyCancel] = new(0, 0x1B, "Esc") };
            var ui = Dispatcher.CurrentDispatcher;
            _x11Keys = new X11Hotkeys(keys, id => ui.BeginInvoke(() => Finish(keep: id == HotkeyDone)), out var refused);
            if (refused.Count == 0) return;
            _x11Keys.Dispose();
            _x11Keys = null;
        }
        else _keysOnCard = true;
        _keysUnavailable = true;
        SetStatus(Loc("Str_Scroll_Start"));
        if (_bar == null) return;
        _bar.Focusable = true;
        _bar.PreviewMouseDown += (_, _) => { _bar?.Activate(); _bar?.Focus(); };
        _bar.AddHandler(Avalonia.Input.InputElement.KeyDownEvent, (object? _, Avalonia.Input.KeyEventArgs e) =>
        {
            if (e.Key is not (Avalonia.Input.Key.Enter or Avalonia.Input.Key.Escape)) return;
            e.Handled = true;
            Finish(keep: e.Key == Avalonia.Input.Key.Enter);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }
#else
        _keys = new HwndSource(new HwndSourceParameters("KillerShot scrolling capture") { ParentWindow = new IntPtr(-3), Width = 0, Height = 0 });
        _keys.AddHook((IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
        {
            if (msg == Win32.WM_HOTKEY && wParam.ToInt32() is HotkeyDone or HotkeyCancel)
            {
                Finish(keep: wParam.ToInt32() == HotkeyDone);
                handled = true;
            }
            return IntPtr.Zero;
        });
        _doneRegistered = Win32.RegisterHotKey(_keys.Handle, HotkeyDone, Win32.MOD_NOREPEAT, 0x0D);
        _cancelRegistered = Win32.RegisterHotKey(_keys.Handle, HotkeyCancel, Win32.MOD_NOREPEAT, 0x1B);
        if (_doneRegistered && _cancelRegistered) return;
        _keysUnavailable = true;
        SetStatus(Loc("Str_Scroll_Start"));
        if (_bar == null) return;
        var handle = new WindowInteropHelper(_bar).Handle;
        SetWindowLong(handle, -20, GetWindowLong(handle, -20) & ~0x08000000);
        _bar.Focusable = true;
        _bar.PreviewMouseDown += (_, _) => { _bar?.Activate(); _bar?.Focus(); };
        _bar.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (System.Windows.Input.Key.Enter or System.Windows.Input.Key.Escape)) return;
            e.Handled = true;
            Finish(keep: e.Key == System.Windows.Input.Key.Enter);
        };
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr handle, int index);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr handle, int index, int value);
#endif

    internal void Cancel() => Finish(keep: false);

    /// <summary>For the self-test: Done or Cancel without the keyboard.</summary>
    internal void TestFinish(bool keep) => Finish(keep);

    private void Finish(bool keep, Exception? error = null)
    {
        if (_finished) return;
        _failure ??= error;
        _timer?.Stop();
        if (_adding is { IsCompleted: false })
        {
            _finishRequested = keep;   // AfterAdd finishes once the frame in hand is stitched
            return;
        }
        _finished = true;
        BitmapSource? result = null;
        try { if (keep && _failure == null && _stitcher != null) result = _stitcher.Result(); }
        catch (InvalidOperationException) { }   // no frame was captured
        catch (Exception ex) { _failure ??= ex; }

        // Completion is published only after every resource has been released. A failure in
        // one cleanup operation must not skip the others or replace the original error.
        void Release(Action action)
        {
            try { action(); }
            catch (Exception ex) { _failure ??= ex; }
        }
#if WINDOWS
        if (_keys != null)
        {
            if (_doneRegistered) Release(() => Win32.UnregisterHotKey(_keys.Handle, HotkeyDone));
            if (_cancelRegistered) Release(() => Win32.UnregisterHotKey(_keys.Handle, HotkeyCancel));
            Release(_keys.Dispose);
            _keys = null;
        }
#else
        if (_x11Keys != null) { Release(_x11Keys.Dispose); _x11Keys = null; }
#endif
        Release(() => _frame?.Close());
        Release(() => _bar?.Close());
        Release(() => _grabber?.Dispose());
        _frame = _bar = null;
        _grabber = null;
        _timer = null;
        _stitcher = null;
        _buffer = null;
        _status = null;
        _adding = null;
        if (_failure != null) _result.TrySetException(_failure);
        else _result.TrySetResult(result);
    }
}
