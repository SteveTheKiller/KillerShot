using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Threading;

/// <summary>
/// Makes the app's Application for a test without starting KillerShot. WPF's Application puts its own startup in the message queue
/// as it is made, so the first test that turned the loop had the whole KillerShot running: its window, its tray icon and its
/// shortcuts, on the screen of whoever ran the test. Here that startup is taken out of the queue. Should it come all the same, the
/// test ends before anything is shown. And it only runs on a desktop nobody looks at: start it with Tests\Invoke-HiddenDesktop.ps1.
/// </summary>
internal static class QuietApp
{
    internal static Application Create(Type app)
    {
        if (DesktopName() is "Default" or "")
        {
            Console.WriteLine("FAIL: this test doesn't run on the desktop you are using. Start it with Tests\\Invoke-HiddenDesktop.ps1.");
            Environment.Exit(97);
        }
        var queued = new List<DispatcherOperation>();
        void Keep(object sender, DispatcherHookEventArgs e) => queued.Add(e.Operation);
        var hooks = Dispatcher.CurrentDispatcher.Hooks;
        hooks.OperationPosted += Keep;
        var made = (Application)Activator.CreateInstance(app)!;
        hooks.OperationPosted -= Keep;
        foreach (var operation in queued) operation.Abort();
        made.Startup += (_, _) =>
        {
            Console.WriteLine("FAIL: KillerShot was starting, and the test ended it");
            Environment.Exit(98);
        };
        // The proof, before the test does anything else.
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        return made;
    }

    private static string DesktopName()
    {
        var name = new StringBuilder(256);
        return GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()), 2 /* UOI_NAME */, name, name.Capacity * 2, out _) ? name.ToString() : "";
    }

    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern IntPtr GetThreadDesktop(uint thread);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetUserObjectInformationW(IntPtr handle, int index, StringBuilder value, int bytes, out int needed);
}
