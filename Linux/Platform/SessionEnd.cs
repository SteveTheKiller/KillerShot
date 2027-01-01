// App.OnSessionEnding for Linux. A logout reaches the app two ways: a desktop with an X session manager asks the toolkit, and
// the rest end the user's processes with SIGTERM (or SIGHUP when the terminal goes). A plain kill is the same SIGTERM. Each
// one asks about unsaved edits as Windows does at a sign-out, and a Cancel keeps the app open.
using System.Runtime.InteropServices;
using Avalonia.Controls.ApplicationLifetimes;

namespace KillerShot;

public partial class App
{
    private static readonly List<PosixSignalRegistration> EndSignals = [];

    private void WatchForSessionEnd(IClassicDesktopStyleApplicationLifetime desktop)
    {
        // Only the session manager raises this: the app's own Shutdown skips it.
        desktop.ShutdownRequested += (_, e) => { if (!e.Cancel && HoldsSignOut()) e.Cancel = true; };
        foreach (var signal in new[] { PosixSignal.SIGTERM, PosixSignal.SIGHUP })
            EndSignals.Add(PosixSignalRegistration.Create(signal, context =>
            {
                context.Cancel = true;   // the app ends itself once everything is saved and any question is answered
                Avalonia.Threading.Dispatcher.UIThread.Post(RequestExit);
            }));
    }
}
